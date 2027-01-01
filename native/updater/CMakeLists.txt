# The updater (app update detailed design 6): a small program shipped with the application that replaces the
# application's files after it has closed, starts the new version, and puts the old one back when that does not
# start. Built with tools/native/build-updater.ps1.

cmake_minimum_required(VERSION 3.21)

project(VirtualVesselUpdater LANGUAGES CXX)

if(NOT WIN32)
    message(FATAL_ERROR "The updater uses Windows processes and builds only on Windows.")
endif()

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# The C++ runtime is linked statically, so the updater needs no Visual C++ redistributable.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

add_library(vv_updater_core STATIC
    src/file_list.cpp
    src/file_swap.cpp
    src/update_run.cpp)
target_include_directories(vv_updater_core PUBLIC src)
target_compile_definitions(vv_updater_core PUBLIC UNICODE _UNICODE WIN32_LEAN_AND_MEAN NOMINMAX)
target_compile_options(vv_updater_core PUBLIC /W4 /WX /permissive- /utf-8 /external:anglebrackets /external:W0)

add_executable(VirtualVesselStudio.Updater WIN32 src/main.cpp src/updater.rc)
target_link_libraries(VirtualVesselStudio.Updater PRIVATE vv_updater_core shell32)

enable_testing()
add_executable(vv_updater_tests tests/updater_tests.cpp)
target_link_libraries(vv_updater_tests PRIVATE vv_updater_core)
# A program the tests start in place of the application.
add_executable(vv_updater_fake_app tests/fake_app.cpp)
add_dependencies(vv_updater_tests vv_updater_fake_app VirtualVesselStudio.Updater)
add_test(NAME vv_updater_tests COMMAND vv_updater_tests $<TARGET_FILE:vv_updater_fake_app> $<TARGET_FILE:VirtualVesselStudio.Updater>)

# A test that waits for a message box must not hold up the build.
set_tests_properties(vv_updater_tests PROPERTIES TIMEOUT 120)
