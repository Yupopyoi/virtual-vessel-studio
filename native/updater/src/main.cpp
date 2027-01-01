#include "update_run.h"

#include <Windows.h>
#include <shellapi.h>

#include <cwchar>
#include <fstream>
#include <memory>

namespace
{
    std::wstring Value(int count, wchar_t** arguments, const wchar_t* name)
    {
        for (int i = 1; i + 1 < count; i++)
        {
            if (std::wcscmp(arguments[i], name) == 0)
            {
                return arguments[i + 1];
            }
        }

        return std::wstring();
    }

    // The application reads this file at its next start and puts it into its own log.
    void Write(const std::filesystem::path& file, const std::wstring& line)
    {
        SYSTEMTIME now = {};
        GetSystemTime(&now);
        wchar_t time[32] = {};
        swprintf_s(time, L"%04d-%02d-%02dT%02d:%02d:%02dZ ", now.wYear, now.wMonth, now.wDay, now.wHour, now.wMinute, now.wSecond);
        const std::wstring text = time + line + L"\n";
        const int length = WideCharToMultiByte(CP_UTF8, 0, text.data(), static_cast<int>(text.size()), nullptr, 0, nullptr, nullptr);
        std::string bytes(static_cast<std::size_t>(length), '\0');
        WideCharToMultiByte(CP_UTF8, 0, text.data(), static_cast<int>(text.size()), bytes.data(), length, nullptr, nullptr);
        std::ofstream(file, std::ios::binary | std::ios::app) << bytes;
    }
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int)
{
    int count = 0;
    const std::unique_ptr<wchar_t*, decltype(&LocalFree)> arguments(CommandLineToArgvW(GetCommandLineW(), &count), &LocalFree);
    vv::updater::RunOptions options;
    options.app = Value(count, arguments.get(), L"--app");
    options.executable = Value(count, arguments.get(), L"--exe");
    options.process_id = static_cast<std::uint32_t>(std::wcstoul(Value(count, arguments.get(), L"--pid").c_str(), nullptr, 10));

    // Started by hand, without the application's arguments, it does nothing.
    if (options.app.empty() || options.executable.empty() || options.executable.find_first_of(L"/\\:") != std::wstring::npos)
    {
        return static_cast<int>(vv::updater::Outcome::KeptOld);
    }

    const std::filesystem::path log = options.app / vv::updater::kWorkFolder / L"updater.log";
    try
    {
        return static_cast<int>(vv::updater::Run(options, [&log](const std::wstring& line) { Write(log, line); }));
    }
    catch (const std::exception&)
    {
        Write(log, L"The updater stopped on an unexpected error.");
        return static_cast<int>(vv::updater::Outcome::Broken);
    }
}
