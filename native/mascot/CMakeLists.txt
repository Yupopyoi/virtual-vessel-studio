# The desktop mascot native plugin (desktop mascot design): a layered window that shows the avatar alone on
# the desktop, with its menu and notification-area icon. Built with tools/native/build-mascot.ps1.

cmake_minimum_required(VERSION 3.21)

project(VirtualVesselMascotNative LANGUAGES CXX)

if(NOT WIN32)
    message(FATAL_ERROR "The mascot plugin uses Windows layered windows and builds only on Windows.")
endif()

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# The C++ runtime is linked statically, so the plugin needs no Visual C++ redistributable.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

add_library(vv_mascot_core STATIC
    src/mascot_window.cpp
    src/pixels.cpp)
target_include_directories(vv_mascot_core PUBLIC include src)
target_compile_definitions(vv_mascot_core PUBLIC UNICODE _UNICODE WIN32_LEAN_AND_MEAN NOMINMAX)
target_compile_options(vv_mascot_core PUBLIC /W4 /WX /permissive- /utf-8 /external:anglebrackets /external:W0)
target_link_libraries(vv_mascot_core PUBLIC user32 gdi32 shell32)

add_library(VirtualVessel.Mascot.Native SHARED src/exports.cpp)
target_compile_definitions(VirtualVessel.Mascot.Native PRIVATE VV_MASCOT_EXPORTS)
target_link_libraries(VirtualVessel.Mascot.Native PRIVATE vv_mascot_core)

enable_testing()
add_executable(vv_mascot_tests tests/mascot_tests.cpp)
target_link_libraries(vv_mascot_tests PRIVATE vv_mascot_core VirtualVessel.Mascot.Native)
add_test(NAME vv_mascot_tests COMMAND vv_mascot_tests)
