#include "mascot_window.h"

#include <shellapi.h>

#include <condition_variable>
#include <cstring>

#include "vv_mascot.h"

namespace vv::mascot
{
    namespace
    {
        const wchar_t* const ClassName = L"VirtualVesselMascot";

        constexpr UINT FrameMessage = WM_APP + 1;
        constexpr UINT TopmostMessage = WM_APP + 2;
        constexpr UINT IconMessage = WM_APP + 3;
        constexpr UINT IconId = 1;

        // The caller polls every frame. When it stops for this long, it has most likely lost the mascot without
        // closing it (an Editor's Play stopped abnormally, a crash in managed code), and the window hides with its
        // icon rather than staying on the desktop until the process ends. It comes back when contact resumes.
        constexpr uint64_t AbandonedAfterMs = 5000;
        constexpr UINT_PTR WatchdogTimer = 1;
        constexpr UINT WatchdogIntervalMs = 1000;

        // The menu's item IDs are the commands themselves.
        constexpr UINT MenuLeave = VV_MASCOT_COMMAND_LEAVE;
        constexpr UINT MenuTopmost = VV_MASCOT_COMMAND_TOPMOST;
        constexpr UINT MenuLarger = VV_MASCOT_COMMAND_LARGER;
        constexpr UINT MenuSmaller = VV_MASCOT_COMMAND_SMALLER;

        // Commands nobody polls stop piling up here.
        constexpr size_t MaxCommands = 64;

        ATOM RegisterClassOnce()
        {
            static ATOM s_class = 0;
            if (s_class == 0)
            {
                WNDCLASSEXW windowClass = {};
                windowClass.cbSize = sizeof(windowClass);
                windowClass.lpfnWndProc = DefWindowProcW;
                windowClass.hInstance = GetModuleHandleW(nullptr);
                windowClass.hCursor = LoadCursorW(nullptr, IDC_SIZEALL);
                windowClass.lpszClassName = ClassName;
                s_class = RegisterClassExW(&windowClass);
            }

            return s_class;
        }
    }

    MascotWindow::MascotWindow(Labels labels, Rect bounds, bool topmost)
        : _labels(std::move(labels)), _bounds(bounds), _topmost(topmost)
    {
    }

    MascotWindow::~MascotWindow()
    {
        if (_thread.joinable())
        {
            HWND window;
            {
                std::lock_guard<std::mutex> guard(_lock);
                window = _window;
            }

            if (window != nullptr)
            {
                PostMessageW(window, WM_CLOSE, 0, 0);
            }

            _thread.join();
        }
    }

    bool MascotWindow::Start()
    {
        // The window thread runs code of this DLL. Unity unloads plugins while quitting, also when the caller never
        // closed the mascot (the Editor closed during Play); unloading under the running thread kept the process
        // alive with the window shown (user's report, 2026-12-01). Pinned, the DLL stays until the process ends,
        // which takes the thread and the window with it.
        HMODULE self = nullptr;
        GetModuleHandleExW(
            GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
            reinterpret_cast<LPCWSTR>(&MascotWindow::WindowProcedure),
            &self);
        _thread = std::thread([this] { Run(); });
        std::unique_lock<std::mutex> guard(_lock);
        _started.wait(guard, [this] { return _ready || _failed; });
        return _ready;
    }

    void MascotWindow::Touch()
    {
        _lastContact.store(GetTickCount64());
    }

    void MascotWindow::Submit(const uint8_t* rgba, int32_t width, int32_t height, bool bottomUp)
    {
        Touch();
        HWND window;
        {
            std::lock_guard<std::mutex> guard(_lock);
            _pending.resize(static_cast<size_t>(width) * height * 4);
            ToPremultipliedBgra(rgba, width, height, bottomUp, _pending.data());
            _pendingWidth = width;
            _pendingHeight = height;
            bool posted = _hasPending;
            _hasPending = true;
            window = posted ? nullptr : _window;
        }

        // One message per waiting frame: a newer frame replaces the waiting one without another message.
        if (window != nullptr)
        {
            PostMessageW(window, FrameMessage, 0, 0);
        }
    }

