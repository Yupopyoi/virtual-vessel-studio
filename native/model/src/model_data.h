// The data behind a vv_model: owned copies of everything the public structures point at.

#pragma once

#include "vv_model.h"

#include <deque>
#include <memory>
#include <string>
#include <vector>

namespace vv::model
{
    struct BlendShapeStorage
    {
        std::vector<std::vector<float>> delta_positions;
        std::vector<std::vector<float>> delta_normals;
        std::vector<vv_model_blend_frame> frames;
    };

    struct MeshStorage
    {
        std::vector<float> positions;
        std::vector<float> normals;
        std::vector<float> uv0;
        std::vector<float> uv1;
        std::vector<float> colors;
        std::vector<int32_t> submesh_starts;
        std::vector<int32_t> indices;
        std::vector<const char*> submesh_materials;
        std::vector<int32_t> bone_nodes;
        std::vector<float> bind_poses;
        std::vector<int32_t> bone_indices;
        std::vector<float> bone_weights;
        // unique_ptr keeps each shape's frames where vv_model_blend_shape.frames points while the list grows.
        std::vector<std::unique_ptr<BlendShapeStorage>> blend_storage;
        std::vector<vv_model_blend_shape> blend_shapes;
    };

    struct Model
    {
        // A deque never moves its elements when it grows, so the c_str() pointers handed out stay valid.
        std::deque<std::string> strings;
        std::vector<vv_model_node> nodes;
        std::vector<std::unique_ptr<MeshStorage>> mesh_storage;
        std::vector<vv_model_mesh> meshes;

        const char* Intern(const char* data, size_t length)
        {
            strings.emplace_back(data, length);
            return strings.back().c_str();
        }
    };

    // Points the public structures of each mesh at its storage. Called once the storage is complete.
    void LinkMeshes(Model& model);
}
