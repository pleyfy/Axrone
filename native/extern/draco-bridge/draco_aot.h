// Copyright 2026 Axrone contributors. SPDX-License-Identifier: Apache-2.0.
//
// draco_aot: production C ABI bridge over the official google/draco C++
// sources (Apache-2.0). Header-only implementation; define
// DRACO_AOT_DEFINE_C_API and include this header in exactly one translation
// unit to emit the exported C functions. Built per RID from
// native/extern/draco-bridge; consumed from C# through DracoAotInterop
// (LibraryImport, NativeAOT-safe, no string marshaling across the boundary
// except borrowed status text).

#pragma once

#include <array>
#include <atomic>
#include <bit>
#include <cassert>
#include <cmath>
#include <concepts>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <expected>
#include <limits>
#include <memory>
#include <new>
#include <span>
#include <string>
#include <string_view>
#include <type_traits>
#include <utility>
#include <vector>

#if defined(_MSC_VER)
#  define DRACO_AOT_ALWAYS_INLINE __forceinline
#  define DRACO_AOT_NOINLINE __declspec(noinline)
#  define DRACO_AOT_NO_UNIQUE_ADDRESS [[msvc::no_unique_address]]
#  define DRACO_AOT_MSVC_ALIGN_PUSH __pragma(warning(push)) __pragma(warning(disable : 4324))
#  define DRACO_AOT_MSVC_ALIGN_POP __pragma(warning(pop))
#else
#  if defined(__GNUC__) || defined(__clang__)
#    define DRACO_AOT_ALWAYS_INLINE [[gnu::always_inline]] inline
#    define DRACO_AOT_NOINLINE [[gnu::noinline]]
#  else
#    define DRACO_AOT_ALWAYS_INLINE inline
#    define DRACO_AOT_NOINLINE
#  endif
#  define DRACO_AOT_NO_UNIQUE_ADDRESS [[no_unique_address]]
#  define DRACO_AOT_MSVC_ALIGN_PUSH
#  define DRACO_AOT_MSVC_ALIGN_POP
#endif

#if defined(DRACO_AOT_DEFINE_C_API)
#  define DRACO_AOT_C_API_LINKAGE
#  if defined(_WIN32)
#    if defined(DRACO_AOT_BUILD_SHARED)
#      define DRACO_AOT_C_API_EXPORT __declspec(dllexport)
#    else
#      define DRACO_AOT_C_API_EXPORT
#    endif
#  elif defined(__GNUC__) || defined(__clang__)
#    define DRACO_AOT_C_API_EXPORT [[gnu::visibility("default")]]
#  else
#    define DRACO_AOT_C_API_EXPORT
#  endif
#else
#  define DRACO_AOT_C_API_LINKAGE inline
#  define DRACO_AOT_C_API_EXPORT
#endif

#if defined(__AVX2__)
#  define DRACO_AOT_HAS_AVX2 1
#else
#  define DRACO_AOT_HAS_AVX2 0
#endif

#if defined(__F16C__) || (defined(_MSC_VER) && defined(__AVX2__))
#  define DRACO_AOT_HAS_F16C 1
#else
#  define DRACO_AOT_HAS_F16C 0
#endif

#if defined(__SSE4_1__) || DRACO_AOT_HAS_AVX2
#  define DRACO_AOT_HAS_SSE41 1
#else
#  define DRACO_AOT_HAS_SSE41 0
#endif

#if defined(__ARM_NEON) || defined(__ARM_NEON__) || defined(_M_ARM64)
#  define DRACO_AOT_HAS_NEON 1
#else
#  define DRACO_AOT_HAS_NEON 0
#endif

#if DRACO_AOT_HAS_NEON && defined(__ARM_FEATURE_FP16_VECTOR_ARITHMETIC)
#  define DRACO_AOT_HAS_NEON_FP16 1
#else
#  define DRACO_AOT_HAS_NEON_FP16 0
#endif

#if DRACO_AOT_HAS_SSE41 || DRACO_AOT_HAS_AVX2 || defined(_M_X64) || defined(__x86_64__)
#  include <immintrin.h>
#  define DRACO_AOT_PREFETCH_R(p) _mm_prefetch(reinterpret_cast<const char*>(p), _MM_HINT_T0)
#elif DRACO_AOT_HAS_NEON
#  include <arm_neon.h>
#  if defined(__GNUC__) || defined(__clang__)
#    define DRACO_AOT_PREFETCH_R(p) __builtin_prefetch((p), 0, 1)
#  else
#    define DRACO_AOT_PREFETCH_R(p) ((void)0)
#  endif
#else
#  if defined(__GNUC__) || defined(__clang__)
#    define DRACO_AOT_PREFETCH_R(p) __builtin_prefetch((p), 0, 1)
#  else
#    define DRACO_AOT_PREFETCH_R(p) ((void)0)
#  endif
#endif

