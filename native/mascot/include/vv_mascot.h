// VirtualVessel.Mascot.Native: the desktop mascot window (desktop mascot design). A borderless layered
// window, on a thread of its own, shows frames the caller renders with their alpha, so the desktop shows
// through around the avatar and clicks on transparent pixels reach the windows behind it. Dragging the
// avatar moves the window; its right-click menu and a notification-area icon give commands back. A click
// on the icon brings the window in front of the others.
//
// The caller uses a mascot from one thread at a time (the managed main thread). The window thread never
// calls back into the caller: commands wait in a queue for vv_mascot_poll. The caller polls every frame; when
// it has not polled or submitted for 5 seconds, the window and its icon hide until it does again, so a mascot
// its caller lost without closing does not stay on the desktop.

#ifndef VV_MASCOT_H
#define VV_MASCOT_H

#include <stdint.h>
#include <wchar.h>

#if defined(VV_MASCOT_EXPORTS)
#define VV_MASCOT_API __declspec(dllexport)
#else
#define VV_MASCOT_API __declspec(dllimport)
#endif

#ifdef __cplusplus
extern "C"
{
#endif

// Changes whenever a function or a structure changes; the managed side refuses another version.
#define VV_MASCOT_API_VERSION 2

// Function results.
#define VV_MASCOT_OK 0
#define VV_MASCOT_INVALID_ARGUMENT (-1)
#define VV_MASCOT_OUT_OF_MEMORY (-2)
#define VV_MASCOT_SYSTEM_ERROR (-3)

// Commands from the menu and the icon (vv_mascot_poll).
#define VV_MASCOT_COMMAND_LEAVE 1    // Back to the application's window: the menu's item.
#define VV_MASCOT_COMMAND_TOPMOST 2  // The user turned "always on top" over; the caller decides and sets it.
#define VV_MASCOT_COMMAND_LARGER 3
#define VV_MASCOT_COMMAND_SMALLER 4
#define VV_MASCOT_COMMAND_MOVED 5    // The user finished dragging the window; read vv_mascot_bounds to keep it.

// The menu's and the icon's text, in the user's language. Each must be set.
typedef struct vv_mascot_labels
{
    const wchar_t* leave;
    const wchar_t* topmost;
    const wchar_t* larger;
    const wchar_t* smaller;
    const wchar_t* tooltip;
} vv_mascot_labels;

typedef struct vv_mascot vv_mascot;

VV_MASCOT_API int32_t vv_mascot_api_version(void);

// Opens the window at (x, y), physical screen pixels, width × height, hidden until the first frame. The
// window and the icon live until vv_mascot_close.
VV_MASCOT_API int32_t vv_mascot_open(
    const vv_mascot_labels* labels, int32_t x, int32_t y, int32_t width, int32_t height, int32_t topmost, vv_mascot** mascot);

// Shows a frame: rgba is width × height pixels of straight (not premultiplied) RGBA, 4 bytes each, rows
// from the bottom when bottom_up is set (as a GPU readback gives them). The pixels are copied; the window
// takes its size from the frame, keeping its bottom center where it was.
VV_MASCOT_API int32_t vv_mascot_submit(vv_mascot* mascot, const uint8_t* rgba, int32_t width, int32_t height, int32_t bottom_up);

// Takes the oldest waiting command into *command and returns 1, or returns 0 when none waits.
VV_MASCOT_API int32_t vv_mascot_poll(vv_mascot* mascot, int32_t* command);

VV_MASCOT_API int32_t vv_mascot_set_topmost(vv_mascot* mascot, int32_t topmost);

// Whether the menu's "larger" and "smaller" can be chosen; at the largest or smallest size they show grayed.
VV_MASCOT_API int32_t vv_mascot_set_resizable(vv_mascot* mascot, int32_t can_grow, int32_t can_shrink);

// The window's place and size now, physical screen pixels.
VV_MASCOT_API int32_t vv_mascot_bounds(vv_mascot* mascot, int32_t* x, int32_t* y, int32_t* width, int32_t* height);

// Closes the window and the icon and frees the mascot. Null does nothing.
VV_MASCOT_API void vv_mascot_close(vv_mascot* mascot);

// Hides (show 0) or shows again (show 1) this process's main window, the application's own, while the mascot
// is out. Only windows of this process are touched.
VV_MASCOT_API int32_t vv_mascot_show_host(int32_t show);

#ifdef __cplusplus
}
#endif

#endif
