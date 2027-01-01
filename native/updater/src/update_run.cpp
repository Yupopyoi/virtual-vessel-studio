#include "update_run.h"

#include "file_swap.h"

#include <Windows.h>

#include <memory>
#include <type_traits>

namespace vv::updater
{
    namespace
    {
        struct CloseHandleDeleter
        {
            void operator()(HANDLE handle) const
            {
                CloseHandle(handle);
            }
        };

        using UniqueHandle = std::unique_ptr<std::remove_pointer_t<HANDLE>, CloseHandleDeleter>;

        // Past 260 characters Windows needs this form; the work folder makes every path a little longer.
        std::filesystem::path Long(const std::filesystem::path& path)
        {
            const std::wstring text = std::filesystem::absolute(path).make_preferred().native();
            if (text.starts_with(L"\\\\?\\"))
            {
                return text;
            }

            return text.starts_with(L"\\\\") ? L"\\\\?\\UNC\\" + text.substr(2) : L"\\\\?\\" + text;
        }

        // False when the process is still there after the wait. One that is gone already has no handle.
        bool WaitForExit(std::uint32_t process_id, std::chrono::milliseconds wait)
        {
            const UniqueHandle process(process_id == 0 ? nullptr : OpenProcess(SYNCHRONIZE, FALSE, process_id));
            return !process || WaitForSingleObject(process.get(), static_cast<DWORD>(wait.count())) == WAIT_OBJECT_0;
        }

        UniqueHandle Start(const std::filesystem::path& app, const std::wstring& executable)
        {
            const std::filesystem::path program = app / executable;
            std::wstring command = L"\"" + program.native() + L"\"";
            STARTUPINFOW startup = {};
            startup.cb = sizeof(startup);
            PROCESS_INFORMATION information = {};

            // For a damaged program Windows shows a message box and waits for it to be closed, which would hold up
            // putting the old version back. The application itself starts with the usual mode.
            DWORD mode = 0;
            SetThreadErrorMode(SEM_FAILCRITICALERRORS | SEM_NOOPENFILEERRORBOX, &mode);
            const BOOL created = CreateProcessW(
                program.c_str(), command.data(), nullptr, nullptr, FALSE, CREATE_DEFAULT_ERROR_MODE, nullptr, app.c_str(), &startup, &information);
            SetThreadErrorMode(mode, nullptr);
            if (!created)
            {
                return nullptr;
            }

            CloseHandle(information.hThread);
            return UniqueHandle(information.hProcess);
        }

        enum class StartResult
        {
            Started,
            Ended,
            StillWaiting,
        };

        StartResult WaitForStart(HANDLE process, const std::filesystem::path& started, std::chrono::milliseconds wait)
        {
            const auto deadline = std::chrono::steady_clock::now() + wait;
            for (;;)
            {
                const bool ended = WaitForSingleObject(process, 200) == WAIT_OBJECT_0;

                // Looked at after the process: one that started and then ended at once did start.
                if (GetFileAttributesW(started.c_str()) != INVALID_FILE_ATTRIBUTES)
                {
                    return StartResult::Started;
                }

                if (ended)
                {
                    return StartResult::Ended;
                }

                if (std::chrono::steady_clock::now() >= deadline)
                {
                    return StartResult::StillWaiting;
                }
            }
        }
    }

    Outcome Run(const RunOptions& options, const std::function<void(const std::wstring&)>& log)
    {
        const std::filesystem::path app = std::filesystem::absolute(options.app);
        const std::filesystem::path work = Long(app) / kWorkFolder;
        const std::filesystem::path started = work / kStartedFile;
        if (!WaitForExit(options.process_id, options.exit_wait))
        {
            // Still running, so nothing may change, and nothing needs to be started.
            log(L"The application did not close; nothing was changed.");
            return Outcome::KeptOld;
        }

        DeleteFileW(started.c_str());
        FileSwap swap(Long(app), work / kNextFolder, work / kPreviousFolder, options.patience);
        if (!swap.Apply())
        {
            log(L"The files were not replaced: " + swap.Problem() + L".");
            const bool running = Start(app, options.executable) != nullptr;
            log(running ? L"The installed version was started again." : L"The installed version could not be started.");
            return running ? Outcome::KeptOld : Outcome::Broken;
        }

        log(L"The files were replaced.");
        StartResult result = StartResult::Ended;
        if (const UniqueHandle process = Start(app, options.executable))
        {
            result = WaitForStart(process.get(), started, options.start_wait);
        }

        if (result == StartResult::Started)
        {
            log(L"The new version started.");
            return Outcome::Updated;
        }

        if (result == StartResult::StillWaiting)
        {
            // Never ended by force: a slow PC may only need longer, and the user may be looking at it.
            log(L"The new version is still starting; it is left as it is.");
            return Outcome::Unconfirmed;
        }

        log(L"The new version ended before it had started; the old one is put back.");
        const bool whole = swap.Undo();
        const bool running = Start(app, options.executable) != nullptr;
        log(whole && running ? L"The old version was put back and started." : L"The old version could not be put back completely.");
        return whole && running ? Outcome::KeptOld : Outcome::Broken;
    }
}
