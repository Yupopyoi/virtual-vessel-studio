// The exported C functions (vv_model.h). Every failure is returned as a status; nothing throws across
// the boundary.

#include "vv_model.h"

#include "model_builder.h"
#include "model_data.h"

#include "ufbx.h"

#include <algorithm>
#include <cstring>
#include <cwchar>
#include <new>
#include <string>
#include <vector>

#include <windows.h>

struct vv_model
{
    vv::model::Model data;
};

struct vv_model_animation
{
    // Kept until freed: every sample evaluates the scene's curves.
    ufbx_scene* scene = nullptr;
    double extra_scale = 1.0;
    vv::model::Model data;
    std::vector<const ufbx_node*> nodes;
    std::vector<vv_model_take> takes;

    ~vv_model_animation()
    {
        ufbx_free_scene(scene);
    }
};

namespace
{
    constexpr uint64_t kDefaultMemoryLimit = 2ull * 1024 * 1024 * 1024;

    // Deeper trees are refused, so a crafted file cannot make the tree walk run away.
    constexpr uint32_t kNodeDepthLimit = 512;

    void WriteMessage(char* message, int32_t capacity, const std::string& text)
    {
        if (message == nullptr || capacity <= 0)
        {
            return;
        }

        const size_t length = std::min<size_t>(text.size(), static_cast<size_t>(capacity) - 1);
        std::memcpy(message, text.data(), length);
        message[length] = '\0';
    }

    // The options that make ufbx read a file the way Unity's ModelImporter does (detailed design 6.5). An
    // animation file is read with its curves and without its geometry.
    ufbx_load_opts LoadOptions(const vv_model_options& options, bool animation = false)
    {
        const uint64_t limit = options.max_memory_bytes != 0 ? options.max_memory_bytes : kDefaultMemoryLimit;
        ufbx_load_opts opts{};
        opts.temp_allocator.memory_limit = static_cast<size_t>(limit);
        opts.result_allocator.memory_limit = static_cast<size_t>(limit);

        // Avatars need geometry and the bind pose only. External files are never opened: a file from a
        // package must not make the reader touch other paths (detailed design 13).
        opts.ignore_animation = !animation;
        opts.ignore_geometry = animation;
        opts.ignore_embedded = true;
        opts.load_external_files = false;
        opts.clean_skin_weights = true;
        opts.generate_missing_normals = true;
        opts.node_depth_limit = kNodeDepthLimit;

        // Unity's space: Y up, meters, and the file's X mirrored, so a model facing the file's front faces
        // Unity's +Z and its left side (+X in the file) ends up at -X, as Unity's importer does. ufbx's
        // ufbx_axes_left_handed_y_up would mirror Z instead. ufbx reverses the triangles of mirrored meshes
        // (handedness_conversion_retain_winding off), which gives Unity's clockwise front faces.
        opts.target_axes = { UFBX_COORDINATE_AXIS_NEGATIVE_X, UFBX_COORDINATE_AXIS_POSITIVE_Y, UFBX_COORDINATE_AXIS_POSITIVE_Z };
        opts.target_unit_meters = 1.0;
        opts.handedness_conversion_axis = UFBX_MIRROR_AXIS_X;
        opts.handedness_conversion_retain_winding = false;
        opts.space_conversion = UFBX_SPACE_CONVERSION_MODIFY_GEOMETRY;
        // Unity's importer leaves out geometric transforms (which move a node's mesh only), so the vertices
        // stay in the mesh's own space; compared with Unity's import in FbxSceneLoaderTests.
        opts.geometry_transform_handling = UFBX_GEOMETRY_TRANSFORM_HANDLING_PRESERVE;
        opts.inherit_mode_handling = UFBX_INHERIT_MODE_HANDLING_COMPENSATE;
        return opts;
    }

    vv_model_status StatusOf(const ufbx_error& error)
    {
        switch (error.type)
        {
        case UFBX_ERROR_FILE_NOT_FOUND:
            return VV_MODEL_FILE_NOT_FOUND;
        case UFBX_ERROR_OUT_OF_MEMORY:
        case UFBX_ERROR_MEMORY_LIMIT:
        case UFBX_ERROR_ALLOCATION_LIMIT:
            return VV_MODEL_MEMORY_LIMIT;
        default:
            return VV_MODEL_UNREADABLE;
        }
    }

    // Unity's extra scale: globalScale, times the inverse of ufbx's unit conversion when the file's
    // units are to be read as meters (useFileScale off).
    double ExtraScale(const vv_model_options& options, const ufbx_scene& scene)
    {
        double scale = options.global_scale > 0.0 ? options.global_scale : 1.0;
        if (options.use_file_scale == 0 && scene.settings.unit_meters > 0.0)
        {
            scale /= scene.settings.unit_meters;
        }

        return scale;
    }