#if defined(_MSC_VER)
#  pragma warning(push, 0)
#elif defined(__clang__)
#  pragma clang diagnostic push
#  pragma clang diagnostic ignored "-Wall"
#  pragma clang diagnostic ignored "-Wextra"
#  pragma clang diagnostic ignored "-Wpedantic"
#  pragma clang diagnostic ignored "-Wconversion"
#  pragma clang diagnostic ignored "-Wshadow"
#elif defined(__GNUC__)
#  pragma GCC diagnostic push
#  pragma GCC diagnostic ignored "-Wall"
#  pragma GCC diagnostic ignored "-Wextra"
#  pragma GCC diagnostic ignored "-Wpedantic"
#  pragma GCC diagnostic ignored "-Wconversion"
#  pragma GCC diagnostic ignored "-Wshadow"
#endif

#include <draco/attributes/attribute_octahedron_transform.h>
#include <draco/attributes/attribute_quantization_transform.h>
#include <draco/attributes/attribute_transform_type.h>
#include <draco/attributes/geometry_attribute.h>
#include <draco/attributes/point_attribute.h>
#include <draco/compression/config/compression_shared.h>
#include <draco/compression/decode.h>
#include <draco/compression/encode.h>
#include <draco/compression/expert_encode.h>
#include <draco/core/decoder_buffer.h>
#include <draco/core/encoder_buffer.h>
#include <draco/mesh/mesh.h>
#include <draco/metadata/geometry_metadata.h>
#include <draco/metadata/metadata.h>
#include <draco/point_cloud/point_cloud.h>

#if defined(_MSC_VER)
#  pragma warning(pop)
#elif defined(__clang__)
#  pragma clang diagnostic pop
#elif defined(__GNUC__)
#  pragma GCC diagnostic pop
#endif

