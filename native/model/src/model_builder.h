// Turns a loaded ufbx scene into a Model (VRChat avatar import detailed design 6.5).

#pragma once

#include "model_data.h"

struct ufbx_scene;

namespace vv::model
{
    // Copies the scene's nodes and meshes. extra_scale multiplies every length after ufbx's own unit
    // conversion (Unity's globalScale, and undoing the unit conversion when useFileScale is off).
    // Throws std::bad_alloc when memory runs out, and std::runtime_error when a mesh cannot be built.
    void BuildModel(const ufbx_scene& scene, double extra_scale, Model& model);
}
