// The model plugin (VRChat avatar import detailed design 14): the test files of tests/samples/fbx hold the
// same scene in two coordinate systems, and both must come out the same in Unity's space. Broken input
// must fail with a status, never crash.
//
// Usage: vv_model_tests <folder with test-rig-yup-cm.fbx and test-rig-zup-m.fbx>

#include "vv_model.h"

#include <cmath>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <iterator>
#include <string>
#include <vector>

namespace
{
    int s_failures = 0;

    void Check(bool condition, const std::string& what)
    {
        if (!condition)
        {
            std::printf("FAIL: %s\n", what.c_str());
            s_failures++;
        }
    }

    struct Vec3
    {
        double x, y, z;
    };

    struct Quat
    {
        double x, y, z, w;
    };

    Vec3 Rotate(const Quat& q, const Vec3& v)
    {
        // v + 2 * cross(q.xyz, cross(q.xyz, v) + q.w * v)
        const Vec3 u{ q.x, q.y, q.z };
        const Vec3 t{ u.y * v.z - u.z * v.y + q.w * v.x, u.z * v.x - u.x * v.z + q.w * v.y, u.x * v.y - u.y * v.x + q.w * v.z };
        return { v.x + 2 * (u.y * t.z - u.z * t.y), v.y + 2 * (u.z * t.x - u.x * t.z), v.z + 2 * (u.x * t.y - u.y * t.x) };
    }

    Quat Multiply(const Quat& a, const Quat& b)
    {
        return { a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y, a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
            a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w, a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z };
    }

    // A node's transform to world space, without scale (the test scene has none).
    struct Pose
    {
        Vec3 position;
        Quat rotation;

        Vec3 Apply(const Vec3& v) const
        {
            const Vec3 r = Rotate(rotation, v);
            return { r.x + position.x, r.y + position.y, r.z + position.z };
        }
    };

    std::vector<Pose> WorldPoses(const vv_model* model)
    {
        const vv_model_node* nodes = vv_model_nodes(model);
        std::vector<Pose> poses(vv_model_node_count(model));
        for (size_t i = 0; i < poses.size(); i++)
        {
            const vv_model_node& n = nodes[i];
            const Pose local{ { n.position[0], n.position[1], n.position[2] }, { n.rotation[0], n.rotation[1], n.rotation[2], n.rotation[3] } };
            poses[i] = n.parent < 0 ? local
                                    : Pose{ poses[n.parent].Apply(local.position), Multiply(poses[n.parent].rotation, local.rotation) };
        }

        return poses;
    }

    bool Near(const Vec3& a, const Vec3& b, double tolerance = 1e-4)
    {
        return std::fabs(a.x - b.x) < tolerance && std::fabs(a.y - b.y) < tolerance && std::fabs(a.z - b.z) < tolerance;
    }

    std::string Text(const Vec3& v)
    {
        char text[96];
        std::snprintf(text, sizeof(text), "(%.4f, %.4f, %.4f)", v.x, v.y, v.z);
        return text;
    }

    int Find(const vv_model* model, const char* name, int occurrence = 0)
    {
        const vv_model_node* nodes = vv_model_nodes(model);
        for (int i = 0; i < vv_model_node_count(model); i++)
        {
            if (std::strcmp(nodes[i].name, name) != 0)
            {
                continue;
            }

            if (occurrence == 0)
            {
                return i;
            }

            occurrence--;
        }

        return -1;
    }

    Vec3 Vertex(const float* values, int index)
    {
        return { values[index * 3], values[index * 3 + 1], values[index * 3 + 2] };
    }

    vv_model* Load(const std::string& path, vv_model_options options = { 0, 1.0, 1 })
    {
        std::wstring wide(path.begin(), path.end());
        vv_model* model = nullptr;
        char message[256] = {};
        const vv_model_status status = vv_model_load(wide.c_str(), &options, &model, message, sizeof(message));
        Check(status == VV_MODEL_OK, path + " loads (" + message + ")");
        return model;
    }