namespace draco_aot {

static_assert(sizeof(std::uintptr_t) <= sizeof(std::uint64_t));

#if defined(__aarch64__) && defined(__APPLE__)
inline constexpr std::size_t kCacheLineSize = 128u;
#else
inline constexpr std::size_t kCacheLineSize = 64u;
#endif

inline constexpr std::uint32_t kAbiVersion = 0x0002'0000u;
inline constexpr std::uint32_t kAutoUniqueId = 0xFFFF'FFFFu;
inline constexpr std::uint32_t kMaxAttributes = 64u;
inline constexpr std::uint32_t kMaxQuantizationDims = 8u;

inline constexpr std::uint32_t kSimdFlagSse41 = 1u << 0u;
inline constexpr std::uint32_t kSimdFlagAvx2 = 1u << 1u;
inline constexpr std::uint32_t kSimdFlagF16c = 1u << 2u;
inline constexpr std::uint32_t kSimdFlagNeon = 1u << 3u;
inline constexpr std::uint32_t kSimdFlagNeonFp16 = 1u << 4u;

inline constexpr std::uint32_t kFeatureOneShotDecode = 1u << 0u;
inline constexpr std::uint32_t kFeatureSinglePassInterleave = 1u << 1u;
inline constexpr std::uint32_t kFeatureGpuPackedFormats = 1u << 2u;
inline constexpr std::uint32_t kFeatureQuantizationTransforms = 1u << 3u;
inline constexpr std::uint32_t kFeatureMetadata = 1u << 4u;
inline constexpr std::uint32_t kFeatureExpertEncoder = 1u << 5u;
inline constexpr std::uint32_t kFeatureGenerationalStore = 1u << 6u;

inline constexpr std::uint32_t kGeomFlagFitsU16Indices = 1u << 0u;
inline constexpr std::uint32_t kGeomFlagHasPosition = 1u << 1u;
inline constexpr std::uint32_t kGeomFlagHasNormal = 1u << 2u;
inline constexpr std::uint32_t kGeomFlagHasTexCoord = 1u << 3u;
inline constexpr std::uint32_t kGeomFlagHasColor = 1u << 4u;
inline constexpr std::uint32_t kGeomFlagHasMetadata = 1u << 5u;

inline constexpr std::uint32_t kDecodeFlagPointCloudOnly = 1u << 0u;
inline constexpr std::uint32_t kDecodeFlagSkipAllTransforms = 1u << 1u;

inline constexpr std::uint32_t kEncodeFlagValidateIndices = 1u << 0u;
inline constexpr std::uint32_t kEncodeFlagDeduplicateAttributes = 1u << 1u;
inline constexpr std::uint32_t kEncodeFlagDeduplicatePointIds = 1u << 2u;
inline constexpr std::uint32_t kEncodeFlagTrackProperties = 1u << 3u;
inline constexpr std::uint32_t kEncodeFlagForcePointCloud = 1u << 4u;

inline constexpr std::uint32_t kAttrEncodeFlagExplicitQuantization = 1u << 0u;

enum class StatusCode : std::int32_t {
    Ok = 0,
    InvalidArgument = -1,
    NullPointer = -2,
    InvalidHandle = -3,
    HandleBusy = -4,
    HandleTableFull = -5,
    NoDecodedGeometry = -6,
    BufferTooSmall = -7,
    OutOfMemory = -8,
    CorruptBitstream = -9,
    UnsupportedGeometryType = -10,
    UnsupportedDataType = -11,
    UnsupportedOutputFormat = -12,
    AttributeNotFound = -13,
    MetadataNotFound = -14,
    TransformNotFound = -15,
    IndexOverflow16 = -16,
    StrideMisaligned = -17,
    SizeOverflow = -18,
    EncodeFailed = -19,
    DecodeFailed = -20,
    FaceIndexOutOfBounds = -21,
    OverlappingLayout = -22,
};

enum class GeometryType : std::uint32_t {
    Invalid = 0u,
    PointCloud = 1u,
    TriangularMesh = 2u,
};

enum class AttributeType : std::uint32_t {
    Invalid = 0u,
    Position = 1u,
    Normal = 2u,
    Color = 3u,
    TexCoord = 4u,
    Generic = 5u,
};

enum class DataType : std::uint32_t {
    Invalid = 0u,
    Int8 = 1u,
    UInt8 = 2u,
    Int16 = 3u,
    UInt16 = 4u,
    Int32 = 5u,
    UInt32 = 6u,
    Int64 = 7u,
    UInt64 = 8u,
    Float32 = 9u,
    Float64 = 10u,
    Bool = 11u,
};

enum class OutputFormat : std::uint32_t {
    Native = 0u,
    Int8 = 1u,
    UInt8 = 2u,
    Int16 = 3u,
    UInt16 = 4u,
    Int32 = 5u,
    UInt32 = 6u,
    Int64 = 7u,
    UInt64 = 8u,
    Float32 = 9u,
    Float64 = 10u,
    Bool = 11u,
    Float16 = 12u,
    UNorm8 = 13u,
    SNorm8 = 14u,
    UNorm16 = 15u,
    SNorm16 = 16u,
    SNorm10_10_10_2 = 17u,
};

enum class EncodingMethod : std::uint32_t {
    Auto = 0u,
    MeshSequential = 1u,
    MeshEdgebreaker = 2u,
    PointCloudSequential = 3u,
    PointCloudKdTree = 4u,
};

enum class PredictionScheme : std::int32_t {
    Default = -1,
    None = -2,
    Difference = 0,
    MeshParallelogram = 1,
    MeshMultiParallelogram = 2,
    MeshConstrainedMultiParallelogram = 4,
    MeshTexCoordsPortable = 5,
    MeshGeometricNormal = 6,
};

enum class TransformType : std::uint32_t {
    None = 0u,
    Quantization = 1u,
    Octahedron = 2u,
};

enum class MetadataValueKind : std::uint32_t {
    Int32 = 1u,
    Float64 = 2u,
    Utf8String = 3u,
    Int32Array = 4u,
    Float64Array = 5u,
};

[[nodiscard]] constexpr std::uint32_t skip_transform_bit(AttributeType type) noexcept {
    const auto shift = static_cast<std::uint32_t>(type);
    return (shift > 0u && shift < 31u) ? (std::uint32_t{1u} << shift) : 0u;
}

struct GeometryHandle final {
    std::uint64_t bits{0u};

