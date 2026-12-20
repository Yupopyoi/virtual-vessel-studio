#include "model_builder.h"

#include "ufbx.h"

#include <algorithm>
#include <array>
#include <cstring>
#include <new>
#include <stdexcept>
#include <unordered_map>
#include <utility>

namespace vv::model
{
    namespace
    {
        constexpr int kBonesPerVertex = 4;

        // One triangle corner with every attribute that makes Unity split a vertex. ufbx_generate_indices
        // compares corners with memcmp, so the struct has no padding and unused fields stay zero.
        struct Corner
        {
            float position[3];
            float normal[3];
            float uv0[2];
            float uv1[2];
            float color[4];
            uint32_t vertex;
        };

        static_assert(sizeof(Corner) == 14 * sizeof(float) + sizeof(uint32_t), "Corner must not have padding.");

        void Put3(float* target, ufbx_vec3 v, double scale)
        {
            target[0] = static_cast<float>(v.x * scale);
            target[1] = static_cast<float>(v.y * scale);
            target[2] = static_cast<float>(v.z * scale);
        }

        void Put2(float* target, ufbx_vec2 v)
        {
            target[0] = static_cast<float>(v.x);
            target[1] = static_cast<float>(v.y);
        }

        // ufbx_matrix is 3x4 with the columns in order; Unity's Matrix4x4 is 4x4 column major. Only the
        // translation column carries length, so only it is scaled.
        void PutMatrix(std::vector<float>& target, const ufbx_matrix& m, double scale)
        {
            const float values[16] = {
                static_cast<float>(m.m00), static_cast<float>(m.m10), static_cast<float>(m.m20), 0.0f,
                static_cast<float>(m.m01), static_cast<float>(m.m11), static_cast<float>(m.m21), 0.0f,
                static_cast<float>(m.m02), static_cast<float>(m.m12), static_cast<float>(m.m22), 0.0f,
                static_cast<float>(m.m03 * scale), static_cast<float>(m.m13 * scale), static_cast<float>(m.m23 * scale), 1.0f,
            };
            target.insert(target.end(), values, values + 16);
        }

        // Nodes below the file's root, parents first and siblings in file order: the order Unity walks
        // the tree in when it numbers objects (detailed design 6.4).
        std::vector<std::pair<const ufbx_node*, int32_t>> FlattenNodes(const ufbx_scene& scene)
        {
            std::vector<std::pair<const ufbx_node*, int32_t>> order;
            std::vector<std::pair<const ufbx_node*, int32_t>> stack;
            const ufbx_node* root = scene.root_node;
            for (size_t i = root->children.count; i > 0; i--)
            {
                stack.emplace_back(root->children.data[i - 1], -1);
            }

            while (!stack.empty())
            {
                auto [node, parent] = stack.back();
                stack.pop_back();
                const int32_t index = static_cast<int32_t>(order.size());
                order.emplace_back(node, parent);
                for (size_t i = node->children.count; i > 0; i--)
                {
                    stack.emplace_back(node->children.data[i - 1], index);
                }
            }

            return order;
        }

        void BuildSkin(
            const ufbx_mesh& mesh, const std::vector<Corner>& vertices,
            const std::unordered_map<const ufbx_node*, int32_t>& node_index, double scale, MeshStorage& out)
        {
            if (mesh.skin_deformers.count == 0)
            {
                return;
            }

            // Unity uses one skin per mesh; a second one is rare and is left out.
            const ufbx_skin_deformer& skin = *mesh.skin_deformers.data[0];
            for (size_t i = 0; i < skin.clusters.count; i++)
            {
                const ufbx_skin_cluster& cluster = *skin.clusters.data[i];
                auto found = node_index.find(cluster.bone_node);
                out.bone_nodes.push_back(found != node_index.end() ? found->second : -1);
                PutMatrix(out.bind_poses, cluster.geometry_to_bone, scale);
            }

            out.bone_indices.assign(vertices.size() * kBonesPerVertex, 0);
            out.bone_weights.assign(vertices.size() * kBonesPerVertex, 0.0f);
            for (size_t v = 0; v < vertices.size(); v++)
            {
                const uint32_t source = vertices[v].vertex;
                if (source >= skin.vertices.count)
                {
                    continue;
                }

                // ufbx sorts a vertex's weights largest first; Unity keeps the four largest, normalized.
                const ufbx_skin_vertex& weights = skin.vertices.data[source];
                const uint32_t count = std::min<uint32_t>(weights.num_weights, kBonesPerVertex);
                double total = 0.0;
                for (uint32_t w = 0; w < count; w++)
                {
                    total += skin.weights.data[weights.weight_begin + w].weight;
                }

                if (total <= 0.0)
                {
                    continue;
                }

                for (uint32_t w = 0; w < count; w++)
                {
                    const ufbx_skin_weight& weight = skin.weights.data[weights.weight_begin + w];
                    out.bone_indices[v * kBonesPerVertex + w] = static_cast<int32_t>(weight.cluster_index);
                    out.bone_weights[v * kBonesPerVertex + w] = static_cast<float>(weight.weight / total);
                }
            }
        }