    void Scene(const std::string& path)
    {
        vv_model* model = Load(path);
        if (model == nullptr)
        {
            return;
        }

        // Names as written in the file; Unity's renaming of repeated names is done on the managed side.
        const char* expected[] = { "Armature", "Hips", "Spine", "Chest", "Neck", "Head", "Hair", "Tip", "Hair", "Prop", "UpperArm.L", "LowerArm.L", "Tip", "Hand.L",
            "UpperArm.R", "LowerArm.R", "Hand.R", "Body" };
        const int count = vv_model_node_count(model);
        Check(count == 18, path + ": 18 nodes");
        for (int i = 0; i < count && i < 18; i++)
        {
            Check(std::strcmp(vv_model_nodes(model)[i].name, expected[i]) == 0, path + ": node " + std::to_string(i) + " is " + expected[i]);
        }

        Check(vv_model_nodes(model)[Find(model, "Armature")].parent == -1 && vv_model_nodes(model)[Find(model, "Body")].parent == -1,
            path + ": top-level nodes have no parent");

        // World positions in Unity's space: meters, X mirrored, so the left arm (+X in the file) is at -X.
        const std::vector<Pose> poses = WorldPoses(model);
        auto check_at = [&](const char* name, int occurrence, Vec3 at)
        {
            const int index = Find(model, name, occurrence);
            Check(index >= 0 && Near(poses[index].position, at),
                path + ": " + name + " is at " + Text(at) + (index >= 0 ? ", not " + Text(poses[index].position) : ""));
        };
        check_at("Hips", 0, { 0, 1.0, 0 });
        check_at("Head", 0, { 0, 1.55, 0 });
        check_at("Hair", 1, { 0, 1.60, 0.02 });
        check_at("UpperArm.L", 0, { -0.05, 1.40, 0 });
        check_at("LowerArm.L", 0, { -(0.05 + 0.25 * std::cos(3.14159265358979 / 6)), 1.40 - 0.25 * 0.5, 0 });
        check_at("Prop", 0, { 0, 1.60, 0 });
        check_at("LowerArm.R", 0, { 0.05 + 0.25 * std::cos(3.14159265358979 / 6), 1.40 - 0.25 * 0.5, 0 });

        Check(vv_model_mesh_count(model) == 2, path + ": two meshes");
        const vv_model_mesh& body = vv_model_meshes(model)[vv_model_nodes(model)[Find(model, "Body")].mesh];
        Check(std::strcmp(body.node_name, "Body") == 0, path + ": Body's node name");

        // Corners differ in normal per face, so the box has 24 vertices; one submesh per material.
        Check(body.vertex_count == 24, path + ": Body has 24 vertices, not " + std::to_string(body.vertex_count));
        Check(body.submesh_count == 2 && std::strcmp(body.submesh_materials[0], "Cloth") == 0 && std::strcmp(body.submesh_materials[1], "Skin") == 0,
            path + ": submeshes Cloth and Skin");
        Check(body.submesh_count == 2 && body.submesh_starts[1] == 30 && body.submesh_starts[2] == 36, path + ": 10 and 2 triangles");
        Check(body.uv0 != nullptr && body.uv1 == nullptr && body.colors == nullptr, path + ": one UV set, no colors");

        // Unity's front faces are clockwise: the cross product of the edges points along the normal.
        bool facing = true;
        for (int t = 0; t + 2 < body.submesh_starts[body.submesh_count]; t += 3)
        {
            const Vec3 a = Vertex(body.positions, body.indices[t]);
            const Vec3 b = Vertex(body.positions, body.indices[t + 1]);
            const Vec3 c = Vertex(body.positions, body.indices[t + 2]);
            const Vec3 e1{ b.x - a.x, b.y - a.y, b.z - a.z };
            const Vec3 e2{ c.x - a.x, c.y - a.y, c.z - a.z };
            const Vec3 n = Vertex(body.normals, body.indices[t]);
            const double dot = (e1.y * e2.z - e1.z * e2.y) * n.x + (e1.z * e2.x - e1.x * e2.z) * n.y + (e1.x * e2.y - e1.y * e2.x) * n.z;
            facing = facing && dot > 0;
        }
        Check(facing, path + ": triangles wind clockwise around their normals");

        // At the bind pose, skinning with the bind poses puts every vertex where the mesh node puts it.
        Check(body.bone_count == 3, path + ": three bones");
        const Pose& mesh_pose = poses[Find(model, "Body")];
        double worst = 0;
        double weight_error = 0;
        for (int v = 0; v < body.vertex_count; v++)
        {
            const Vec3 local = Vertex(body.positions, v);
            const Vec3 expected_at = mesh_pose.Apply(local);
            Vec3 skinned{ 0, 0, 0 };
            double total = 0;
            for (int k = 0; k < 4; k++)
            {
                const float weight = body.bone_weights[v * 4 + k];
                if (weight == 0)
                {
                    continue;
                }

                total += weight;
                const int bone = body.bone_indices[v * 4 + k];
                const float* m = body.bind_poses + bone * 16;
                const Vec3 in_bone{ m[0] * local.x + m[4] * local.y + m[8] * local.z + m[12], m[1] * local.x + m[5] * local.y + m[9] * local.z + m[13],
                    m[2] * local.x + m[6] * local.y + m[10] * local.z + m[14] };
                const Vec3 world = poses[body.bone_nodes[bone]].Apply(in_bone);
                skinned = { skinned.x + weight * world.x, skinned.y + weight * world.y, skinned.z + weight * world.z };
            }

            weight_error = std::fmax(weight_error, std::fabs(total - 1));
            worst = std::fmax(worst, std::fmax(std::fabs(skinned.x - expected_at.x), std::fmax(std::fabs(skinned.y - expected_at.y), std::fabs(skinned.z - expected_at.z))));
        }
        Check(weight_error < 1e-5, path + ": weights add up to 1");
        Check(worst < 1e-4, path + ": skinning at the bind pose keeps the vertices in place (off by " + std::to_string(worst) + ")");

        // Blend shapes: Smile lifts the top by 1 cm at 50 and 2 cm at 100; Blink moves one corner 1 cm forward.
        Check(body.blend_shape_count == 2, path + ": two blend shapes");
        if (body.blend_shape_count == 2)
        {
            const vv_model_blend_shape& smile = body.blend_shapes[0];
            const vv_model_blend_shape& blink = body.blend_shapes[1];
            Check(std::strcmp(smile.name, "Smile") == 0 && std::strcmp(blink.name, "Blink") == 0, path + ": blend shape names");
            Check(smile.frame_count == 2 && smile.frames[0].weight == 50 && smile.frames[1].weight == 100, path + ": Smile has frames at 50 and 100");
            int lifted = 0;
            int moved = 0;
            bool smile_right = true;
            // Compared in world space: in the Z-up file the axis conversion is a rotation on the top-level
            // nodes, as Unity puts it there when bakeAxisConversion is off.
            for (int v = 0; v < body.vertex_count; v++)
            {
                const Vec3 p = mesh_pose.Apply(Vertex(body.positions, v));
                const bool top = std::fabs(p.y - 1.3) < 1e-4;
                lifted += top ? 1 : 0;
                if (smile.frame_count == 2)
                {
                    smile_right = smile_right && Near(Rotate(mesh_pose.rotation, Vertex(smile.frames[0].delta_positions, v)), { 0, top ? 0.01 : 0, 0 }, 1e-6) &&
                        Near(Rotate(mesh_pose.rotation, Vertex(smile.frames[1].delta_positions, v)), { 0, top ? 0.02 : 0, 0 }, 1e-6);
                }

                const Vec3 d = Rotate(mesh_pose.rotation, Vertex(blink.frames[0].delta_positions, v));
                if (std::fabs(d.x) + std::fabs(d.y) + std::fabs(d.z) > 1e-7)
                {
                    moved++;
                    Check(Near(p, { 0.1, 0.9, 0.1 }) && Near(d, { 0, 0, 0.01 }, 1e-6), path + ": Blink moves the corner at the file's (-10, 90, 10) cm forward");
                }
            }
            Check(smile_right && lifted == 12, path + ": Smile moves the 12 top corners");
            Check(moved == 3, path + ": Blink moves the 3 corners of one vertex");
        }

        // Prop: its geometric translation (3 cm forward) is left out, as Unity's importer does.
        const vv_model_mesh& prop = vv_model_meshes(model)[vv_model_nodes(model)[Find(model, "Prop")].mesh];
        Check(prop.vertex_count == 3 && prop.bone_count == 0 && prop.blend_shape_count == 0 && prop.submesh_count == 1, path + ": Prop is one plain triangle");
        const Pose& prop_pose = poses[Find(model, "Prop")];
        bool prop_right = prop.vertex_count == 3;
        for (int v = 0; v < prop.vertex_count; v++)
        {
            prop_right = prop_right && std::fabs(prop_pose.Apply(Vertex(prop.positions, v)).z) < 1e-5;
        }
        Check(prop_right, path + ": Prop's geometric translation is not in its vertices");

        vv_model_free(model);
    }