    [[nodiscard]] constexpr bool is_valid() const noexcept { return bits != 0u; }
    [[nodiscard]] constexpr explicit operator bool() const noexcept { return bits != 0u; }
    [[nodiscard]] constexpr bool operator==(const GeometryHandle&) const noexcept = default;
};

struct ByteSpanView final {
    const std::uint8_t* data{nullptr};
    std::size_t size{0u};
};

struct AbiInfo final {
    std::uint32_t abi_version{kAbiVersion};
    std::uint32_t struct_size{static_cast<std::uint32_t>(sizeof(AbiInfo))};
    std::uint32_t simd_flags{0u};
    std::uint32_t feature_flags{0u};
    std::uint64_t cacheline_bytes{kCacheLineSize};
    std::uint64_t max_store_handles{0u};
};

struct GeometryHeader final {
    GeometryType geometry_type{GeometryType::Invalid};
    std::uint32_t num_points{0u};
    std::uint32_t num_faces{0u};
    std::uint32_t num_attributes{0u};
    std::uint32_t flags{0u};
    std::uint32_t metadata_entry_count{0u};
    std::uint64_t encoded_byte_size{0u};
};

struct AttributeDesc final {
    std::int32_t attribute_index{-1};
    std::uint32_t unique_id{0u};
    AttributeType attribute_type{AttributeType::Invalid};
    DataType data_type{DataType::Invalid};
    std::uint32_t num_components{0u};
    std::uint32_t num_unique_values{0u};
    std::uint32_t element_byte_size{0u};
    std::uint32_t source_byte_stride{0u};
    TransformType transform_type{TransformType::None};
    std::uint8_t normalized{0u};
    std::uint8_t is_mapping_identity{0u};
    std::uint8_t has_metadata{0u};
    std::uint8_t reserved{0u};
};

struct AttributeTransformInfo final {
    TransformType transform_type{TransformType::None};
    std::int32_t quantization_bits{0};
    std::uint32_t num_dimensions{0u};
    float range{0.0f};
    std::array<float, kMaxQuantizationDims> min_values{};
};

struct DecodeOptions final {
    std::uint32_t struct_size{static_cast<std::uint32_t>(sizeof(DecodeOptions))};
    std::uint32_t skip_transform_mask{0u};
    std::uint32_t flags{0u};
    std::uint32_t reserved{0u};
};

struct AttributeExtractChannel final {
    std::int32_t attribute_index{-1};
    OutputFormat output_format{OutputFormat::Native};
    std::uint32_t dst_byte_offset{0u};
    std::uint32_t flags{0u};
};

struct DirectExtractPlan final {
    std::uint32_t struct_size{static_cast<std::uint32_t>(sizeof(DirectExtractPlan))};
    std::uint32_t channel_count{0u};
    const AttributeExtractChannel* channels{nullptr};
    std::uint8_t* vertex_dst{nullptr};
    std::size_t vertex_dst_capacity{0u};
    std::uint32_t vertex_byte_stride{0u};
    std::uint32_t index_element_size{0u};
    std::uint8_t* index_dst{nullptr};
    std::size_t index_dst_capacity{0u};
};

struct AttributeEncodeConfig final {
    std::int32_t quantization_bits{-1};
    PredictionScheme prediction_scheme{PredictionScheme::Default};
    std::uint32_t flags{0u};
    float range{0.0f};
    std::array<float, kMaxQuantizationDims> origin{};
};

struct AttributeInput final {
    const std::uint8_t* data{nullptr};
    std::size_t byte_length{0u};
    std::uint32_t byte_stride{0u};
    std::uint32_t num_components{0u};
    AttributeType attribute_type{AttributeType::Invalid};
    DataType data_type{DataType::Invalid};
    std::uint32_t unique_id{kAutoUniqueId};
    std::uint8_t normalized{0u};
    std::uint8_t reserved0{0u};
    std::uint16_t reserved1{0u};
    const AttributeEncodeConfig* config_opt{nullptr};
};

struct IndexBufferInput final {
    const std::uint8_t* data{nullptr};
    std::size_t byte_length{0u};
    std::uint32_t index_count{0u};
    std::uint32_t index_stride{0u};
};

struct MetadataEntryInput final {
    const char* key_utf8{nullptr};
    std::uint32_t key_length{0u};
    MetadataValueKind kind{MetadataValueKind::Utf8String};
    const void* value_ptr{nullptr};
    std::uint32_t value_count{0u};
    std::int32_t target_attribute_index{-1};
};

struct EncodeOptions final {
    std::uint32_t struct_size{static_cast<std::uint32_t>(sizeof(EncodeOptions))};
    EncodingMethod encoding_method{EncodingMethod::Auto};
    std::int32_t encode_speed{5};
    std::int32_t decode_speed{5};
    std::int32_t position_quantization_bits{14};
    std::int32_t normal_quantization_bits{10};
    std::int32_t tex_coord_quantization_bits{12};
    std::int32_t color_quantization_bits{8};
    std::int32_t generic_quantization_bits{12};
    std::uint32_t flags{kEncodeFlagValidateIndices | kEncodeFlagTrackProperties};
    const MetadataEntryInput* metadata_entries{nullptr};
    std::uint32_t metadata_entry_count{0u};
    std::uint32_t reserved{0u};
};

struct EncodeStats final {
    std::size_t encoded_byte_size{0u};
    std::uint64_t num_encoded_points{0u};
    std::uint64_t num_encoded_faces{0u};
};

extern "C" {
using HostAllocFn = void* (*)(std::size_t bytes, std::size_t align, void* user_ctx) noexcept;
using HostFreeFn = void (*)(void* ptr, std::size_t bytes, std::size_t align, void* user_ctx) noexcept;
}

struct HostAllocatorCallbacks final {
    HostAllocFn alloc_fn{nullptr};
    HostFreeFn free_fn{nullptr};
    void* user_ctx{nullptr};
};

static_assert(std::is_standard_layout_v<GeometryHandle> && std::is_trivially_copyable_v<GeometryHandle>);
static_assert(sizeof(GeometryHandle) == 8u);
static_assert(std::is_standard_layout_v<ByteSpanView> && std::is_trivially_copyable_v<ByteSpanView>);
static_assert(sizeof(ByteSpanView) == 2u * sizeof(std::size_t));
static_assert(std::is_standard_layout_v<AbiInfo> && std::is_trivially_copyable_v<AbiInfo>);
static_assert(sizeof(AbiInfo) == 32u && offsetof(AbiInfo, cacheline_bytes) == 16u);
static_assert(std::is_standard_layout_v<GeometryHeader> && std::is_trivially_copyable_v<GeometryHeader>);
static_assert(sizeof(GeometryHeader) == 32u && offsetof(GeometryHeader, encoded_byte_size) == 24u);
static_assert(std::is_standard_layout_v<AttributeDesc> && std::is_trivially_copyable_v<AttributeDesc>);
static_assert(sizeof(AttributeDesc) == 40u && offsetof(AttributeDesc, normalized) == 36u);
static_assert(std::is_standard_layout_v<AttributeTransformInfo> && std::is_trivially_copyable_v<AttributeTransformInfo>);
static_assert(sizeof(AttributeTransformInfo) == 48u && offsetof(AttributeTransformInfo, min_values) == 16u);
static_assert(std::is_standard_layout_v<DecodeOptions> && std::is_trivially_copyable_v<DecodeOptions>);
static_assert(sizeof(DecodeOptions) == 16u);
static_assert(std::is_standard_layout_v<AttributeExtractChannel> && std::is_trivially_copyable_v<AttributeExtractChannel>);
static_assert(sizeof(AttributeExtractChannel) == 16u);
static_assert(std::is_standard_layout_v<AttributeEncodeConfig> && std::is_trivially_copyable_v<AttributeEncodeConfig>);
static_assert(sizeof(AttributeEncodeConfig) == 48u && offsetof(AttributeEncodeConfig, origin) == 16u);
static_assert(std::is_standard_layout_v<EncodeStats> && std::is_trivially_copyable_v<EncodeStats>);
static_assert(std::is_standard_layout_v<DirectExtractPlan> && std::is_trivially_copyable_v<DirectExtractPlan>);
static_assert(std::is_standard_layout_v<AttributeInput> && std::is_trivially_copyable_v<AttributeInput>);
static_assert(std::is_standard_layout_v<IndexBufferInput> && std::is_trivially_copyable_v<IndexBufferInput>);
static_assert(std::is_standard_layout_v<MetadataEntryInput> && std::is_trivially_copyable_v<MetadataEntryInput>);
static_assert(std::is_standard_layout_v<EncodeOptions> && std::is_trivially_copyable_v<EncodeOptions>);
static_assert(std::is_standard_layout_v<HostAllocatorCallbacks> && std::is_trivially_copyable_v<HostAllocatorCallbacks>);

