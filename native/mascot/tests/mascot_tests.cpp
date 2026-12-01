// Tests of the mascot plugin. The pixel work is pure and runs anywhere; the C ABI checks open and close a
// real window, which needs a desktop session (as on CI's Windows runners). `--hardware` also shows a
// half-transparent square for two seconds: run it by hand to see it.

#include <windows.h>

#include <chrono>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <thread>
#include <vector>

#include "pixels.h"
#include "vv_mascot.h"

using namespace vv::mascot;

namespace
{
    int s_failures = 0;

    void Check(bool condition, const char* expression, int line)
    {
        if (!condition)
        {
            std::fprintf(stderr, "mascot_tests.cpp(%d): check failed: %s\n", line, expression);
            s_failures++;
        }
    }

#define CHECK(condition) Check((condition), #condition, __LINE__)

    void PixelsArePremultipliedSwappedAndFlipped()
    {
        // Two rows from the bottom: the bottom row opaque red, the top row half-transparent white.
        const uint8_t rgba[] = {
            255, 0, 0, 255,
            255, 255, 255, 128,
        };
        uint8_t out[8] = {};
        ToPremultipliedBgra(rgba, 1, 2, true, out);

        // The top row comes first: white at half alpha, premultiplied to 128.
        CHECK(out[0] == 128 && out[1] == 128 && out[2] == 128 && out[3] == 128);

        // Then the red row, as BGRA.
        CHECK(out[4] == 0 && out[5] == 0 && out[6] == 255 && out[7] == 255);

        uint8_t top[8] = {};
        ToPremultipliedBgra(rgba, 1, 2, false, top);
        CHECK(top[2] == 255 && top[3] == 255);

        const uint8_t clear[] = { 200, 100, 50, 0 };
        uint8_t none[4] = { 9, 9, 9, 9 };
        ToPremultipliedBgra(clear, 1, 1, false, none);
        CHECK(none[0] == 0 && none[1] == 0 && none[2] == 0 && none[3] == 0);
    }

    void ResizingKeepsTheBottomCenter()
    {
        Rect resized = KeepBottomCenter(Rect{ 100, 200, 300, 400 }, 150, 200);
        CHECK(resized.x == 175 && resized.y == 400 && resized.width == 150 && resized.height == 200);
    }

    vv_mascot_labels Labels()
    {
        return vv_mascot_labels{ L"Leave", L"Always on top", L"Larger", L"Smaller", L"Mascot" };
    }

    // This process's mascot window; another program (a running copy of the application) may show its own.
    HWND OwnMascotWindow()
    {
        struct Search
        {
            DWORD process;
            HWND found;
        } search{ GetCurrentProcessId(), nullptr };
        EnumWindows([](HWND window, LPARAM state) -> BOOL {
            auto s = reinterpret_cast<Search*>(state);
            DWORD process = 0;
            GetWindowThreadProcessId(window, &process);
            wchar_t name[64] = {};
            GetClassNameW(window, name, 64);
            if (process == s->process && std::wcscmp(name, L"VirtualVesselMascot") == 0)
            {
                s->found = window;
                return FALSE;
            }

            return TRUE;
        }, reinterpret_cast<LPARAM>(&search));
        return search.found;
    }

    // A caller that stops polling (lost without closing) leaves no window on the desktop; polling again brings it back.
    void AWindowItsCallerLostHides()
    {
        vv_mascot_labels labels = Labels();
        vv_mascot* mascot = nullptr;
        CHECK(vv_mascot_open(&labels, 100, 100, 32, 32, 0, &mascot) == VV_MASCOT_OK);
        if (mascot == nullptr)
        {
            return;
        }

        std::vector<uint8_t> frame(32 * 32 * 4, 255);
        CHECK(vv_mascot_submit(mascot, frame.data(), 32, 32, 0) == VV_MASCOT_OK);
        std::this_thread::sleep_for(std::chrono::milliseconds(300));
        HWND window = OwnMascotWindow();
        CHECK(window != nullptr && IsWindowVisible(window));

        std::this_thread::sleep_for(std::chrono::milliseconds(6500));
        CHECK(window != nullptr && !IsWindowVisible(window));

        int32_t command = 0;
        vv_mascot_poll(mascot, &command);
        std::this_thread::sleep_for(std::chrono::milliseconds(1500));
        CHECK(window != nullptr && IsWindowVisible(window));
        vv_mascot_close(mascot);
        CHECK(OwnMascotWindow() == nullptr);
    }

