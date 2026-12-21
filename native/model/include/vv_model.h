// The model native plugin (VRChat avatar import detailed design 6.5): reads an FBX file with ufbx and
// returns its node tree and meshes in fixed, project-owned structures, converted to Unity's space
// (left handed, Y up, meters, X mirrored). ufbx's own types never cross this boundary.
//
// A loaded model owns copies of all data; the ufbx scene is freed before vv_model_load returns. Every
// pointer in the structures stays valid until vv_model_free. One model is used by one thread at a time.

#pragma once

#include <stdint.h>

#ifdef VV_MODEL_EXPORTS
#define VV_MODEL_API __declspec(dllexport)
#else
#define VV_MODEL_API __declspec(dllimport)
#endif

#ifdef __cplusplus
extern "C" {
#endif

// Raised when a structure below changes, so the managed side can refuse a DLL it does not match.
#define VV_MODEL_API_VERSION 2

typedef enum vv_model_status
{
    VV_MODEL_OK = 0,
    VV_MODEL_INVALID_ARGUMENT = 1,
    VV_MODEL_FILE_NOT_FOUND = 2,
    // Not an FBX file, or broken beyond what ufbx recovers from.
    VV_MODEL_UNREADABLE = 3,
    // The memory limit in vv_model_options was reached.
    VV_MODEL_MEMORY_LIMIT = 4,
    VV_MODEL_FAILED = 5,
} vv_model_status;

typedef struct vv_model_options
{
    // Upper bound for ufbx's memory while reading, in bytes (detailed design 10); 0 for the default (2 GB).
    uint64_t max_memory_bytes;

    // Unity's ModelImporter settings from the FBX's .meta: globalScale, and useFileScale (1 converts the
    // file's units to meters, 0 reads one file unit as one meter).
    double global_scale;
    int32_t use_file_scale;
} vv_model_options;

typedef struct vv_model_node
{
    // UTF-8, as written in the file, without FBX's "Model::" prefix.
    const char* name;

    // Index of the parent in the node array; -1 for a top-level node (a child of the file itself, which
    // Unity makes the prefab's root). Parents come before their children; siblings keep the file's order.
    int32_t parent;

    // Index in the mesh array, or -1.
    int32_t mesh;

    // The local transform in Unity's space. Rotation is x, y, z, w.
    float position[3];
    float rotation[4];
    float scale[3];
} vv_model_node;

typedef struct vv_model_blend_frame
{
    // Unity's frame weight: 0 to 100, the full shape at 100.
    float weight;

    // Per vertex of the mesh, 3 floats each.
    const float* delta_positions;
    const float* delta_normals;
} vv_model_blend_frame;

typedef struct vv_model_blend_shape
{
    const char* name;
    int32_t frame_count;
    const vv_model_blend_frame* frames;
} vv_model_blend_shape;

typedef struct vv_model_mesh
{
    // The geometry's name, and the name of the first node that uses it.
    const char* name;
    const char* node_name;

    // Vertices after splitting where normals, UVs, or colors differ, as Unity does.
    int32_t vertex_count;
    const float* positions;     // 3 per vertex, in the mesh node's space
    const float* normals;       // 3 per vertex
    const float* uv0;           // 2 per vertex, or null
    const float* uv1;           // 2 per vertex, or null
    const float* colors;        // 4 per vertex (RGBA), or null

    // Triangles, one submesh per material slot used, in the order the faces first use the slots (as Autodesk's
    // FBX SDK and Unity order them). Front faces are clockwise, as in Unity.
    int32_t submesh_count;
    const int32_t* submesh_starts;          // submesh_count + 1 offsets into indices
    const int32_t* indices;
    const char* const* submesh_materials;   // the material name of each submesh; "" when it has none

    // Skinning; bone_count is 0 for a mesh without a skin.
    int32_t bone_count;
    const int32_t* bone_nodes;  // node index of each bone; -1 for a bone outside the node tree
    const float* bind_poses;    // 16 per bone, column major (Unity's Matrix4x4 order): mesh space to bone space
    const int32_t* bone_indices; // 4 per vertex, indices into bone_nodes
    const float* bone_weights;  // 4 per vertex, largest first, adding up to 1

    int32_t blend_shape_count;
    const vv_model_blend_shape* blend_shapes;
} vv_model_mesh;

typedef struct vv_model vv_model;

VV_MODEL_API int32_t vv_model_api_version(void);

// Reads the file at the UTF-16 path. On failure *out_model is null and message (if given) holds a
// developer-facing explanation in UTF-8, cut to message_capacity bytes with the terminator.
VV_MODEL_API vv_model_status vv_model_load(
    const wchar_t* path, const vv_model_options* options, vv_model** out_model, char* message, int32_t message_capacity);

// The same for a file already in memory; data is not kept after the call.
VV_MODEL_API vv_model_status vv_model_load_memory(
    const void* data, uint64_t size, const vv_model_options* options, vv_model** out_model, char* message,
    int32_t message_capacity);

VV_MODEL_API void vv_model_free(vv_model* model);

VV_MODEL_API int32_t vv_model_node_count(const vv_model* model);
VV_MODEL_API const vv_model_node* vv_model_nodes(const vv_model* model);
VV_MODEL_API int32_t vv_model_mesh_count(const vv_model* model);
VV_MODEL_API const vv_model_mesh* vv_model_meshes(const vv_model* model);

// An animation file (automatic motion, avatar detailed design 7.12): the node tree at rest and its takes,
// sampled on request. Unlike vv_model, it keeps the reading library's scene until freed, as every sample
// evaluates it; geometry is not read. One animation is used by one thread at a time.
typedef struct vv_model_animation vv_model_animation;

typedef struct vv_model_take
{
    // UTF-8, as written in the file, such as "Take 001".
    const char* name;

    // The take's span, seconds on the file's clock.
    double time_begin;
    double time_end;
} vv_model_take;

// Reads an animation file already in memory with the same options as vv_model_load_memory; data is not kept
// after the call. On failure *out_animation is null and message (if given) holds why.
VV_MODEL_API vv_model_status vv_model_animation_load_memory(
    const void* data, uint64_t size, const vv_model_options* options, vv_model_animation** out_animation,
    char* message, int32_t message_capacity);

VV_MODEL_API void vv_model_animation_free(vv_model_animation* animation);

// The nodes at rest, in the order and form of vv_model_nodes; mesh is always -1.
VV_MODEL_API int32_t vv_model_animation_node_count(const vv_model_animation* animation);
VV_MODEL_API const vv_model_node* vv_model_animation_nodes(const vv_model_animation* animation);

// Frames a second of the file's clock, which Unity's clip frame numbers count in; 0 when the file does not say.
VV_MODEL_API double vv_model_animation_frame_rate(const vv_model_animation* animation);

VV_MODEL_API int32_t vv_model_animation_take_count(const vv_model_animation* animation);
VV_MODEL_API const vv_model_take* vv_model_animation_takes(const vv_model_animation* animation);

// Writes every node's local transform at time (seconds on the file's clock) in the take, in Unity's space:
// rotations x, y, z, w (4 per node) and positions (3 per node). node_count must be the animation's.
VV_MODEL_API vv_model_status vv_model_animation_sample(
    const vv_model_animation* animation, int32_t take, double time, float* rotations, float* positions,
    int32_t node_count);

#ifdef __cplusplus
}
#endif
