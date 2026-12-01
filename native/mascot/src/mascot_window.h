// The mascot's layered window and notification-area icon, on a thread of their own.

#ifndef VV_MASCOT_WINDOW_H
#define VV_MASCOT_WINDOW_H

#include <windows.h>

#include <atomic>
#include <condition_variable>
#include <cstdint>
#include <deque>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#include "pixels.h"

namespace vv::mascot
{
    struct Labels
    {
        std::wstring leave;
        std::wstring topmost;
        std::wstring larger;
        std::wstring smaller;
        std::wstring tooltip;
    };

    // The window thread creates the window, runs its messages, and draws the latest frame. Other threads
    // hand frames and settings over under a lock and post a message; they never touch the window's drawing.
    class MascotWindow
    {
    public:
        MascotWindow(Labels labels, Rect bounds, bool topmost);
        ~MascotWindow();

        MascotWindow(const MascotWindow&) = delete;
        MascotWindow& operator=(const MascotWindow&) = delete;

        // Starts the thread and waits until the window exists. False when it could not be created.
        bool Start();

        void Submit(const uint8_t* rgba, int32_t width, int32_t height, bool bottomUp);
        bool Poll(int32_t* command);
        void SetTopmost(bool topmost);
        void SetResizable(bool canGrow, bool canShrink);
        Rect Bounds();

    private:
        static LRESULT CALLBACK WindowProcedure(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
        LRESULT Handle(UINT message, WPARAM wParam, LPARAM lParam);
        void Run();
        void Draw();
        void ShowMenu();
        void BringToFront();
        void Push(int32_t command);
        Rect Current() const;
        void AddIcon();
        void RemoveIcon();
        void CheckContact();
        void Touch();

        Labels _labels;
        Rect _bounds;
        bool _topmost;
        bool _canGrow = true;
        bool _canShrink = true;

        std::thread _thread;
        std::mutex _lock;
        std::condition_variable _started;
        bool _ready = false;
        bool _failed = false;
        HWND _window = nullptr;

        // The latest frame, converted, waiting for the window thread; replaced by a newer one.
        std::vector<uint8_t> _pending;
        int32_t _pendingWidth = 0;
        int32_t _pendingHeight = 0;
        bool _hasPending = false;
        std::deque<int32_t> _commands;

        // When the caller last submitted or polled, in GetTickCount64 milliseconds; read by the watchdog.
        std::atomic<uint64_t> _lastContact{ 0 };

        // Owned by the window thread.
        HDC _memory = nullptr;
        HBITMAP _bitmap = nullptr;
        HGDIOBJ _previousBitmap = nullptr;
        void* _bits = nullptr;
        int32_t _bitmapWidth = 0;
        int32_t _bitmapHeight = 0;
        bool _shown = false;
        bool _iconAdded = false;
        bool _abandoned = false;
        UINT _taskbarCreated = 0;
    };
}

#endif