    template <typename Load>
    vv_model_status LoadWith(
        Load load, const vv_model_options* options, vv_model** out_model, char* message, int32_t message_capacity)
    {
        if (out_model == nullptr || options == nullptr)
        {
            WriteMessage(message, message_capacity, "out_model and options must not be null.");
            return VV_MODEL_INVALID_ARGUMENT;
        }

        *out_model = nullptr;
        const ufbx_load_opts opts = LoadOptions(*options);
        ufbx_error error{};
        ufbx_scene* scene = load(opts, error);
        if (scene == nullptr)
        {
            char text[512];
            ufbx_format_error(text, sizeof(text), &error);
            WriteMessage(message, message_capacity, text);
            return StatusOf(error);
        }

        vv_model* model = nullptr;
        vv_model_status status = VV_MODEL_OK;
        try
        {
            model = new vv_model();
            vv::model::BuildModel(*scene, ExtraScale(*options, *scene), model->data);
        }
        catch (const std::bad_alloc&)
        {
            WriteMessage(message, message_capacity, "Ran out of memory while copying the model.");
            status = VV_MODEL_MEMORY_LIMIT;
        }
        catch (...)
        {
            WriteMessage(message, message_capacity, "Could not copy the model.");
            status = VV_MODEL_FAILED;
        }

        ufbx_free_scene(scene);
        if (status != VV_MODEL_OK)
        {
            delete model;
            return status;
        }

        *out_model = model;
        return VV_MODEL_OK;
    }

    // The longest path Windows takes, without its end.
    constexpr size_t kMaxPathLength = 32767;

    // ufbx takes UTF-8 paths and opens them with _wfopen on Windows. Throws std::bad_alloc.
    std::string Utf8(const wchar_t* path, int length)
    {
        const int bytes = WideCharToMultiByte(CP_UTF8, 0, path, length, nullptr, 0, nullptr, nullptr);
        std::string text(static_cast<size_t>(bytes), '\0');
        WideCharToMultiByte(CP_UTF8, 0, path, length, text.data(), bytes, nullptr, nullptr);
        return text;
    }
}