        void BuildBlendShapes(const ufbx_mesh& mesh, const std::vector<Corner>& vertices, double scale, Model& model, MeshStorage& out)
        {
            std::vector<int32_t> normal_slot;
            for (size_t d = 0; d < mesh.blend_deformers.count; d++)
            {
                const ufbx_blend_deformer& deformer = *mesh.blend_deformers.data[d];
                for (size_t c = 0; c < deformer.channels.count; c++)
                {
                    const ufbx_blend_channel& channel = *deformer.channels.data[c];
                    std::vector<const ufbx_blend_keyframe*> keyframes;
                    for (size_t k = 0; k < channel.keyframes.count; k++)
                    {
                        if (channel.keyframes.data[k].shape != nullptr)
                        {
                            keyframes.push_back(&channel.keyframes.data[k]);
                        }
                    }

                    if (keyframes.empty())
                    {
                        continue;
                    }

                    // Unity needs frame weights in increasing order.
                    std::stable_sort(keyframes.begin(), keyframes.end(),
                        [](const ufbx_blend_keyframe* a, const ufbx_blend_keyframe* b) { return a->target_weight < b->target_weight; });

                    auto storage = std::make_unique<BlendShapeStorage>();
                    for (const ufbx_blend_keyframe* keyframe : keyframes)
                    {
                        const ufbx_blend_shape& shape = *keyframe->shape;
                        std::vector<float> positions(vertices.size() * 3, 0.0f);
                        std::vector<float> normals(vertices.size() * 3, 0.0f);

                        // Where each vertex's normal offset is, if the file has normal offsets.
                        normal_slot.assign(mesh.num_vertices, -1);
                        if (shape.normal_offsets.count == shape.num_offsets)
                        {
                            for (size_t o = 0; o < shape.num_offsets; o++)
                            {
                                const uint32_t vertex = shape.offset_vertices.data[o];
                                if (vertex < normal_slot.size())
                                {
                                    normal_slot[vertex] = static_cast<int32_t>(o);
                                }
                            }
                        }

                        for (size_t v = 0; v < vertices.size(); v++)
                        {
                            const uint32_t source = vertices[v].vertex;
                            Put3(&positions[v * 3], ufbx_get_blend_shape_vertex_offset(&shape, source), scale);
                            if (source < normal_slot.size() && normal_slot[source] >= 0)
                            {
                                Put3(&normals[v * 3], shape.normal_offsets.data[normal_slot[source]], 1.0);
                            }
                        }

                        storage->delta_positions.push_back(std::move(positions));
                        storage->delta_normals.push_back(std::move(normals));
                        storage->frames.push_back({ static_cast<float>(keyframe->target_weight * 100.0), nullptr, nullptr });
                    }

                    for (size_t f = 0; f < storage->frames.size(); f++)
                    {
                        storage->frames[f].delta_positions = storage->delta_positions[f].data();
                        storage->frames[f].delta_normals = storage->delta_normals[f].data();
                    }

                    vv_model_blend_shape shape{};
                    shape.name = model.Intern(channel.name.data, channel.name.length);
                    shape.frame_count = static_cast<int32_t>(storage->frames.size());
                    shape.frames = storage->frames.data();
                    out.blend_storage.push_back(std::move(storage));
                    out.blend_shapes.push_back(shape);
                }
            }
        }