    bool MascotWindow::Poll(int32_t* command)
    {
        Touch();
        std::lock_guard<std::mutex> guard(_lock);
        if (_commands.empty())
        {
            return false;
        }

        *command = _commands.front();
        _commands.pop_front();
        return true;
    }

    void MascotWindow::SetTopmost(bool topmost)
    {
        HWND window;
        {
            std::lock_guard<std::mutex> guard(_lock);
            _topmost = topmost;
            window = _window;
        }

        if (window != nullptr)
        {
            PostMessageW(window, TopmostMessage, 0, 0);
        }
    }

    void MascotWindow::SetResizable(bool canGrow, bool canShrink)
    {
        // Read when the menu opens; nothing to redraw.
        std::lock_guard<std::mutex> guard(_lock);
        _canGrow = canGrow;
        _canShrink = canShrink;
    }

    Rect MascotWindow::Bounds()
    {
        std::lock_guard<std::mutex> guard(_lock);
        return _bounds;
    }

    Rect MascotWindow::Current() const
    {
        RECT rect;
        GetWindowRect(_window, &rect);
        return Rect{ rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top };
    }

    void MascotWindow::Push(int32_t command)
    {
        std::lock_guard<std::mutex> guard(_lock);
        if (_commands.size() < MaxCommands)
        {
            _commands.push_back(command);
        }
    }

    void MascotWindow::Run()
    {
        if (RegisterClassOnce() == 0)
        {
            std::lock_guard<std::mutex> guard(_lock);
            _failed = true;
            _started.notify_all();
            return;
        }

        // A tool window has no taskbar button; the notification-area icon stands for it instead.
        DWORD extended = WS_EX_LAYERED | WS_EX_TOOLWINDOW | (_topmost ? WS_EX_TOPMOST : 0);
        HWND window = CreateWindowExW(
            extended, ClassName, _labels.tooltip.c_str(), WS_POPUP,
            _bounds.x, _bounds.y, _bounds.width, _bounds.height,
            nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
        if (window == nullptr)
        {
            std::lock_guard<std::mutex> guard(_lock);
            _failed = true;
            _started.notify_all();
            return;
        }

        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(this));
        SetWindowLongPtrW(window, GWLP_WNDPROC, reinterpret_cast<LONG_PTR>(&MascotWindow::WindowProcedure));
        _taskbarCreated = RegisterWindowMessageW(L"TaskbarCreated");
        {
            std::lock_guard<std::mutex> guard(_lock);
            _window = window;
            _ready = true;
            _started.notify_all();
        }

        AddIcon();
        Touch();
        SetTimer(_window, WatchdogTimer, WatchdogIntervalMs, nullptr);
        HDC screen = GetDC(nullptr);
        _memory = CreateCompatibleDC(screen);
        ReleaseDC(nullptr, screen);

        MSG message;
        while (GetMessageW(&message, nullptr, 0, 0) > 0)
        {
            TranslateMessage(&message);
            DispatchMessageW(&message);
        }

        if (_bitmap != nullptr)
        {
            SelectObject(_memory, _previousBitmap);
            DeleteObject(_bitmap);
        }

        DeleteDC(_memory);
    }

    LRESULT CALLBACK MascotWindow::WindowProcedure(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        auto self = reinterpret_cast<MascotWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
        return self != nullptr ? self->Handle(message, wParam, lParam) : DefWindowProcW(window, message, wParam, lParam);
    }