extern "C"
{
    VV_MODEL_API int32_t vv_model_api_version(void)
    {
        return VV_MODEL_API_VERSION;
    }

    VV_MODEL_API vv_model_status vv_model_load(
        const wchar_t* path, const vv_model_options* options, vv_model** out_model, char* message, int32_t message_capacity)
    {
        if (out_model != nullptr)
        {
            *out_model = nullptr;
        }

        if (path == nullptr)
        {
            WriteMessage(message, message_capacity, "path must not be null.");
            return VV_MODEL_INVALID_ARGUMENT;
        }

        // Bounded, so that a path without an end is not read on and on.
        const size_t length = wcsnlen(path, kMaxPathLength + 1);
        if (length > kMaxPathLength)
        {
            WriteMessage(message, message_capacity, "path must end within 32767 characters.");
            return VV_MODEL_INVALID_ARGUMENT;
        }

        std::string utf8;
        try
        {
            utf8 = Utf8(path, static_cast<int>(length));
        }
        catch (const std::bad_alloc&)
        {
            return VV_MODEL_MEMORY_LIMIT;
        }

        return LoadWith(
            [&](const ufbx_load_opts& opts, ufbx_error& error) { return ufbx_load_file_len(utf8.data(), utf8.size(), &opts, &error); },
            options, out_model, message, message_capacity);
    }

    VV_MODEL_API vv_model_status vv_model_load_memory(
        const void* data, uint64_t size, const vv_model_options* options, vv_model** out_model, char* message,
        int32_t message_capacity)
    {
        if (data == nullptr && size != 0)
        {
            WriteMessage(message, message_capacity, "data must not be null.");
            return VV_MODEL_INVALID_ARGUMENT;
        }

        return LoadWith(
            [&](const ufbx_load_opts& opts, ufbx_error& error) { return ufbx_load_memory(data, static_cast<size_t>(size), &opts, &error); },
            options, out_model, message, message_capacity);
    }

    VV_MODEL_API vv_model_status vv_model_animation_load_memory(
        const void* data, uint64_t size, const vv_model_options* options, vv_model_animation** out_animation,
        char* message, int32_t message_capacity)
    {
        if (out_animation == nullptr || options == nullptr || (data == nullptr && size != 0))
        {
            WriteMessage(message, message_capacity, "data, out_animation, and options must not be null.");
            return VV_MODEL_INVALID_ARGUMENT;
        }

        *out_animation = nullptr;
        const ufbx_load_opts opts = LoadOptions(*options, true);
        ufbx_error error{};
        ufbx_scene* scene = ufbx_load_memory(data, static_cast<size_t>(size), &opts, &error);
        if (scene == nullptr)
        {
            char text[512];
            ufbx_format_error(text, sizeof(text), &error);
            WriteMessage(message, message_capacity, text);
            return StatusOf(error);
        }

        vv_model_animation* animation = nullptr;
        try
        {
            animation = new vv_model_animation();
            animation->scene = scene;
            animation->extra_scale = ExtraScale(*options, *scene);
            animation->nodes = vv::model::BuildNodes(*scene, animation->extra_scale, animation->data);
            for (size_t i = 0; i < scene->anim_stacks.count; i++)
            {
                const ufbx_anim_stack& stack = *scene->anim_stacks.data[i];
                vv_model_take take{};
                take.name = animation->data.Intern(stack.name.data, stack.name.length);
                take.time_begin = stack.time_begin;
                take.time_end = stack.time_end;
                animation->takes.push_back(take);
            }
        }
        catch (const std::bad_alloc&)
        {
            if (animation == nullptr)
            {
                ufbx_free_scene(scene);
            }

            delete animation;
            WriteMessage(message, message_capacity, "Ran out of memory while copying the animation.");
            return VV_MODEL_MEMORY_LIMIT;
        }

        *out_animation = animation;
        return VV_MODEL_OK;
    }

    VV_MODEL_API void vv_model_animation_free(vv_model_animation* animation)
    {
        delete animation;
    }

    VV_MODEL_API int32_t vv_model_animation_node_count(const vv_model_animation* animation)
    {
        return animation != nullptr ? static_cast<int32_t>(animation->data.nodes.size()) : 0;
    }

    VV_MODEL_API const vv_model_node* vv_model_animation_nodes(const vv_model_animation* animation)
    {
        return animation != nullptr && !animation->data.nodes.empty() ? animation->data.nodes.data() : nullptr;
    }

    VV_MODEL_API double vv_model_animation_frame_rate(const vv_model_animation* animation)
    {
        return animation != nullptr ? animation->scene->settings.frames_per_second : 0.0;
    }

    VV_MODEL_API int32_t vv_model_animation_take_count(const vv_model_animation* animation)
    {
        return animation != nullptr ? static_cast<int32_t>(animation->takes.size()) : 0;
    }

    VV_MODEL_API const vv_model_take* vv_model_animation_takes(const vv_model_animation* animation)
    {
        return animation != nullptr && !animation->takes.empty() ? animation->takes.data() : nullptr;
    }

    VV_MODEL_API vv_model_status vv_model_animation_sample(
        const vv_model_animation* animation, int32_t take, double time, float* rotations, float* positions,
        int32_t node_count)
    {
        if (animation == nullptr || rotations == nullptr || positions == nullptr || take < 0
            || static_cast<size_t>(take) >= animation->takes.size()
            || node_count != static_cast<int32_t>(animation->nodes.size()))
        {
            return VV_MODEL_INVALID_ARGUMENT;
        }

        const ufbx_anim* anim = animation->scene->anim_stacks.data[take]->anim;
        for (size_t i = 0; i < animation->nodes.size(); i++)
        {
            const ufbx_transform transform = ufbx_evaluate_transform(anim, animation->nodes[i], time);
            vv::model::PutTransform(transform, animation->extra_scale, rotations + (i * 4), positions + (i * 3));
        }

        return VV_MODEL_OK;
    }

    VV_MODEL_API void vv_model_free(vv_model* model)
    {
        delete model;
    }

    VV_MODEL_API int32_t vv_model_node_count(const vv_model* model)
    {
        return model != nullptr ? static_cast<int32_t>(model->data.nodes.size()) : 0;
    }

    VV_MODEL_API const vv_model_node* vv_model_nodes(const vv_model* model)
    {
        return model != nullptr && !model->data.nodes.empty() ? model->data.nodes.data() : nullptr;
    }

    VV_MODEL_API int32_t vv_model_mesh_count(const vv_model* model)
    {
        return model != nullptr ? static_cast<int32_t>(model->data.meshes.size()) : 0;
    }

    VV_MODEL_API const vv_model_mesh* vv_model_meshes(const vv_model* model)
    {
        return model != nullptr && !model->data.meshes.empty() ? model->data.meshes.data() : nullptr;
    }
}