        void BuildMesh(
            const ufbx_mesh& mesh, const ufbx_node& node, const std::unordered_map<const ufbx_node*, int32_t>& node_index,
            double scale, Model& model)
        {
            auto storage = std::make_unique<MeshStorage>();
            std::vector<uint32_t> triangle(mesh.max_face_triangles * 3);
            std::vector<Corner> corners;
            corners.reserve(mesh.num_triangles * 3);
            const ufbx_vertex_vec2* uv1 = mesh.uv_sets.count > 1 ? &mesh.uv_sets.data[1].vertex_uv : nullptr;

            // One submesh per material slot that has triangles, in the order the faces first use them: the
            // order of Autodesk's FBX SDK, which Unity's importer uses (one checked avatar has its slots in
            // another order).
            storage->submesh_starts.push_back(0);
            const bool usage_order = mesh.material_part_usage_order.count == mesh.material_parts.count;
            for (size_t p = 0; p < mesh.material_parts.count; p++)
            {
                const ufbx_mesh_part& part = mesh.material_parts.data[usage_order ? mesh.material_part_usage_order.data[p] : p];
                if (part.num_triangles == 0)
                {
                    continue;
                }

                for (size_t f = 0; f < part.face_indices.count; f++)
                {
                    const ufbx_face face = mesh.faces.data[part.face_indices.data[f]];
                    const uint32_t count = ufbx_triangulate_face(triangle.data(), triangle.size(), &mesh, face);
                    for (uint32_t c = 0; c < count * 3; c++)
                    {
                        const uint32_t index = triangle[c];
                        Corner corner{};
                        Put3(corner.position, ufbx_get_vertex_vec3(&mesh.vertex_position, index), scale);
                        Put3(corner.normal, ufbx_get_vertex_vec3(&mesh.vertex_normal, index), 1.0);
                        if (mesh.vertex_uv.exists)
                        {
                            Put2(corner.uv0, ufbx_get_vertex_vec2(&mesh.vertex_uv, index));
                        }

                        if (uv1 != nullptr && uv1->exists)
                        {
                            Put2(corner.uv1, ufbx_get_vertex_vec2(uv1, index));
                        }

                        if (mesh.vertex_color.exists)
                        {
                            const ufbx_vec4 color = ufbx_get_vertex_vec4(&mesh.vertex_color, index);
                            corner.color[0] = static_cast<float>(color.x);
                            corner.color[1] = static_cast<float>(color.y);
                            corner.color[2] = static_cast<float>(color.z);
                            corner.color[3] = static_cast<float>(color.w);
                        }

                        corner.vertex = mesh.vertex_indices.data[index];
                        corners.push_back(corner);
                    }
                }

                const char* material = "";
                size_t material_length = 0;
                if (part.index < mesh.materials.count && mesh.materials.data[part.index] != nullptr)
                {
                    material = mesh.materials.data[part.index]->name.data;
                    material_length = mesh.materials.data[part.index]->name.length;
                }

                storage->submesh_materials.push_back(model.Intern(material, material_length));
                storage->submesh_starts.push_back(static_cast<int32_t>(corners.size()));
            }

            // Merge corners that are the same in every attribute into one vertex.
            std::vector<uint32_t> indices(corners.size());
            std::vector<Corner> vertices = corners;
            if (!corners.empty())
            {
                ufbx_vertex_stream stream{ vertices.data(), vertices.size(), sizeof(Corner) };
                ufbx_error error{};
                const size_t unique = ufbx_generate_indices(&stream, 1, indices.data(), indices.size(), nullptr, &error);
                if (error.type != UFBX_ERROR_NONE)
                {
                    throw std::runtime_error("Could not merge the vertices of a mesh.");
                }

                vertices.resize(unique);
            }

            storage->indices.assign(indices.begin(), indices.end());
            storage->positions.reserve(vertices.size() * 3);
            storage->normals.reserve(vertices.size() * 3);
            for (const Corner& v : vertices)
            {
                storage->positions.insert(storage->positions.end(), v.position, v.position + 3);
                storage->normals.insert(storage->normals.end(), v.normal, v.normal + 3);
                if (mesh.vertex_uv.exists)
                {
                    storage->uv0.insert(storage->uv0.end(), v.uv0, v.uv0 + 2);
                }

                if (uv1 != nullptr && uv1->exists)
                {
                    storage->uv1.insert(storage->uv1.end(), v.uv1, v.uv1 + 2);
                }

                if (mesh.vertex_color.exists)
                {
                    storage->colors.insert(storage->colors.end(), v.color, v.color + 4);
                }
            }

            BuildSkin(mesh, vertices, node_index, scale, *storage);
            BuildBlendShapes(mesh, vertices, scale, model, *storage);

            vv_model_mesh out{};
            out.name = model.Intern(mesh.name.data, mesh.name.length);
            out.node_name = model.Intern(node.name.data, node.name.length);
            model.mesh_storage.push_back(std::move(storage));
            model.meshes.push_back(out);
        }
    }

