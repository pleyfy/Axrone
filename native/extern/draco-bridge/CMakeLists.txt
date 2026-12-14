# axrone_draco: google/draco shared library for the Axrone importer.
#
# Builds a thin C ABI bridge (axrone_draco_bridge.cc) against the official
# google/draco C++ sources fetched with CMake FetchContent. The produced
# shared library (axrone_draco.dll / libaxrone_draco.so / .dylib) is staged
# into native/packages/Axrone.AssetGltf.Codecs/runtimes/<rid>/native/ by CI
# and consumed from C# through NativeDracoInterop (LibraryImport).
#
# Pinned google/draco tag: 1.5.7 (same bitstream line as the web decoders).
# Override at configure time when deliberately moving the pin (both values):
#   cmake -DAXR_DRACO_TAG=1.5.9 -DAXR_DRACO_SHA256=<archive sha256> ...

cmake_minimum_required(VERSION 3.20)

project(axrone_draco_bridge CXX)

set(AXR_DRACO_TAG "1.5.7" CACHE STRING "google/draco git tag to build against")
set(AXR_DRACO_SHA256
    "27b72ba2d5ff3d0a9814ad40d4cb88f8dc89a35491c0866d952473f8f9416b77"
    CACHE STRING "SHA-256 of the google/draco tag archive (update with AXR_DRACO_TAG)")

set(CMAKE_CXX_STANDARD 14)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)

# Keep draco's optional targets off; only the static core is needed. Draco
# 1.5.7 has no switch for its CLI tools, so build the axrone_draco target
# explicitly instead of relying on the default ALL target.
foreach(opt IN ITEMS
    DRACO_TESTS DRACO_WASM DRACO_JS_GLUE DRACO_UNITY_PLUGIN
    DRACO_MAYA_PLUGIN DRACO_INSTALL)
  set(${opt} OFF CACHE BOOL "" FORCE)
endforeach()
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)

include(FetchContent)
FetchContent_Declare(
  draco
  URL "https://github.com/google/draco/archive/refs/tags/${AXR_DRACO_TAG}.zip"
  URL_HASH "SHA256=${AXR_DRACO_SHA256}"
  DOWNLOAD_EXTRACT_TIMESTAMP TRUE
)
FetchContent_MakeAvailable(draco)

add_library(axrone_draco SHARED axrone_draco_bridge.cc)

# Draco exposes its include paths as PRIVATE on the draco target, so they do
# not propagate. The generated draco/draco_features.h lands under the
# top-level binary directory (draco_build == CMAKE_BINARY_DIR).
target_include_directories(axrone_draco PRIVATE
  "${draco_SOURCE_DIR}/src"
  "${CMAKE_BINARY_DIR}"
)

# Only axr_draco_* may leave the shared object; static draco symbols stay hidden.
set_target_properties(axrone_draco PROPERTIES
  CXX_VISIBILITY_PRESET hidden
  VISIBILITY_INLINES_HIDDEN ON
)

# The static Draco archive keeps default visibility on ELF; exclude it so the
# deployed library does not export (or interpose) draco symbols.
if(UNIX AND NOT APPLE)
  target_link_options(axrone_draco PRIVATE "-Wl,--exclude-libs,ALL")
endif()

# Mach-O has no --exclude-libs, so export only the bridge entry points.
if(APPLE)
  set(AXR_DRACO_EXPORTS "${CMAKE_CURRENT_BINARY_DIR}/axrone_draco_exports.txt")
  file(WRITE "${AXR_DRACO_EXPORTS}"
    "_axr_draco_decode\n"
    "_axr_draco_free\n"
    "_axr_draco_point_count\n"
    "_axr_draco_face_count\n"
    "_axr_draco_attribute_count\n"
    "_axr_draco_attribute_info\n"
    "_axr_draco_attribute_floats\n"
    "_axr_draco_face_indices\n")
  target_link_options(axrone_draco PRIVATE
    "-Wl,-exported_symbols_list,${AXR_DRACO_EXPORTS}")
endif()

if(TARGET draco_static)
  target_link_libraries(axrone_draco PRIVATE draco_static)
elseif(TARGET draco)
  target_link_libraries(axrone_draco PRIVATE draco)
else()
  message(FATAL_ERROR "google/draco did not provide a linkable static target")
endif()

# draco_aot: header-only C++20 bridge (draco_aot.h) exposing decoder/encoder
# contexts, a generational geometry store, single-pass direct extraction and
# a versioned vtable. Built alongside axrone_draco during migration; the C#
# side switches over once the new interop is verified.
add_library(draco_aot SHARED draco_aot_bridge.cc)
target_compile_features(draco_aot PRIVATE cxx_std_23)
target_compile_definitions(draco_aot PRIVATE DRACO_AOT_BUILD_SHARED)
target_include_directories(draco_aot PRIVATE
  "${draco_SOURCE_DIR}/src"
  "${CMAKE_BINARY_DIR}")
set_target_properties(draco_aot PROPERTIES
  CXX_VISIBILITY_PRESET hidden
  VISIBILITY_INLINES_HIDDEN ON
  OUTPUT_NAME draco_aot)

if(UNIX AND NOT APPLE)
  target_link_options(draco_aot PRIVATE "-Wl,--exclude-libs,ALL")
endif()

if(APPLE)
  set(DRACO_AOT_EXPORTS "${CMAKE_CURRENT_BINARY_DIR}/draco_aot_exports.txt")
  file(WRITE "${DRACO_AOT_EXPORTS}"
    "_draco_aot_get_abi_info\n"
    "_draco_aot_status_message\n"
    "_draco_aot_sniff\n"
    "_draco_aot_decoder_create\n"
    "_draco_aot_decoder_destroy\n"
    "_draco_aot_decoder_reset\n"
    "_draco_aot_decoder_decode\n"
    "_draco_aot_decoder_decode_direct\n"
    "_draco_aot_decoder_get_attributes\n"
    "_draco_aot_decoder_find_attribute\n"
    "_draco_aot_decoder_find_attribute_by_uid\n"
    "_draco_aot_decoder_get_transform\n"
    "_draco_aot_decoder_extract_plan\n"
    "_draco_aot_decoder_metadata_i32\n"
    "_draco_aot_decoder_metadata_f64\n"
    "_draco_aot_decoder_metadata_str\n"
    "_draco_aot_decoder_metadata_i32_arr\n"
    "_draco_aot_decoder_metadata_f64_arr\n"
    "_draco_aot_encoder_create\n"
    "_draco_aot_encoder_destroy\n"
    "_draco_aot_encoder_encode\n"
    "_draco_aot_encoder_encode_into\n"
    "_draco_aot_store_create\n"
    "_draco_aot_store_destroy\n"
    "_draco_aot_store_decode\n"
    "_draco_aot_store_decode\n"
    "_draco_aot_store_get_attributes\n"
    "_draco_aot_store_get_transform\n"
    "_draco_aot_store_extract_plan\n"
    "_draco_aot_store_release_geometry\n"
    "_draco_aot_get_vtable\n")
  target_link_options(draco_aot PRIVATE
    "-Wl,-exported_symbols_list,${DRACO_AOT_EXPORTS}")
endif()

if(TARGET draco_static)
  target_link_libraries(draco_aot PRIVATE draco_static)
elseif(TARGET draco)
  target_link_libraries(draco_aot PRIVATE draco)
endif()
