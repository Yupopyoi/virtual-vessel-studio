// Turns a loaded ufbx scene into a Model (VRChat avatar import detailed design 6.5).

#pragma once

#include "model_data.h"

#include <vector>

struct ufbx_scene;
struct ufbx_node;
struct ufbx_transform;

namespace vv::model
{
    // Copies the scene's nodes and meshes. extra_scale multiplies every length after ufbx's own unit
    // conversion (Unity's globalScale, and undoing the unit conversion when useFileScale is off).
    // Throws std::bad_alloc when memory runs out, and std::runtime_error when a mesh cannot be built.
    void BuildModel(const ufbx_scene& scene, double extra_scale, Model& model);

    // Copies the scene's nodes only, at rest, in the order and form BuildModel gives them, and returns the
    // scene's node behind each, for sampling an animation later. Throws std::bad_alloc when memory runs out.
    std::vector<const ufbx_node*> BuildNodes(const ufbx_scene& scene, double extra_scale, Model& model);

    // A node's local transform in Unity's space: rotation x, y, z, w, and position scaled by extra_scale.
    void PutTransform(const ufbx_transform& transform, double extra_scale, float* rotation, float* position);
}