    void LinkMeshes(Model& model)
    {
        for (size_t i = 0; i < model.meshes.size(); i++)
        {
            MeshStorage& s = *model.mesh_storage[i];
            vv_model_mesh& m = model.meshes[i];
            auto data_or_null = [](auto& v) { return v.empty() ? nullptr : v.data(); };
            m.vertex_count = static_cast<int32_t>(s.positions.size() / 3);
            m.positions = data_or_null(s.positions);
            m.normals = data_or_null(s.normals);
            m.uv0 = data_or_null(s.uv0);
            m.uv1 = data_or_null(s.uv1);
            m.colors = data_or_null(s.colors);
            m.submesh_count = static_cast<int32_t>(s.submesh_materials.size());
            m.submesh_starts = s.submesh_starts.data();
            m.indices = data_or_null(s.indices);
            m.submesh_materials = data_or_null(s.submesh_materials);
            m.bone_count = static_cast<int32_t>(s.bone_nodes.size());
            m.bone_nodes = data_or_null(s.bone_nodes);
            m.bind_poses = data_or_null(s.bind_poses);
            m.bone_indices = data_or_null(s.bone_indices);
            m.bone_weights = data_or_null(s.bone_weights);
            m.blend_shape_count = static_cast<int32_t>(s.blend_shapes.size());
            m.blend_shapes = data_or_null(s.blend_shapes);
        }
    }

    void PutTransform(const ufbx_transform& transform, double extra_scale, float* rotation, float* position)
    {
        rotation[0] = static_cast<float>(transform.rotation.x);
        rotation[1] = static_cast<float>(transform.rotation.y);
        rotation[2] = static_cast<float>(transform.rotation.z);
        rotation[3] = static_cast<float>(transform.rotation.w);
        Put3(position, transform.translation, extra_scale);
    }

    std::vector<const ufbx_node*> BuildNodes(const ufbx_scene& scene, double extra_scale, Model& model)
    {
        const auto order = FlattenNodes(scene);
        std::vector<const ufbx_node*> nodes;
        nodes.reserve(order.size());
        model.nodes.reserve(order.size());
        for (const auto& [node, parent] : order)
        {
            vv_model_node out{};
            out.name = model.Intern(node->name.data, node->name.length);
            out.parent = parent;
            out.mesh = -1;
            PutTransform(node->local_transform, extra_scale, out.rotation, out.position);
            Put3(out.scale, node->local_transform.scale, 1.0);
            model.nodes.push_back(out);
            nodes.push_back(node);
        }

        return nodes;
    }

    void BuildModel(const ufbx_scene& scene, double extra_scale, Model& model)
    {
        const auto order = FlattenNodes(scene);
        std::unordered_map<const ufbx_node*, int32_t> node_index;
        node_index.reserve(order.size());
        for (size_t i = 0; i < order.size(); i++)
        {
            node_index.emplace(order[i].first, static_cast<int32_t>(i));
        }

        // A mesh used by several nodes is built once, like Unity's one Mesh asset per geometry.
        std::unordered_map<const ufbx_mesh*, int32_t> mesh_index;
        model.nodes.reserve(order.size());
        for (const auto& [node, parent] : order)
        {
            vv_model_node out{};
            out.name = model.Intern(node->name.data, node->name.length);
            out.parent = parent;
            out.mesh = -1;
            if (node->mesh != nullptr)
            {
                auto found = mesh_index.find(node->mesh);
                if (found == mesh_index.end())
                {
                    found = mesh_index.emplace(node->mesh, static_cast<int32_t>(model.meshes.size())).first;
                    BuildMesh(*node->mesh, *node, node_index, extra_scale, model);
                }

                out.mesh = found->second;
            }

            const ufbx_transform& t = node->local_transform;
            Put3(out.position, t.translation, extra_scale);
            out.rotation[0] = static_cast<float>(t.rotation.x);
            out.rotation[1] = static_cast<float>(t.rotation.y);
            out.rotation[2] = static_cast<float>(t.rotation.z);
            out.rotation[3] = static_cast<float>(t.rotation.w);
            Put3(out.scale, t.scale, 1.0);
            model.nodes.push_back(out);
        }

        LinkMeshes(model);
    }
}