    void Scales(const std::string& folder)
    {
        // useFileScale off reads one centimeter of the file as one meter; globalScale multiplies on top.
        vv_model* raw = Load(folder + "/test-rig-yup-cm.fbx", { 0, 1.0, 0 });
        vv_model* doubled = Load(folder + "/test-rig-zup-m.fbx", { 0, 2.0, 1 });
        if (raw != nullptr && doubled != nullptr)
        {
            const Vec3 hips = WorldPoses(raw)[Find(raw, "Hips")].position;
            Check(Near(hips, { 0, 100, 0 }, 1e-3), "useFileScale off keeps the file's numbers: Hips at " + Text(hips));
            const Vec3 head = WorldPoses(doubled)[Find(doubled, "Head")].position;
            Check(Near(head, { 0, 3.1, 0 }), "globalScale 2 doubles lengths: Head at " + Text(head));
        }

        vv_model_free(raw);
        vv_model_free(doubled);
    }

    std::vector<char> Read(const std::string& path)
    {
        std::ifstream file(path, std::ios::binary);
        return std::vector<char>(std::istreambuf_iterator<char>(file), std::istreambuf_iterator<char>());
    }

    void Failures(const std::string& folder)
    {
        vv_model_options options{ 0, 1.0, 1 };
        vv_model* model = reinterpret_cast<vv_model*>(1);
        char message[256] = {};
        Check(vv_model_load(nullptr, &options, &model, message, sizeof(message)) == VV_MODEL_INVALID_ARGUMENT && model == nullptr, "no path");
        model = reinterpret_cast<vv_model*>(1);
        const std::wstring long_path(32768, L'x');
        Check(vv_model_load(long_path.c_str(), &options, &model, message, sizeof(message)) == VV_MODEL_INVALID_ARGUMENT && model == nullptr,
            "a path longer than Windows takes");
        Check(vv_model_load(L"Z:\\missing\\nothing.fbx", &options, &model, message, sizeof(message)) == VV_MODEL_FILE_NOT_FOUND && model == nullptr,
            "a missing file");

        const char garbage[] = "This is not an FBX file at all.";
        Check(vv_model_load_memory(garbage, sizeof(garbage), &options, &model, message, sizeof(message)) == VV_MODEL_UNREADABLE && model == nullptr,
            "a file that is not FBX");
        Check(vv_model_load_memory(garbage, sizeof(garbage), nullptr, &model, message, sizeof(message)) == VV_MODEL_INVALID_ARGUMENT, "no options");

        const std::vector<char> file = Read(folder + "/test-rig-yup-cm.fbx");
        vv_model_options tiny{ 16 * 1024, 1.0, 1 };
        Check(vv_model_load_memory(file.data(), file.size(), &tiny, &model, message, sizeof(message)) == VV_MODEL_MEMORY_LIMIT && model == nullptr,
            "the memory limit");

        // Broken copies: cut short at many places, and with bytes overwritten. Each must return, loaded or not.
        int loaded = 0;
        int refused = 0;
        for (size_t cut = 0; cut < file.size(); cut += 97)
        {
            const vv_model_status status = vv_model_load_memory(file.data(), cut, &options, &model, nullptr, 0);
            (status == VV_MODEL_OK ? loaded : refused)++;
            vv_model_free(model);
        }

        uint32_t seed = 12345;
        for (int round = 0; round < 300; round++)
        {
            std::vector<char> broken = file;
            for (int k = 0; k < 8; k++)
            {
                seed = seed * 1664525u + 1013904223u;
                broken[(seed >> 8) % broken.size()] = static_cast<char>("0123456789,-*{}\"a;\n"[(seed >> 3) % 19]);
            }

            const vv_model_status status = vv_model_load_memory(broken.data(), broken.size(), &options, &model, nullptr, 0);
            (status == VV_MODEL_OK ? loaded : refused)++;
            vv_model_free(model);
        }

        std::printf("Broken input: %d loaded, %d refused, none crashed.\n", loaded, refused);
        Check(refused > 0, "some broken files are refused");
    }

