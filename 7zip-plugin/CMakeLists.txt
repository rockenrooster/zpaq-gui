cmake_minimum_required(VERSION 3.24)

project(Zpaq7ZipCodec LANGUAGES CXX)

if(NOT WIN32)
  message(FATAL_ERROR "The external 7-Zip codec DLL target is Windows-only.")
endif()
if(NOT MSVC)
  message(FATAL_ERROR "This plugin currently supports the MSVC toolchain only.")
endif()

set(SEVENZIP_SOURCE_DIR "" CACHE PATH "Root of the official ip7z/7zip source tree")

if(NOT SEVENZIP_SOURCE_DIR)
  message(FATAL_ERROR "Set -DSEVENZIP_SOURCE_DIR=C:/path/to/7zip")
endif()

set(SEVENZIP_CPP "${SEVENZIP_SOURCE_DIR}/CPP")
foreach(required_file
    "${SEVENZIP_CPP}/7zip/Compress/CodecExports.cpp"
    "${SEVENZIP_CPP}/7zip/Compress/DllExportsCompress.cpp"
    "${SEVENZIP_CPP}/7zip/Common/RegisterCodec.h")
  if(NOT EXISTS "${required_file}")
    message(FATAL_ERROR "Missing 7-Zip source file: ${required_file}")
  endif()
endforeach()

add_library(ZpaqCodec SHARED
  cpp/ZpaqCoder.cpp
  cpp/ZpaqCoder.h
  cpp/ZpaqRegister.cpp
  cpp/ZpaqCodec.def
  "${CMAKE_CURRENT_SOURCE_DIR}/../libzpaq.cpp"
  "${SEVENZIP_CPP}/7zip/Compress/CodecExports.cpp"
  "${SEVENZIP_CPP}/7zip/Compress/DllExportsCompress.cpp")

target_compile_features(ZpaqCodec PRIVATE cxx_std_17)
# WIN32_LEAN_AND_MEAN must stay off: 7-Zip's MyCom.h needs the OLE automation
# declarations (LPCOLESTR, SysFreeString, ...) that it would exclude.
target_compile_definitions(ZpaqCodec PRIVATE
  UNICODE
  _UNICODE
  NOMINMAX
  _CRT_SECURE_NO_WARNINGS)
if(CMAKE_GENERATOR_PLATFORM STREQUAL "ARM64")
  # libzpaq's JIT emits x86/x64 code only; fall back to the interpreter.
  target_compile_definitions(ZpaqCodec PRIVATE NOJIT)
endif()
target_compile_options(ZpaqCodec PRIVATE /EHsc /utf-8)
target_include_directories(ZpaqCodec PRIVATE
  "${CMAKE_CURRENT_SOURCE_DIR}/cpp"
  "${CMAKE_CURRENT_SOURCE_DIR}/.."
  "${SEVENZIP_CPP}"
  "${SEVENZIP_SOURCE_DIR}/C")
target_link_libraries(ZpaqCodec PRIVATE
  oleaut32
  ole32
  advapi32)

set_target_properties(ZpaqCodec PROPERTIES
  PREFIX ""
  OUTPUT_NAME "ZpaqCodec"
  MSVC_RUNTIME_LIBRARY "MultiThreadedDLL"
  RUNTIME_OUTPUT_DIRECTORY "${CMAKE_CURRENT_BINARY_DIR}/bin")
