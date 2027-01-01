#pragma once

#include <chrono>
#include <filesystem>
#include <string>
#include <utility>
#include <vector>

namespace vv::updater
{
    /// Replaces the application's files by the new version's, by moving: the old ones into `previous`, then the new
    /// ones into place. Moves within a volume are quick and copy nothing. Every move is kept, so all can be undone.
    class FileSwap
    {
    public:
        /// `patience`: how long one move is tried again while another program, such as an antivirus scan, has the file open.
        FileSwap(std::filesystem::path app, std::filesystem::path next, std::filesystem::path previous, std::chrono::milliseconds patience = std::chrono::seconds(10));

        /// Moves the files. When one cannot be moved, puts everything back and returns false; `Problem` says why.
        bool Apply();

        /// Puts the old version back. False when a file could not be: the application's folder is then incomplete.
        bool Undo();

        const std::wstring& Problem() const { return problem_; }

    private:
        bool Move(const std::filesystem::path& from, const std::filesystem::path& to);

        std::filesystem::path app_;
        std::filesystem::path next_;
        std::filesystem::path previous_;
        std::chrono::milliseconds patience_;
        std::vector<std::pair<std::filesystem::path, std::filesystem::path>> moved_;
        std::wstring problem_;
    };
}
