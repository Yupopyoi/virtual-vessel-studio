#include "file_list.h"
#include "file_swap.h"
#include "update_run.h"

#include <Windows.h>

#include <cstdio>
#include <fstream>
#include <iterator>
#include <string>

namespace fs = std::filesystem;
using namespace vv::updater;

namespace
{
    int g_failures = 0;
    fs::path g_fake_app;
    fs::path g_updater;

#define CHECK(condition) \
    do \
    { \
        if (!(condition)) \
        { \
            std::printf("FAILED %s:%d: %s\n", __FUNCTION__, __LINE__, #condition); \
            g_failures++; \
        } \
    } while (false)

    void WriteFile(const fs::path& path, const std::string& text)
    {
        fs::create_directories(path.parent_path());
        std::ofstream(path, std::ios::binary) << text;
    }

    std::string ReadFile(const fs::path& path)
    {
        std::ifstream file(path, std::ios::binary);
        return std::string((std::istreambuf_iterator<char>(file)), std::istreambuf_iterator<char>());
    }

    // Beside the built tests and not in the shared temporary folder, as programs are run from it. Japanese and a space
    // in the path, as users have them.
    fs::path WorkFolder()
    {
        return fs::path(g_fake_app).parent_path() / (L"vv updater テスト " + std::to_wstring(GetCurrentProcessId()));
    }

    // An application folder with version 1 installed and version 2 in .update/next. Version 2 drops old.txt and adds new.txt.
    struct Folder
    {
        explicit Folder(const char* name, const char* new_behavior = "starts")
            : app(WorkFolder() / name), work(app / kWorkFolder), next(work / kNextFolder)
        {
            fs::remove_all(app);
            fs::create_directories(app);
            fs::copy_file(g_fake_app, app / "App.exe");
            WriteFile(app / "behavior.txt", "old");
            WriteFile(app / "data/shared.txt", "shared 1");
            WriteFile(app / "data/old.txt", "old 1");
            WriteFile(app / "user.txt", "the user's");
            WriteFile(app / "package-files.txt", "App.exe\nbehavior.txt\ndata/shared.txt\ndata/old.txt\npackage-files.txt\n");
            fs::create_directories(next);
            fs::copy_file(g_fake_app, next / "App.exe");
            WriteFile(next / "behavior.txt", new_behavior);
            WriteFile(next / "data/shared.txt", "shared 2");
            WriteFile(next / "more/new.txt", "new 2");
            WriteFile(next / "package-files.txt", "App.exe\r\nbehavior.txt\r\ndata/shared.txt\r\nmore/new.txt\r\npackage-files.txt\r\n");
        }

        ~Folder()
        {
            std::error_code error;
            fs::remove_all(app, error);
        }

        bool IsOld() const
        {
            return ReadFile(app / "behavior.txt") == "old" && ReadFile(app / "data/shared.txt") == "shared 1" && ReadFile(app / "data/old.txt") == "old 1"
                && !fs::exists(app / "more/new.txt") && fs::exists(app / "App.exe") && ReadFile(app / "user.txt") == "the user's";
        }

        bool IsNew() const
        {
            return ReadFile(app / "data/shared.txt") == "shared 2" && !fs::exists(app / "data/old.txt") && ReadFile(app / "more/new.txt") == "new 2"
                && fs::exists(app / "App.exe") && ReadFile(app / "user.txt") == "the user's";
        }

        RunOptions Options() const
        {
            RunOptions options;
            options.app = app;
            options.executable = L"App.exe";
            options.exit_wait = std::chrono::milliseconds(500);
            options.start_wait = std::chrono::seconds(10);
            options.patience = std::chrono::milliseconds(300);
            return options;
        }

        // What the started programs were, oldest first. The old one is not waited for by the updater, so it gets a moment.
        std::string Runs(std::size_t lines) const
        {
            for (int i = 0; i < 100; i++)
            {
                const std::string text = ReadFile(app / "runs.log");
                if (static_cast<std::size_t>(std::count(text.begin(), text.end(), '\n')) >= lines)
                {
                    Sleep(100);
                    return text;
                }

                Sleep(50);
            }

            return ReadFile(app / "runs.log");
        }

        fs::path app;
        fs::path work;
        fs::path next;
    };

    Outcome RunQuietly(const RunOptions& options)
    {
        return Run(options, [](const std::wstring&) {});
    }

    void AListKeepsInsideItsFolder()
    {
        CHECK(IsSafeRelative(L"a.txt"));
        CHECK(IsSafeRelative(L"data/声/a b.txt"));
        for (const wchar_t* bad : { L"", L"../a", L"a/../b", L"/a", L"a//b", L"a/", L"C:/a", L"a\\b", L"a:b", L".", L"a./b", L"a ", L"a*" })
        {
            CHECK(!IsSafeRelative(bad));
        }

        CHECK(!ParseFileList(""));
        CHECK(!ParseFileList("a.txt\n../b.txt\n"));
        CHECK(!ParseFileList("\xff\xfe"));
        CHECK(ParseFileList("a.txt\r\nb/c.txt")->size() == 2);
    }

    void ASwapReplacesTheListedFilesOnly_AndCanBeUndone()
    {
        const Folder folder("swap");
        FileSwap swap(folder.app, folder.next, folder.work / kPreviousFolder);
        CHECK(swap.Apply());
        CHECK(folder.IsNew());
        CHECK(ReadFile(folder.work / kPreviousFolder / "data/old.txt") == "old 1");
        CHECK(swap.Undo());
        CHECK(folder.IsOld());
    }

    void AFileInUsePutsEverythingBack()
    {
        const Folder folder("in-use");
        const HANDLE open = CreateFileW((folder.app / "data/old.txt").c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
        FileSwap swap(folder.app, folder.next, folder.work / kPreviousFolder, std::chrono::milliseconds(200));
        CHECK(!swap.Apply());
        CHECK(swap.Problem().find(L"old.txt") != std::wstring::npos);
        CloseHandle(open);
        CHECK(folder.IsOld());
    }

    void ANewFileThatCannotBeMovedPutsEverythingBack()
    {
        const Folder folder("new-in-use");
        const HANDLE open = CreateFileW((folder.next / "more/new.txt").c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
        FileSwap swap(folder.app, folder.next, folder.work / kPreviousFolder, std::chrono::milliseconds(200));
        CHECK(!swap.Apply());
        CloseHandle(open);
        CHECK(folder.IsOld());
    }

    void TheUsersFileInTheWayStopsBeforeAnythingMoves()
    {
        const Folder folder("conflict");
        WriteFile(folder.app / "more/new.txt", "the user's too");
        FileSwap swap(folder.app, folder.next, folder.work / kPreviousFolder);
        CHECK(!swap.Apply());
        CHECK(ReadFile(folder.app / "more/new.txt") == "the user's too");
        CHECK(ReadFile(folder.app / "data/shared.txt") == "shared 1");
        CHECK(!fs::exists(folder.work / kPreviousFolder));
    }

    void AnIncompleteNewVersionIsNotUsed()
    {
        const Folder missing("missing");
        fs::remove(missing.next / "more/new.txt");
        CHECK(!FileSwap(missing.app, missing.next, missing.work / kPreviousFolder).Apply());
        CHECK(missing.IsOld());

        const Folder listless("listless");
        fs::remove(listless.app / "package-files.txt");
        CHECK(!FileSwap(listless.app, listless.next, listless.work / kPreviousFolder).Apply());
        CHECK(listless.IsOld());
    }

    void AVersionThatStartsStays()
    {
        const Folder folder("starts");
        WriteFile(folder.work / kStartedFile, "left from an earlier update");
        CHECK(RunQuietly(folder.Options()) == Outcome::Updated);
        CHECK(folder.IsNew());
        CHECK(folder.Runs(1) == "starts\n");
    }

    void AVersionThatCrashesIsPutBack_AndTheOldOneStarted()
    {
        const Folder folder("crashes", "crashes");
        CHECK(RunQuietly(folder.Options()) == Outcome::KeptOld);
        CHECK(folder.Runs(2) == "crashes\nold\n");
        CHECK(folder.IsOld());
    }

    void AProgramThatCannotRunIsPutBack()
    {
        const Folder folder("not-a-program");
        WriteFile(folder.next / "App.exe", "not a program");
        CHECK(RunQuietly(folder.Options()) == Outcome::KeptOld);
        CHECK(folder.Runs(1) == "old\n");
        CHECK(folder.IsOld());
    }

    void ASlowStartIsLeftAlone()
    {
        const Folder folder("slow", "waits");
        RunOptions options = folder.Options();
        options.start_wait = std::chrono::milliseconds(400);
        CHECK(RunQuietly(options) == Outcome::Unconfirmed);
        CHECK(folder.IsNew());
        CHECK(fs::exists(folder.work / kPreviousFolder / "App.exe"));
        Sleep(1600);
    }

    void AnApplicationThatDoesNotCloseIsNotTouched()
    {
        const Folder folder("open");
        RunOptions options = folder.Options();
        options.process_id = GetCurrentProcessId();
        CHECK(RunQuietly(options) == Outcome::KeptOld);
        CHECK(folder.IsOld());
        CHECK(!fs::exists(folder.app / "runs.log"));
    }

    // The program itself, from the work folder as the application starts it, on a path with spaces and Japanese.
    void TheProgramUpdatesAndWritesItsLog()
    {
        const Folder folder("the program");
        const fs::path program = folder.work / "updater.exe";
        fs::copy_file(g_updater, program);
        std::wstring command = L"\"" + program.native() + L"\" --app \"" + folder.app.native() + L"\" --exe App.exe --pid 0";
        STARTUPINFOW startup = {};
        startup.cb = sizeof(startup);
        PROCESS_INFORMATION information = {};
        CHECK(CreateProcessW(program.c_str(), command.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &startup, &information));
        CHECK(WaitForSingleObject(information.hProcess, 20000) == WAIT_OBJECT_0);
        DWORD code = 99;
        GetExitCodeProcess(information.hProcess, &code);
        CloseHandle(information.hProcess);
        CloseHandle(information.hThread);
        CHECK(code == 0);
        CHECK(folder.IsNew());
        CHECK(ReadFile(folder.work / "updater.log").find("The new version started.") != std::string::npos);
    }
}

int wmain(int count, wchar_t** arguments)
{
    if (count < 3)
    {
        std::printf("Usage: vv_updater_tests <fake app> <updater>\n");
        return 2;
    }

    g_fake_app = arguments[1];
    g_updater = arguments[2];
    AListKeepsInsideItsFolder();
    ASwapReplacesTheListedFilesOnly_AndCanBeUndone();
    AFileInUsePutsEverythingBack();
    ANewFileThatCannotBeMovedPutsEverythingBack();
    TheUsersFileInTheWayStopsBeforeAnythingMoves();
    AnIncompleteNewVersionIsNotUsed();
    AVersionThatStartsStays();
    AVersionThatCrashesIsPutBack_AndTheOldOneStarted();
    AProgramThatCannotRunIsPutBack();
    ASlowStartIsLeftAlone();
    AnApplicationThatDoesNotCloseIsNotTouched();
    TheProgramUpdatesAndWritesItsLog();
    std::error_code error;
    fs::remove_all(WorkFolder(), error);
    std::printf(g_failures == 0 ? "All updater tests passed.\n" : "%d checks failed.\n", g_failures);
    return g_failures == 0 ? 0 : 1;
}