    // World poses from local rotations (4 per node) and positions (3 per node) under the given parents.
    std::vector<Pose> WorldPoses(const vv_model_node* nodes, const float* rotations, const float* positions, size_t count)
    {
        std::vector<Pose> poses(count);
        for (size_t i = 0; i < count; i++)
        {
            const Pose local{ { positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2] },
                { rotations[i * 4], rotations[i * 4 + 1], rotations[i * 4 + 2], rotations[i * 4 + 3] } };
            const int parent = nodes[i].parent;
            poses[i] = parent < 0 ? local : Pose{ poses[parent].Apply(local.position), Multiply(poses[parent].rotation, local.rotation) };
        }

        return poses;
    }

    Quat Inverse(const Quat& q)
    {
        return { -q.x, -q.y, -q.z, q.w };
    }

    // Float rotations put about 0.05 degrees of noise into an angle near zero, which acos magnifies.
    double AngleDegrees(const Quat& a, const Quat& b)
    {
        const double dot = std::fabs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w);
        return 2.0 * std::acos(std::fmin(1.0, dot)) * 180.0 / 3.14159265358979323846;
    }

    // The take of the test files (make_test_fbx.py): UpperArm.L turns from -30 to 60 degrees and Hips rises
    // from 100 to 110 cm over one second. Sampled poses must match in both coordinate systems.
    struct Sampled
    {
        std::vector<Pose> start;
        std::vector<Pose> middle;
    };

    Sampled Animation(const std::string& path)
    {
        Sampled result;
        const std::vector<char> file = Read(path);
        const vv_model_options options{ 0, 1.0, 1 };
        vv_model_animation* animation = nullptr;
        char message[256] = {};
        const vv_model_status status = vv_model_animation_load_memory(file.data(), file.size(), &options, &animation, message, sizeof(message));
        Check(status == VV_MODEL_OK, path + " loads as an animation (" + message + ")");
        if (animation == nullptr)
        {
            return result;
        }

        const int count = vv_model_animation_node_count(animation);
        const vv_model_node* nodes = vv_model_animation_nodes(animation);
        vv_model* model = Load(path);
        Check(model != nullptr && count == vv_model_node_count(model), path + ": the animation has the model's nodes");
        for (int i = 0; model != nullptr && i < count && i < vv_model_node_count(model); i++)
        {
            Check(std::strcmp(nodes[i].name, vv_model_nodes(model)[i].name) == 0 && nodes[i].parent == vv_model_nodes(model)[i].parent,
                path + ": animation node " + std::to_string(i) + " is the model's");
        }

        vv_model_free(model);
        Check(std::fabs(vv_model_animation_frame_rate(animation) - 30.0) < 1e-9, path + ": 30 frames a second");
        Check(vv_model_animation_take_count(animation) == 1, path + ": one take");
        if (vv_model_animation_take_count(animation) == 1)
        {
            const vv_model_take& take = vv_model_animation_takes(animation)[0];
            Check(std::strcmp(take.name, "Take 001") == 0, path + ": the take's name");
            Check(std::fabs(take.time_end - take.time_begin - 1.0) < 1e-6, path + ": the take lasts a second");
        }

        std::vector<float> rotations(static_cast<size_t>(count) * 4);
        std::vector<float> positions(static_cast<size_t>(count) * 3);
        Check(vv_model_animation_sample(animation, 0, 0.0, rotations.data(), positions.data(), count) == VV_MODEL_OK, path + ": samples");
        result.start = WorldPoses(nodes, rotations.data(), positions.data(), count);
        vv_model_animation_sample(animation, 0, 0.5, rotations.data(), positions.data(), count);
        result.middle = WorldPoses(nodes, rotations.data(), positions.data(), count);

        Check(vv_model_animation_sample(animation, 1, 0.0, rotations.data(), positions.data(), count) == VV_MODEL_INVALID_ARGUMENT, path + ": no second take");
        Check(vv_model_animation_sample(animation, 0, 0.0, rotations.data(), positions.data(), count + 1) == VV_MODEL_INVALID_ARGUMENT,
            path + ": the node count must match");
        vv_model_animation_free(animation);
        return result;
    }

    void Animations(const std::string& folder)
    {
        const Sampled yup = Animation(folder + "/test-rig-yup-cm.fbx");
        const Sampled zup = Animation(folder + "/test-rig-zup-m.fbx");
        if (yup.start.empty() || zup.start.empty() || yup.start.size() != zup.start.size())
        {
            Check(false, "both test files sample");
            return;
        }

        vv_model* model = Load(folder + "/test-rig-yup-cm.fbx");
        const int hips = Find(model, "Hips");
        const int arm = Find(model, "UpperArm.L");
        const std::vector<Pose> rest = WorldPoses(model);
        vv_model_free(model);

        for (size_t i = 0; i < yup.start.size(); i++)
        {
            Check(Near(yup.middle[i].position, zup.middle[i].position), "node " + std::to_string(i) + " is at the same place in both files: "
                + Text(yup.middle[i].position) + " and " + Text(zup.middle[i].position));
            // The files' roots differ by their axis conversion, so what must match is how far each node turned.
            const Quat yupTurn = Multiply(yup.middle[i].rotation, Inverse(yup.start[i].rotation));
            const Quat zupTurn = Multiply(zup.middle[i].rotation, Inverse(zup.start[i].rotation));
            Check(AngleDegrees(yupTurn, zupTurn) < 0.1, "node " + std::to_string(i) + " turns the same in both files");
            Check(Near(yup.start[i].position, rest[i].position) && AngleDegrees(yup.start[i].rotation, rest[i].rotation) < 0.1,
                "node " + std::to_string(i) + " starts the take at rest");
        }

        Check(std::fabs(yup.middle[hips].position.y - 1.05) < 1e-4, "the hips rise to 1.05 m halfway: " + Text(yup.middle[hips].position));
        Check(std::fabs(AngleDegrees(yup.middle[arm].rotation, rest[arm].rotation) - 45.0) < 0.1, "the arm turns 45 degrees halfway");

        const char garbage[] = "This is not an FBX file at all.";
        const vv_model_options options{ 0, 1.0, 1 };
        vv_model_animation* animation = nullptr;
        Check(vv_model_animation_load_memory(garbage, sizeof(garbage), &options, &animation, nullptr, 0) == VV_MODEL_UNREADABLE && animation == nullptr,
            "an animation file that is not FBX");
    }
}

int main(int argc, char** argv)
{
    if (argc < 2)
    {
        std::printf("Usage: vv_model_tests <folder of the test FBX files>\n");
        return 2;
    }

    const std::string folder = argv[1];
    Check(vv_model_api_version() == VV_MODEL_API_VERSION, "the API version");
    Scene(folder + "/test-rig-yup-cm.fbx");
    Scene(folder + "/test-rig-zup-m.fbx");
    Scales(folder);
    Failures(folder);
    Animations(folder);

    if (s_failures != 0)
    {
        std::printf("%d check(s) failed.\n", s_failures);
        return 1;
    }

    std::printf("All model checks passed.\n");
    return 0;
}
