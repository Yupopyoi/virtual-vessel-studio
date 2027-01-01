// Stands in for the application: "behavior.txt" beside it says what it does when started.
#include <Windows.h>

#include <filesystem>
#include <fstream>
#include <string>

int main()
{
    wchar_t path[MAX_PATH] = {};
    GetModuleFileNameW(nullptr, path, MAX_PATH);
    const std::filesystem::path folder = std::filesystem::path(path).parent_path();
    std::string behavior;
    std::ifstream(folder / "behavior.txt") >> behavior;
    std::ofstream(folder / "runs.log", std::ios::app | std::ios::binary) << behavior << "\n";
    if (behavior == "starts")
    {
        std::ofstream(folder / ".update" / "started.txt") << "1";
    }
    else if (behavior == "waits")
    {
        Sleep(1500);
    }

    return behavior == "crashes" ? 3 : 0;
}
