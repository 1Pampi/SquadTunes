# The microphone component: squadtunes_mic.dll (runs inside the Windows audio engine) and
# squadtunes-mic.exe (installs, removes and checks it). Based on Somike 1.0.0, see README.md.
cmake_minimum_required(VERSION 3.25)
project(SquadTunesMic VERSION 0.1.0 LANGUAGES CXX RC)
if(NOT MSVC OR NOT CMAKE_SIZEOF_VOID_P EQUAL 8)
    message(FATAL_ERROR "Needs 64-bit MSVC: the DLL is loaded by the 64-bit audiodg.exe.")
endif()
set(SOMIKE_VERSION_FULL "${PROJECT_VERSION}")
set(SOMIKE_WARNINGS_AS_ERRORS ON)
set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>") # no extra runtime to install
set(CMAKE_RUNTIME_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/bin$<0:>)
set(CMAKE_LIBRARY_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/bin$<0:>)
include(cmake/SomikeTargetOptions.cmake)
configure_file(cmake/version.h.in ${CMAKE_BINARY_DIR}/generated/somike/version.h @ONLY)

file(GLOB CORE CONFIGURE_DEPENDS src/dsp/src/*.cpp src/common/src/*.cpp)
add_library(mic_core STATIC ${CORE})
target_include_directories(mic_core PUBLIC src/protocol/include src/dsp/include src/common/include ${CMAKE_BINARY_DIR}/generated)
target_link_libraries(mic_core PUBLIC advapi32 ole32)
somike_configure_target(mic_core)

file(GLOB SETUP CONFIGURE_DEPENDS src/installer/src/*.cpp src/devices/src/*.cpp)
add_library(mic_setup STATIC ${SETUP})
target_include_directories(mic_setup PUBLIC src/installer/include src/devices/include)
target_link_libraries(mic_setup PUBLIC mic_core shell32 propsys)
somike_configure_target(mic_setup)

file(GLOB APO CONFIGURE_DEPENDS src/apo/*.cpp)
add_library(squadtunes_mic MODULE ${APO} src/apo/mic.def src/apo/mic.rc)
target_link_libraries(squadtunes_mic PRIVATE mic_core)
somike_configure_target(squadtunes_mic)

add_executable(ctl src/ctl/main.cpp src/ctl/ctl.manifest src/ctl/ctl.rc)
set_target_properties(ctl PROPERTIES OUTPUT_NAME squadtunes-mic)
target_link_libraries(ctl PRIVATE mic_setup)
target_link_options(ctl PRIVATE /MANIFESTUAC:NO)
somike_configure_target(ctl)

include(FetchContent)
FetchContent_Declare(googletest
    URL https://github.com/google/googletest/releases/download/v1.18.0/googletest-1.18.0.tar.gz
    URL_HASH SHA256=6E3191C1455468B3FC35A417FB565C1C5071AEE1B7E7F85E30CF48A98D37D8B5
    DOWNLOAD_EXTRACT_TIMESTAMP TRUE)
set(BUILD_GMOCK OFF CACHE BOOL "" FORCE)
set(INSTALL_GTEST OFF CACHE BOOL "" FORCE)
FetchContent_MakeAvailable(googletest)
file(GLOB_RECURSE TESTS CONFIGURE_DEPENDS tests/*.cpp)
add_executable(mic-tests ${TESTS})
target_include_directories(mic-tests PRIVATE tests)
target_link_libraries(mic-tests PRIVATE mic_setup GTest::gtest_main)
add_dependencies(mic-tests squadtunes_mic)
somike_configure_target(mic-tests)