    void TheAbiChecksItsArguments()
    {
        CHECK(vv_mascot_api_version() == VV_MASCOT_API_VERSION);
        vv_mascot* mascot = reinterpret_cast<vv_mascot*>(1);
        vv_mascot_labels labels = Labels();
        CHECK(vv_mascot_open(nullptr, 0, 0, 10, 10, 0, &mascot) == VV_MASCOT_INVALID_ARGUMENT);
        CHECK(mascot == nullptr);
        CHECK(vv_mascot_open(&labels, 0, 0, 0, 10, 0, &mascot) == VV_MASCOT_INVALID_ARGUMENT);
        labels.leave = L"";
        CHECK(vv_mascot_open(&labels, 0, 0, 10, 10, 0, &mascot) == VV_MASCOT_INVALID_ARGUMENT);
        CHECK(vv_mascot_submit(nullptr, nullptr, 1, 1, 0) == VV_MASCOT_INVALID_ARGUMENT);
        int32_t command = 0;
        CHECK(vv_mascot_poll(nullptr, &command) == VV_MASCOT_INVALID_ARGUMENT);
        CHECK(vv_mascot_set_resizable(nullptr, 1, 1) == VV_MASCOT_INVALID_ARGUMENT);
        vv_mascot_close(nullptr);
    }

    void AWindowOpensTakesFramesAndCloses(bool show)
    {
        vv_mascot_labels labels = Labels();
        vv_mascot* mascot = nullptr;
        CHECK(vv_mascot_open(&labels, 200, 200, 64, 64, 1, &mascot) == VV_MASCOT_OK);
        if (mascot == nullptr)
        {
            return;
        }

        std::vector<uint8_t> frame(96 * 96 * 4);
        for (size_t i = 0; i < frame.size(); i += 4)
        {
            frame[i] = 120;
            frame[i + 1] = 80;
            frame[i + 2] = 220;
            frame[i + 3] = 160;
        }

        CHECK(vv_mascot_submit(mascot, frame.data(), 96, 96, 1) == VV_MASCOT_OK);
        std::this_thread::sleep_for(std::chrono::milliseconds(show ? 2000 : 200));

        int32_t x = 0, y = 0, width = 0, height = 0;
        CHECK(vv_mascot_bounds(mascot, &x, &y, &width, &height) == VV_MASCOT_OK);
        CHECK(width == 96 && height == 96);
        CHECK(x == 200 + 32 - 48 && y == 200 + 64 - 96);

        int32_t command = 0;
        CHECK(vv_mascot_poll(mascot, &command) == 0);
        CHECK(vv_mascot_set_topmost(mascot, 0) == VV_MASCOT_OK);
        CHECK(vv_mascot_set_resizable(mascot, 0, 1) == VV_MASCOT_OK);
        vv_mascot_close(mascot);
    }
}

int main(int argc, char** argv)
{
    bool hardware = argc > 1 && std::strcmp(argv[1], "--hardware") == 0;
    PixelsArePremultipliedSwappedAndFlipped();
    ResizingKeepsTheBottomCenter();
    TheAbiChecksItsArguments();
    AWindowOpensTakesFramesAndCloses(hardware);
    AWindowItsCallerLostHides();
    if (s_failures == 0)
    {
        std::printf("mascot_tests: all passed\n");
    }

    return s_failures == 0 ? 0 : 1;
}
