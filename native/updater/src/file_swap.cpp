#include "file_swap.h"

#include "file_list.h"

#include <Windows.h>

#include <algorithm>
#include <cwctype>
#include <set>
#include <thread>

namespace vv::updater
{
    namespace
    {
        std::wstring Lower(const std::filesystem::path& path)
        {
            std::wstring text = path.native();
            std::transform(text.begin(), text.end(), text.begin(), [](wchar_t c) { return static_cast<wchar_t>(std::towlower(c)); });
            return text;
        }

        bool Exists(const std::filesystem::path& path)
        {
            return GetFileAttributesW(path.c_str()) != INVALID_FILE_ATTRIBUTES;
        }

        // Opened by another program for a moment: worth trying again.
        bool IsInUse(DWORD error)
        {
            return error == ERROR_SHARING_VIOLATION || error == ERROR_LOCK_VIOLATION || error == ERROR_ACCESS_DENIED;
        }
    }

    FileSwap::FileSwap(std::filesystem::path app, std::filesystem::path next, std::filesystem::path previous, std::chrono::milliseconds patience)
        : app_(std::move(app)), next_(std::move(next)), previous_(std::move(previous)), patience_(patience)
    {
    }

    bool FileSwap::Apply()
    {
        const auto old_files = ReadFileList(app_);
        const auto new_files = ReadFileList(next_);
        if (!old_files || !new_files)
        {
            problem_ = !old_files ? L"the installed version has no usable file list" : L"the new version has no usable file list";
            return false;
        }

        // Checked before anything moves. A file of the user's where a new one goes is never overwritten.
        std::set<std::wstring> owned;
        for (const auto& file : *old_files)
        {
            owned.insert(Lower(file));
        }

        for (const auto& file : *new_files)
        {
            if (!Exists(next_ / file))
            {
                problem_ = L"the new version lacks " + file.native();
                return false;
            }

            if (Exists(app_ / file) && !owned.contains(Lower(file)))
            {
                problem_ = L"a file that is not the application's is in the way: " + file.native();
                return false;
            }
        }

        for (const auto& file : *old_files)
        {
            // One the user deleted is not missed.
            if (Exists(app_ / file) && !Move(app_ / file, previous_ / file))
            {
                Undo();
                return false;
            }
        }

        for (const auto& file : *new_files)
        {
            if (!Move(next_ / file, app_ / file))
            {
                Undo();
                return false;
            }
        }

        return true;
    }

    bool FileSwap::Undo()
    {
        const std::wstring problem = problem_;
        bool whole = true;
        while (!moved_.empty())
        {
            const auto [from, to] = moved_.back();
            moved_.pop_back();

            // Goes on after a failure: each file put back is one fewer missing.
            std::error_code error;
            std::filesystem::create_directories(from.parent_path(), error);
            const auto deadline = std::chrono::steady_clock::now() + patience_;
            while (!MoveFileExW(to.c_str(), from.c_str(), MOVEFILE_WRITE_THROUGH))
            {
                if (!IsInUse(GetLastError()) || std::chrono::steady_clock::now() >= deadline)
                {
                    whole = false;
                    break;
                }

                std::this_thread::sleep_for(std::chrono::milliseconds(50));
            }
        }

        problem_ = problem;
        return whole;
    }

    bool FileSwap::Move(const std::filesystem::path& from, const std::filesystem::path& to)
    {
        std::error_code error;
        std::filesystem::create_directories(to.parent_path(), error);
        const auto deadline = std::chrono::steady_clock::now() + patience_;
        for (;;)
        {
            if (MoveFileExW(from.c_str(), to.c_str(), 0))
            {
                moved_.emplace_back(from, to);
                return true;
            }

            const DWORD failure = GetLastError();
            if (!IsInUse(failure) || std::chrono::steady_clock::now() >= deadline)
            {
                problem_ = from.native() + L" could not be moved (Windows error " + std::to_wstring(failure) + L")";
                return false;
            }

            std::this_thread::sleep_for(std::chrono::milliseconds(50));
        }
    }
}
