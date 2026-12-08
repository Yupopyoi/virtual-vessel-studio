// Pixel work of the mascot window, pure so it is tested directly.

#ifndef VV_MASCOT_PIXELS_H
#define VV_MASCOT_PIXELS_H

#include <cstdint>

namespace vv::mascot
{
    // Converts straight RGBA (rows from the bottom when bottomUp) into premultiplied BGRA rows from the top,
    // which UpdateLayeredWindow takes. `out` holds width × height × 4 bytes.
    void ToPremultipliedBgra(const uint8_t* rgba, int32_t width, int32_t height, bool bottomUp, uint8_t* out);

    struct Rect
    {
        int32_t x;
        int32_t y;
        int32_t width;
        int32_t height;
    };

    // The window's new place for a new size, keeping its bottom center where it was, so the avatar's feet
    // stay put when it grows or shrinks.
    Rect KeepBottomCenter(const Rect& current, int32_t width, int32_t height);
}

#endif
