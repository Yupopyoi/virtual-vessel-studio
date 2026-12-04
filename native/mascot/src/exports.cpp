// The C ABI of vv_mascot.h. Every function checks its arguments and keeps C++ exceptions from crossing
// into the caller.

#include "vv_mascot.h"

#include <memory>
#include <new>

#include "mascot_window.h"

struct vv_mascot
{
    explicit vv_mascot(std::unique_ptr<vv::mascot::MascotWindow> opened)
        : window(std::move(opened))
    {
    }

    std::unique_ptr<vv::mascot::MascotWindow> window;
};

namespace
{
    // Large enough for any monitor; a frame or window beyond it is a caller's mistake.
    constexpr int32_t MaxSide = 8192;

    bool ValidSize(int32_t width, int32_t height)
    {
        return width > 0 && height > 0 && width <= MaxSide && height <= MaxSide;
    }

    bool Set(const wchar_t* text)
    {
        return text != nullptr && text[0] != L'\0';
    }

    struct HostSearch
    {
        DWORD process;
        HWND found;
    };

    // The application's main window: a visible or hidden top-level window of this process with no owner,
    // other than the mascot's own.
    BOOL CALLBACK FindHost(HWND window, LPARAM state)
    {
        auto search = reinterpret_cast<HostSearch*>(state);
        DWORD process = 0;
        GetWindowThreadProcessId(window, &process);
        wchar_t className[64] = {};
        GetClassNameW(window, className, 64);
        if (process == search->process && GetWindow(window, GW_OWNER) == nullptr
            && wcscmp(className, L"VirtualVesselMascot") != 0 && wcscmp(className, L"UnityWndClass") == 0)
        {
            search->found = window;
            return FALSE;
        }

        return TRUE;
    }
}

extern "C"
{
    int32_t vv_mascot_api_version(void)
    {
        return VV_MASCOT_API_VERSION;
    }

    int32_t vv_mascot_open(
        const vv_mascot_labels* labels, int32_t x, int32_t y, int32_t width, int32_t height, int32_t topmost, vv_mascot** mascot)
    {
        if (mascot == nullptr)
        {
            return VV_MASCOT_INVALID_ARGUMENT;
        }

        *mascot = nullptr;
        if (labels == nullptr || !Set(labels->leave) || !Set(labels->topmost) || !Set(labels->larger)
            || !Set(labels->smaller) || !Set(labels->tooltip) || !ValidSize(width, height))
        {
            return VV_MASCOT_INVALID_ARGUMENT;
        }

        try
        {
            vv::mascot::Labels copied{ labels->leave, labels->topmost, labels->larger, labels->smaller, labels->tooltip };
            auto window = std::make_unique<vv::mascot::MascotWindow>(std::move(copied), vv::mascot::Rect{ x, y, width, height }, topmost != 0);
            if (!window->Start())
            {
                return VV_MASCOT_SYSTEM_ERROR;
            }

            *mascot = new vv_mascot(std::move(window));
            return VV_MASCOT_OK;
        }
        catch (const std::bad_alloc&)
        {
            return VV_MASCOT_OUT_OF_MEMORY;
        }
        catch (...)
        {
            return VV_MASCOT_SYSTEM_ERROR;
        }
    }

    int32_t vv_mascot_submit(vv_mascot* mascot, const uint8_t* rgba, int32_t width, int32_t height, int32_t bottom_up)
    {
        if (mascot == nullptr || rgba == nullptr || !ValidSize(width, height))
        {
            return VV_MASCOT_INVALID_ARGUMENT;
        }

        try
        {
            mascot->window->Submit(rgba, width, height, bottom_up != 0);
            return VV_MASCOT_OK;
        }
        catch (const std::bad_alloc&)
        {
            return VV_MASCOT_OUT_OF_MEMORY;
        }
        catch (...)
        {
            return VV_MASCOT_SYSTEM_ERROR;
        }
    }

    int32_t vv_mascot_poll(vv_mascot* mascot, int32_t* command)
    {
        if (mascot == nullptr || command == nullptr)
        {
            return VV_MASCOT_INVALID_ARGUMENT;
        }

        return mascot->window->Poll(command) ? 1 : 0;
    }

    int32_t vv_mascot_set_topmost(vv_mascot* mascot, int32_t topmost)
    {
        if (mascot == nullptr)
        {
            return VV_MASCOT_INVALID_ARGUMENT;
        }

        mascot->window->SetTopmost(topmost != 0);
        return VV_MASCOT_OK;
    }

    int32_t vv_mascot_set_resizable(vv_mascot* mascot, int32_t can_grow, int32_t can_shrink)
    {
        if (mascot == nullptr)
        {
            return VV_MASCOT_INVALID_ARGUMENT;
        }

        mascot->window->SetResizable(can_grow != 0, can_shrink != 0);
        return VV_MASCOT_OK;
    }

    int32_t vv_mascot_bounds(vv_mascot* mascot, int32_t* x, int32_t* y, int32_t* width, int32_t* height)
    {
        if (mascot == nullptr || x == nullptr || y == nullptr || width == nullptr || height == nullptr)
        {
            return VV_MASCOT_INVALID_ARGUMENT;
        }

        vv::mascot::Rect bounds = mascot->window->Bounds();
        *x = bounds.x;
        *y = bounds.y;
        *width = bounds.width;
        *height = bounds.height;
        return VV_MASCOT_OK;
    }

    void vv_mascot_close(vv_mascot* mascot)
    {
        delete mascot;
    }

    int32_t vv_mascot_show_host(int32_t show)
    {
        HostSearch search{ GetCurrentProcessId(), nullptr };
        EnumWindows(&FindHost, reinterpret_cast<LPARAM>(&search));
        if (search.found == nullptr)
        {
            return VV_MASCOT_SYSTEM_ERROR;
        }

        // Minimized, not hidden: with its window hidden (SW_HIDE), Unity's player drew the Mascot Camera's avatar
        // small and with parts missing, while minimized or still shown it drew it right (desktop mascot detailed
        // design 4). SW_RESTORE brings it back to its size before, maximized or not.
        ShowWindow(search.found, show != 0 ? SW_RESTORE : SW_SHOWMINNOACTIVE);
        if (show != 0)
        {
            SetForegroundWindow(search.found);
        }

        return VV_MASCOT_OK;
    }
}
