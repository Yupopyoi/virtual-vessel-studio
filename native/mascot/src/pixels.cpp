#include "pixels.h"

namespace vv::mascot
{
    namespace
    {
        // A channel times alpha, rounded, in 0 to 255.
        uint8_t Premultiply(uint8_t channel, uint8_t alpha)
        {
            return static_cast<uint8_t>((channel * alpha + 127) / 255);
        }
    }

    void ToPremultipliedBgra(const uint8_t* rgba, int32_t width, int32_t height, bool bottomUp, uint8_t* out)
    {
        const int32_t rowBytes = width * 4;
        for (int32_t y = 0; y < height; y++)
        {
            const uint8_t* source = rgba + static_cast<int64_t>(bottomUp ? height - 1 - y : y) * rowBytes;
            uint8_t* target = out + static_cast<int64_t>(y) * rowBytes;
            for (int32_t x = 0; x < width; x++)
            {
                const uint8_t alpha = source[3];
                target[0] = Premultiply(source[2], alpha);
                target[1] = Premultiply(source[1], alpha);
                target[2] = Premultiply(source[0], alpha);
                target[3] = alpha;
                source += 4;
                target += 4;
            }
        }
    }

    Rect KeepBottomCenter(const Rect& current, int32_t width, int32_t height)
    {
        const int32_t centerX = current.x + current.width / 2;
        const int32_t bottom = current.y + current.height;
        return Rect{ centerX - width / 2, bottom - height, width, height };
    }
}
