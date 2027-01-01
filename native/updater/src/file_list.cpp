#include "file_list.h"

#include <Windows.h>

#include <fstream>
#include <iterator>

namespace vv::updater
{
    namespace
    {
        constexpr std::size_t kMaxListBytes = 4 * 1024 * 1024;

        std::optional<std::wstring> FromUtf8(std::string_view text)
        {
            if (text.empty())
            {
                return std::wstring();
            }

            const int length = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text.data(), static_cast<int>(text.size()), nullptr, 0);
            if (length <= 0)
            {
                return std::nullopt;
            }

            std::wstring wide(static_cast<std::size_t>(length), L'\0');
            MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text.data(), static_cast<int>(text.size()), wide.data(), length);
            return wide;
        }
    }

    bool IsSafeRelative(std::wstring_view path)
    {
        if (path.empty())
        {
            return false;
        }

        std::size_t start = 0;
        while (start <= path.size())
        {
            std::size_t end = path.find(L'/', start);
            end = end == std::wstring_view::npos ? path.size() : end;
            const std::wstring_view part = path.substr(start, end - start);

            // Windows drops a trailing dot or space, which would make two names one.
            if (part.empty() || part == L"." || part == L".." || part.back() == L'.' || part.back() == L' ')
            {
                return false;
            }

            for (const wchar_t c : part)
            {
                if (c < 32 || std::wstring_view(L"\\:*?\"<>|").find(c) != std::wstring_view::npos)
                {
                    return false;
                }
            }

            start = end + 1;
        }

        return true;
    }

    std::optional<std::vector<std::filesystem::path>> ParseFileList(std::string_view text)
    {
        std::vector<std::filesystem::path> files;
        std::size_t start = 0;
        while (start < text.size())
        {
            std::size_t end = text.find('\n', start);
            end = end == std::string_view::npos ? text.size() : end;
            std::string_view line = text.substr(start, end - start);
            start = end + 1;
            if (!line.empty() && line.back() == '\r')
            {
                line.remove_suffix(1);
            }

            if (line.empty())
            {
                continue;
            }

            const std::optional<std::wstring> path = FromUtf8(line);
            if (!path || !IsSafeRelative(*path))
            {
                return std::nullopt;
            }

            files.push_back(std::filesystem::path(*path).make_preferred());
        }

        return files.empty() ? std::nullopt : std::optional(std::move(files));
    }

    std::optional<std::vector<std::filesystem::path>> ReadFileList(const std::filesystem::path& folder)
    {
        std::error_code error;
        const std::filesystem::path path = folder / kListName;
        const std::uintmax_t size = std::filesystem::file_size(path, error);
        if (error || size > kMaxListBytes)
        {
            return std::nullopt;
        }

        std::ifstream file(path, std::ios::binary);
        const std::string text((std::istreambuf_iterator<char>(file)), std::istreambuf_iterator<char>());
        return file.bad() ? std::nullopt : ParseFileList(text);
    }
}