    LRESULT MascotWindow::Handle(UINT message, WPARAM wParam, LPARAM lParam)
    {
        switch (message)
        {
            case FrameMessage:
                Draw();
                return 0;
            case WM_TIMER:
                if (wParam == WatchdogTimer)
                {
                    CheckContact();
                }

                return 0;
            case TopmostMessage:
            {
                bool topmost;
                {
                    std::lock_guard<std::mutex> guard(_lock);
                    topmost = _topmost;
                }

                SetWindowPos(_window, topmost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                return 0;
            }
            case WM_NCHITTEST:
                // Only drawn pixels reach here (a layered window lets clicks on transparent pixels through), and
                // the caption makes Windows move the window when the avatar is dragged.
                return HTCAPTION;
            case WM_NCRBUTTONUP:
                ShowMenu();
                return 0;
            case WM_EXITSIZEMOVE:
            {
                Rect current = Current();
                {
                    std::lock_guard<std::mutex> guard(_lock);
                    _bounds = current;
                }

                Push(VV_MASCOT_COMMAND_MOVED);
                return 0;
            }
            case IconMessage:
                if (LOWORD(lParam) == WM_LBUTTONUP)
                {
                    BringToFront();
                }
                else if (LOWORD(lParam) == WM_RBUTTONUP || LOWORD(lParam) == WM_CONTEXTMENU)
                {
                    ShowMenu();
                }

                return 0;
            case WM_COMMAND:
                if (LOWORD(wParam) >= MenuLeave && LOWORD(wParam) <= MenuSmaller)
                {
                    Push(LOWORD(wParam));
                }

                return 0;
            case WM_CLOSE:
                DestroyWindow(_window);
                return 0;
            case WM_DESTROY:
                KillTimer(_window, WatchdogTimer);
                RemoveIcon();

                {
                    std::lock_guard<std::mutex> guard(_lock);
                    _window = nullptr;
                }

                PostQuitMessage(0);
                return 0;
            default:
                // Explorer restarted: its notification area lost the icon.
                if (message == _taskbarCreated && _taskbarCreated != 0 && !_abandoned)
                {
                    _iconAdded = false;
                    AddIcon();
                    return 0;
                }

                return DefWindowProcW(_window, message, wParam, lParam);
        }
    }

    void MascotWindow::BringToFront()
    {
        bool topmost;
        {
            std::lock_guard<std::mutex> guard(_lock);
            topmost = _topmost;
        }

        // Raising through the topmost band puts the window above every ordinary window without taking the focus;
        // it then drops back to ordinary when "always on top" is off.
        SetWindowPos(_window, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        if (!topmost)
        {
            SetWindowPos(_window, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    void MascotWindow::CheckContact()
    {
        bool stale = GetTickCount64() - _lastContact.load() > AbandonedAfterMs;
        if (stale && !_abandoned)
        {
            _abandoned = true;
            ShowWindow(_window, SW_HIDE);
            RemoveIcon();
        }
        else if (!stale && _abandoned)
        {
            _abandoned = false;
            if (_shown)
            {
                ShowWindow(_window, SW_SHOWNOACTIVATE);
            }

            AddIcon();
        }
    }

    void MascotWindow::RemoveIcon()
    {
        if (_iconAdded)
        {
            NOTIFYICONDATAW icon = {};
            icon.cbSize = sizeof(icon);
            icon.hWnd = _window;
            icon.uID = IconId;
            Shell_NotifyIconW(NIM_DELETE, &icon);
            _iconAdded = false;
        }
    }

    void MascotWindow::AddIcon()
    {
        NOTIFYICONDATAW icon = {};
        icon.cbSize = sizeof(icon);
        icon.hWnd = _window;
        icon.uID = IconId;
        icon.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
        icon.uCallbackMessage = IconMessage;

        // The application's own icon, from its executable; Windows' default when it has none.
        wchar_t path[MAX_PATH] = {};
        GetModuleFileNameW(nullptr, path, MAX_PATH);
        icon.hIcon = ExtractIconW(GetModuleHandleW(nullptr), path, 0);
        if (icon.hIcon == nullptr || icon.hIcon == reinterpret_cast<HICON>(1))
        {
            icon.hIcon = LoadIconW(nullptr, IDI_APPLICATION);
        }

        wcsncpy_s(icon.szTip, _labels.tooltip.c_str(), _TRUNCATE);
        _iconAdded = Shell_NotifyIconW(NIM_ADD, &icon) != FALSE;
    }

    void MascotWindow::ShowMenu()
    {
        bool topmost;
        bool canGrow;
        bool canShrink;
        {
            std::lock_guard<std::mutex> guard(_lock);
            topmost = _topmost;
            canGrow = _canGrow;
            canShrink = _canShrink;
        }

        HMENU menu = CreatePopupMenu();
        AppendMenuW(menu, MF_STRING | (canGrow ? 0 : MF_GRAYED), MenuLarger, _labels.larger.c_str());
        AppendMenuW(menu, MF_STRING | (canShrink ? 0 : MF_GRAYED), MenuSmaller, _labels.smaller.c_str());
        AppendMenuW(menu, MF_STRING | (topmost ? MF_CHECKED : MF_UNCHECKED), MenuTopmost, _labels.topmost.c_str());
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING, MenuLeave, _labels.leave.c_str());

        POINT cursor;
        GetCursorPos(&cursor);

        // The menu closes when clicking elsewhere only if its window is in front (TrackPopupMenu's remarks).
        SetForegroundWindow(_window);
        TrackPopupMenu(menu, TPM_RIGHTBUTTON, cursor.x, cursor.y, 0, _window, nullptr);
        PostMessageW(_window, WM_NULL, 0, 0);
        DestroyMenu(menu);
    }

    void MascotWindow::Draw()
    {
        int32_t width;
        int32_t height;
        {
            std::lock_guard<std::mutex> guard(_lock);
            if (!_hasPending)
            {
                return;
            }

            width = _pendingWidth;
            height = _pendingHeight;
            if (width != _bitmapWidth || height != _bitmapHeight)
            {
                BITMAPINFO info = {};
                info.bmiHeader.biSize = sizeof(info.bmiHeader);
                info.bmiHeader.biWidth = width;
                info.bmiHeader.biHeight = -height;  // Rows from the top.
                info.bmiHeader.biPlanes = 1;
                info.bmiHeader.biBitCount = 32;
                info.bmiHeader.biCompression = BI_RGB;
                void* bits = nullptr;
                HBITMAP bitmap = CreateDIBSection(_memory, &info, DIB_RGB_COLORS, &bits, nullptr, 0);
                if (bitmap == nullptr)
                {
                    _hasPending = false;
                    return;
                }

                HGDIOBJ previous = SelectObject(_memory, bitmap);
                if (_bitmap != nullptr)
                {
                    DeleteObject(_bitmap);
                }
                else
                {
                    _previousBitmap = previous;
                }

                _bitmap = bitmap;
                _bits = bits;
                _bitmapWidth = width;
                _bitmapHeight = height;
            }

            std::memcpy(_bits, _pending.data(), _pending.size());
            _hasPending = false;
        }

        // The window's place now, which the user may be dragging: it moves only when the size changes.
        Rect bounds = _shown ? Current() : Bounds();
        bool resized = bounds.width != width || bounds.height != height;
        if (resized)
        {
            bounds = KeepBottomCenter(bounds, width, height);
        }

        {
            std::lock_guard<std::mutex> guard(_lock);
            _bounds = bounds;
        }

        POINT position = { bounds.x, bounds.y };
        SIZE size = { width, height };
        POINT origin = { 0, 0 };
        BLENDFUNCTION blend = { AC_SRC_OVER, 0, 255, AC_SRC_ALPHA };
        HDC screen = GetDC(nullptr);
        UpdateLayeredWindow(_window, screen, resized || !_shown ? &position : nullptr, &size, _memory, &origin, 0, &blend, ULW_ALPHA);
        ReleaseDC(nullptr, screen);
        if (!_shown && !_abandoned)
        {
            ShowWindow(_window, SW_SHOWNOACTIVATE);
            _shown = true;
        }
    }
}
