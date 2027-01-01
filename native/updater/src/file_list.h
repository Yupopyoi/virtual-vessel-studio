#pragma once

#include <filesystem>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

namespace vv::updater
{
    /// The name of the list, in the application's folder and in the new version's.
    inline constexpr wchar_t kListName[] = L"package-files.txt";

    /// Whether `path` stays inside the folder it is relative to, and names a plain file there. Pure.
    bool IsSafeRelative(std::wstring_view path);

    /// The files of a package from its list: UTF-8, one path a line, '/' between folders. None when a line is not a
    /// safe relative path, or the list is empty: nothing is replaced by a list that cannot be trusted. Pure.
    std::optional<std::vector<std::filesystem::path>> ParseFileList(std::string_view text);

    std::optional<std::vector<std::filesystem::path>> ReadFileList(const std::filesystem::path& folder);
}
