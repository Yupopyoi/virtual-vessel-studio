# The model native plugin (VRChat avatar import detailed design 6.5): reads FBX files with ufbx.
# Built with tools/native/build-model.ps1.

cmake_minimum_required(VERSION 3.21)

project(VirtualVesselModelNative LANGUAGES C CXX)

if(NOT WIN32)
    message(FATAL_ERROR "The model plugin is built for Windows only.")
endif()

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

# The C++ runtime is linked statically, so the plugin needs no Visual C++ redistributable.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

# ufbx, fetched by tools/deps/fetch-ufbx.ps1 at a fixed commit. Its warnings are not ours to fix.
set(UFBX_DIR ${CMAKE_CURRENT_SOURCE_DIR}/third_party/ufbx)
add_library(ufbx STATIC ${UFBX_DIR}/ufbx.c)
target_include_directories(ufbx PUBLIC ${UFBX_DIR})
target_compile_definitions(ufbx PRIVATE _CRT_SECURE_NO_WARNINGS)
target_compile_options(ufbx PRIVATE /W0)

add_library(vv_model_core STATIC src/model_builder.cpp)
target_include_directories(vv_model_core PUBLIC include src)
target_compile_definitions(vv_model_core PUBLIC UNICODE _UNICODE WIN32_LEAN_AND_MEAN NOMINMAX)
target_compile_options(vv_model_core PUBLIC /W4 /WX /permissive- /utf-8 /external:anglebrackets /external:W0)
target_link_libraries(vv_model_core PUBLIC ufbx)

add_library(VirtualVessel.Model.Native SHARED src/exports.cpp)
target_compile_definitions(VirtualVessel.Model.Native PRIVATE VV_MODEL_EXPORTS)
target_link_libraries(VirtualVessel.Model.Native PRIVATE vv_model_core)

enable_testing()
add_executable(vv_model_tests tests/model_tests.cpp)
target_link_libraries(vv_model_tests PRIVATE vv_model_core VirtualVessel.Model.Native)
add_test(NAME vv_model_tests COMMAND vv_model_tests ${CMAKE_CURRENT_SOURCE_DIR}/../../tests/samples/fbx)
