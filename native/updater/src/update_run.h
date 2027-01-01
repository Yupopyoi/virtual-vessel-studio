#pragma once

#include <chrono>
#include <cstdint>
#include <filesystem>
#include <functional>
#include <string>

namespace vv::updater
{
    /// How the run ended, and the program's exit code.
    enum class Outcome : int
    {
        Updated = 0,

        /// Still starting when the wait ended: the new version stays, and so do the old files until it has started.
        Unconfirmed = 1,

        /// Nothing was changed, or everything was put back; the old version was started again.
        KeptOld = 2,

        /// The old version could not be put back completely.
        Broken = 3,
    };

    struct RunOptions
    {
        /// The application's folder. The new version is in kWorkFolder/next inside it.
        std::filesystem::path app;

        /// The application's program in that folder, such as VirtualVesselStudio.exe.
        std::wstring executable;

        /// The application's process, which must end first.
        std::uint32_t process_id = 0;

        std::chrono::milliseconds exit_wait = std::chrono::minutes(2);
        std::chrono::milliseconds start_wait = std::chrono::minutes(3);
        std::chrono::milliseconds patience = std::chrono::seconds(10);
    };

    /// Everything of an update is in this folder inside the application's, so it is on the same volume.
    inline constexpr wchar_t kWorkFolder[] = L".update";
    inline constexpr wchar_t kNextFolder[] = L"next";
    inline constexpr wchar_t kPreviousFolder[] = L"previous";

    /// Written by the new version once it has started (app update detailed design 6).
    inline constexpr wchar_t kStartedFile[] = L"started.txt";

    /// Waits for the application to end, replaces it, starts it, and waits for it to say that it has started.
    Outcome Run(const RunOptions& options, const std::function<void(const std::wstring&)>& log);
}
