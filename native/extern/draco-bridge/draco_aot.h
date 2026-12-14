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

template <class T>
concept AllocatorPolicy =
    std::movable<T> &&
    std::default_initializable<T> &&
    requires(T& alloc, void* ptr, std::size_t bytes, std::size_t align) {
        { alloc.allocate(bytes, align) } noexcept -> std::same_as<void*>;
        { alloc.deallocate(ptr, bytes, align) } noexcept -> std::same_as<void>;
    };

template <class T>
concept SimdPolicy =
    std::is_empty_v<T> &&
    requires {
        { T::kEnableSimd } -> std::convertible_to<bool>;
        { T::kSimdFlags } -> std::convertible_to<std::uint32_t>;
    };

struct AlignedHeapAllocator final {
    [[nodiscard]] static void* allocate(std::size_t bytes, std::size_t align) noexcept {
        if (bytes == 0u || align == 0u || !std::has_single_bit(align)) [[unlikely]] {
            return nullptr;
        }
        const std::size_t eff = (align < alignof(std::max_align_t)) ? alignof(std::max_align_t) : align;
        return ::operator new(bytes, std::align_val_t{eff}, std::nothrow);
    }

    static void deallocate(void* ptr, std::size_t bytes, std::size_t align) noexcept {
        if (ptr == nullptr) [[unlikely]] {
            return;
        }
        assert(bytes > 0u && align > 0u && std::has_single_bit(align));
        const std::size_t eff = (align < alignof(std::max_align_t)) ? alignof(std::max_align_t) : align;
        ::operator delete(ptr, bytes, std::align_val_t{eff});
    }
};

class HostCallbackAllocator final {
public:
    constexpr HostCallbackAllocator() noexcept = default;
    explicit constexpr HostCallbackAllocator(HostAllocatorCallbacks cb) noexcept : cb_(cb) {}

    [[nodiscard]] void* allocate(std::size_t bytes, std::size_t align) const noexcept {
        if (bytes == 0u || align == 0u || !std::has_single_bit(align)) [[unlikely]] {
            return nullptr;
        }
        const std::size_t eff = (align < alignof(std::max_align_t)) ? alignof(std::max_align_t) : align;
        if (cb_.alloc_fn == nullptr && cb_.free_fn == nullptr) {
            return AlignedHeapAllocator::allocate(bytes, eff);
        }
        if (cb_.alloc_fn == nullptr || cb_.free_fn == nullptr) [[unlikely]] {
            return nullptr;
        }
        return cb_.alloc_fn(bytes, eff, cb_.user_ctx);
    }

    void deallocate(void* ptr, std::size_t bytes, std::size_t align) const noexcept {
        if (ptr == nullptr) [[unlikely]] {
            return;
        }
        assert(bytes > 0u && align > 0u && std::has_single_bit(align));
        const std::size_t eff = (align < alignof(std::max_align_t)) ? alignof(std::max_align_t) : align;
        if (cb_.alloc_fn == nullptr && cb_.free_fn == nullptr) {
            AlignedHeapAllocator::deallocate(ptr, bytes, eff);
            return;
        }
        assert(cb_.free_fn != nullptr);
        cb_.free_fn(ptr, bytes, eff, cb_.user_ctx);
    }

private:
    HostAllocatorCallbacks cb_{};
};

struct NativeSimdPolicy final {
    static constexpr bool kEnableSimd =
        (DRACO_AOT_HAS_AVX2 != 0) || (DRACO_AOT_HAS_SSE41 != 0) || (DRACO_AOT_HAS_NEON != 0);
    static constexpr std::uint32_t kSimdFlags =
        (DRACO_AOT_HAS_SSE41 ? kSimdFlagSse41 : 0u) |
        (DRACO_AOT_HAS_AVX2 ? kSimdFlagAvx2 : 0u) |
        (DRACO_AOT_HAS_F16C ? kSimdFlagF16c : 0u) |
        (DRACO_AOT_HAS_NEON ? kSimdFlagNeon : 0u) |
        (DRACO_AOT_HAS_NEON_FP16 ? kSimdFlagNeonFp16 : 0u);
};

struct ScalarSimdPolicy final {
    static constexpr bool kEnableSimd = false;
    static constexpr std::uint32_t kSimdFlags = 0u;
};

static_assert(AllocatorPolicy<AlignedHeapAllocator>);
static_assert(AllocatorPolicy<HostCallbackAllocator>);
static_assert(SimdPolicy<NativeSimdPolicy>);
static_assert(SimdPolicy<ScalarSimdPolicy>);

namespace detail {

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE bool is_ptr_aligned(const void* p, std::size_t align) noexcept {
    assert(align > 0u && std::has_single_bit(align));
    return (reinterpret_cast<std::uintptr_t>(p) & (align - 1u)) == 0u;
}

[[nodiscard]] constexpr bool checked_add(std::size_t a, std::size_t b, std::size_t& out) noexcept {
    if (a > std::numeric_limits<std::size_t>::max() - b) [[unlikely]] {
        return false;
    }
    out = a + b;
    return true;
}

[[nodiscard]] constexpr bool checked_mul(std::size_t a, std::size_t b, std::size_t& out) noexcept {
    if (a != 0u && b > std::numeric_limits<std::size_t>::max() / a) [[unlikely]] {
        return false;
    }
    out = a * b;
    return true;
}

[[nodiscard]] constexpr bool is_valid_geometry_type(GeometryType t) noexcept {
    return t == GeometryType::PointCloud || t == GeometryType::TriangularMesh;
}

[[nodiscard]] constexpr bool is_valid_attribute_type(AttributeType t) noexcept {
    const auto v = static_cast<std::uint32_t>(t);
    return v >= static_cast<std::uint32_t>(AttributeType::Position) &&
           v <= static_cast<std::uint32_t>(AttributeType::Generic);
}

[[nodiscard]] constexpr std::uint32_t data_type_size(DataType t) noexcept {
    switch (t) {
        case DataType::Int8:
        case DataType::UInt8:
        case DataType::Bool:
            return 1u;
        case DataType::Int16:
        case DataType::UInt16:
            return 2u;
        case DataType::Int32:
        case DataType::UInt32:
        case DataType::Float32:
            return 4u;
        case DataType::Int64:
        case DataType::UInt64:
        case DataType::Float64:
            return 8u;
        case DataType::Invalid:
        default:
            return 0u;
    }
}

[[nodiscard]] constexpr std::uint32_t output_format_elem_size(
    OutputFormat fmt, DataType native_dt, std::uint32_t num_components) noexcept {
    switch (fmt) {
        case OutputFormat::Native:
            return data_type_size(native_dt) * num_components;
        case OutputFormat::Int8:
        case OutputFormat::UInt8:
        case OutputFormat::Bool:
        case OutputFormat::UNorm8:
        case OutputFormat::SNorm8:
            return num_components;
        case OutputFormat::Int16:
        case OutputFormat::UInt16:
        case OutputFormat::Float16:
        case OutputFormat::UNorm16:
        case OutputFormat::SNorm16:
            return 2u * num_components;
        case OutputFormat::Int32:
        case OutputFormat::UInt32:
        case OutputFormat::Float32:
            return 4u * num_components;
        case OutputFormat::Int64:
        case OutputFormat::UInt64:
        case OutputFormat::Float64:
            return 8u * num_components;
        case OutputFormat::SNorm10_10_10_2:
            return (num_components == 3u || num_components == 4u) ? 4u : 0u;
        default:
            return 0u;
    }
}

[[nodiscard]] constexpr draco::GeometryAttribute::Type to_draco_attr(AttributeType t) noexcept {
    switch (t) {
        case AttributeType::Position: return draco::GeometryAttribute::POSITION;
        case AttributeType::Normal: return draco::GeometryAttribute::NORMAL;
        case AttributeType::Color: return draco::GeometryAttribute::COLOR;
        case AttributeType::TexCoord: return draco::GeometryAttribute::TEX_COORD;
        case AttributeType::Generic: return draco::GeometryAttribute::GENERIC;
        case AttributeType::Invalid:
        default: return draco::GeometryAttribute::INVALID;
    }
}

[[nodiscard]] constexpr AttributeType from_draco_attr(draco::GeometryAttribute::Type t) noexcept {
    switch (t) {
        case draco::GeometryAttribute::POSITION: return AttributeType::Position;
        case draco::GeometryAttribute::NORMAL: return AttributeType::Normal;
        case draco::GeometryAttribute::COLOR: return AttributeType::Color;
        case draco::GeometryAttribute::TEX_COORD: return AttributeType::TexCoord;
        case draco::GeometryAttribute::GENERIC: return AttributeType::Generic;
        default: return AttributeType::Invalid;
    }
}

[[nodiscard]] constexpr draco::DataType to_draco_dt(DataType t) noexcept {
    switch (t) {
        case DataType::Int8: return draco::DT_INT8;
        case DataType::UInt8: return draco::DT_UINT8;
        case DataType::Int16: return draco::DT_INT16;
        case DataType::UInt16: return draco::DT_UINT16;
        case DataType::Int32: return draco::DT_INT32;
        case DataType::UInt32: return draco::DT_UINT32;
        case DataType::Int64: return draco::DT_INT64;
        case DataType::UInt64: return draco::DT_UINT64;
        case DataType::Float32: return draco::DT_FLOAT32;
        case DataType::Float64: return draco::DT_FLOAT64;
        case DataType::Bool: return draco::DT_BOOL;
        case DataType::Invalid:
        default: return draco::DT_INVALID;
    }
}

[[nodiscard]] constexpr DataType from_draco_dt(draco::DataType t) noexcept {
    switch (t) {
        case draco::DT_INT8: return DataType::Int8;
        case draco::DT_UINT8: return DataType::UInt8;
        case draco::DT_INT16: return DataType::Int16;
        case draco::DT_UINT16: return DataType::UInt16;
        case draco::DT_INT32: return DataType::Int32;
        case draco::DT_UINT32: return DataType::UInt32;
        case draco::DT_INT64: return DataType::Int64;
        case draco::DT_UINT64: return DataType::UInt64;
        case draco::DT_FLOAT32: return DataType::Float32;
        case draco::DT_FLOAT64: return DataType::Float64;
        case draco::DT_BOOL: return DataType::Bool;
        default: return DataType::Invalid;
    }
}

[[nodiscard]] constexpr TransformType from_draco_transform(
    draco::AttributeTransformType t) noexcept {
    switch (t) {
        case draco::ATTRIBUTE_QUANTIZATION_TRANSFORM: return TransformType::Quantization;
        case draco::ATTRIBUTE_OCTAHEDRON_TRANSFORM: return TransformType::Octahedron;
        default: return TransformType::None;
    }
}

[[nodiscard]] constexpr std::uint32_t geom_flag_for_attr(AttributeType t) noexcept {
    switch (t) {
        case AttributeType::Position: return kGeomFlagHasPosition;
        case AttributeType::Normal: return kGeomFlagHasNormal;
        case AttributeType::TexCoord: return kGeomFlagHasTexCoord;
        case AttributeType::Color: return kGeomFlagHasColor;
        case AttributeType::Invalid:
        case AttributeType::Generic:
        default: return 0u;
    }
}

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE std::uint16_t f32_to_f16_scalar(float f) noexcept {
    const std::uint32_t x = std::bit_cast<std::uint32_t>(f);
    const std::uint32_t sign = (x >> 16u) & 0x8000u;
    const std::uint32_t abs_x = x & 0x7FFF'FFFFu;
    if (abs_x >= 0x4780'0000u) [[unlikely]] {
        if (abs_x > 0x7F80'0000u) {
            return static_cast<std::uint16_t>(sign | 0x7E00u | ((abs_x >> 13u) & 0x01FFu));
        }
        return static_cast<std::uint16_t>(sign | 0x7C00u);
    }
    if (abs_x < 0x3880'0000u) [[unlikely]] {
        if (abs_x < 0x3300'0000u) {
            return static_cast<std::uint16_t>(sign);
        }
        const std::uint32_t exp = abs_x >> 23u;
        const std::uint32_t mant = (abs_x & 0x007F'FFFFu) | 0x0080'0000u;
        const std::uint32_t shift = 126u - exp;
        const std::uint32_t round_bit = std::uint32_t{1u} << (shift - 1u);
        const std::uint32_t sticky = (mant & (round_bit - 1u)) != 0u ? 1u : 0u;
        const std::uint32_t lsb = (mant >> shift) & 1u;
        const std::uint32_t rounded = (mant >> shift) + (((mant & round_bit) != 0u && ((sticky | lsb) != 0u)) ? 1u : 0u);
        return static_cast<std::uint16_t>(sign | rounded);
    }
    const std::uint32_t h_exp = ((abs_x >> 23u) - 112u) << 10u;
    const std::uint32_t mant = abs_x & 0x007F'FFFFu;
    const std::uint32_t round_add = 0x0000'0FFFu + ((mant >> 13u) & 1u);
    return static_cast<std::uint16_t>(sign | (h_exp + ((mant + round_add) >> 13u)));
}

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE float clamp_unit_pos(float v) noexcept {
    if (!(v == v) || v <= 0.0f) {
        return 0.0f;
    }
    return (v >= 1.0f) ? 1.0f : v;
}

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE float clamp_unit_signed(float v) noexcept {
    if (!(v == v)) {
        return 0.0f;
    }
    if (v <= -1.0f) {
        return -1.0f;
    }
    return (v >= 1.0f) ? 1.0f : v;
}

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE std::uint8_t f32_to_unorm8(float v) noexcept {
    return static_cast<std::uint8_t>(clamp_unit_pos(v) * 255.0f + 0.5f);
}

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE std::int8_t f32_to_snorm8(float v) noexcept {
    const float s = clamp_unit_signed(v) * 127.0f;
    return static_cast<std::int8_t>(s + (s >= 0.0f ? 0.5f : -0.5f));
}

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE std::uint16_t f32_to_unorm16(float v) noexcept {
    return static_cast<std::uint16_t>(clamp_unit_pos(v) * 65535.0f + 0.5f);
}

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE std::int16_t f32_to_snorm16(float v) noexcept {
    const float s = clamp_unit_signed(v) * 32767.0f;
    return static_cast<std::int16_t>(s + (s >= 0.0f ? 0.5f : -0.5f));
}

[[nodiscard]] DRACO_AOT_ALWAYS_INLINE std::uint32_t f32x4_to_snorm10_10_10_2(
    float x, float y, float z, float w) noexcept {
    const auto pack10 = [](float v) noexcept -> std::uint32_t {
        const float s = clamp_unit_signed(v) * 511.0f;
        const auto q = static_cast<std::int32_t>(s + (s >= 0.0f ? 0.5f : -0.5f));
        return static_cast<std::uint32_t>(q) & 0x3FFu;
    };
    const float ws = clamp_unit_signed(w);
    const std::int32_t wq = (ws >= 0.5f) ? 1 : ((ws <= -0.5f) ? -1 : 0);
    const std::uint32_t wbits = static_cast<std::uint32_t>(wq) & 0x3u;
    return pack10(x) | (pack10(y) << 10u) | (pack10(z) << 20u) | (wbits << 30u);
}

template <class TInt>
[[nodiscard]] constexpr TInt clamp_double_to_int(double v) noexcept {
    if (!(v == v)) [[unlikely]] {
        return static_cast<TInt>(0);
    }
    if constexpr (std::is_same_v<TInt, std::uint64_t>) {
        if (v <= 0.0) {
            return 0u;
        }
        if (v >= 18446744073709551616.0) {
            return std::numeric_limits<std::uint64_t>::max();
        }
        return static_cast<std::uint64_t>(v);
    } else if constexpr (std::is_same_v<TInt, std::int64_t>) {
        if (v <= -9223372036854775808.0) {
            return std::numeric_limits<std::int64_t>::min();
        }
        if (v >= 9223372036854775808.0) {
            return std::numeric_limits<std::int64_t>::max();
        }
        return static_cast<std::int64_t>(v);
    } else {
        const auto lo = static_cast<double>(std::numeric_limits<TInt>::min());
        const auto hi = static_cast<double>(std::numeric_limits<TInt>::max());
        if (v <= lo) {
            return std::numeric_limits<TInt>::min();
        }
        if (v >= hi) {
            return std::numeric_limits<TInt>::max();
        }
        return static_cast<TInt>(v);
    }
}

[[nodiscard]] inline double read_scalar_f64(const std::uint8_t* src, DataType dt) noexcept {
    switch (dt) {
        case DataType::Int8: {
            std::int8_t v = 0;
            std::memcpy(&v, src, 1u);
            return static_cast<double>(v);
        }
        case DataType::UInt8:
        case DataType::Bool: {
            std::uint8_t v = 0u;
            std::memcpy(&v, src, 1u);
            return static_cast<double>(v);
        }
        case DataType::Int16: {
            std::int16_t v = 0;
            std::memcpy(&v, src, 2u);
            return static_cast<double>(v);
        }
        case DataType::UInt16: {
            std::uint16_t v = 0u;
            std::memcpy(&v, src, 2u);
            return static_cast<double>(v);
        }
        case DataType::Int32: {
            std::int32_t v = 0;
            std::memcpy(&v, src, 4u);
            return static_cast<double>(v);
        }
        case DataType::UInt32: {
            std::uint32_t v = 0u;
            std::memcpy(&v, src, 4u);
            return static_cast<double>(v);
        }
        case DataType::Int64: {
            std::int64_t v = 0;
            std::memcpy(&v, src, 8u);
            return static_cast<double>(v);
        }
        case DataType::UInt64: {
            std::uint64_t v = 0u;
            std::memcpy(&v, src, 8u);
            return static_cast<double>(v);
        }
        case DataType::Float32: {
            float v = 0.0f;
            std::memcpy(&v, src, 4u);
            return static_cast<double>(v);
        }
        case DataType::Float64: {
            double v = 0.0;
            std::memcpy(&v, src, 8u);
            return v;
        }
        case DataType::Invalid:
        default:
            return 0.0;
    }
}

inline void write_scalar_from_f64(std::uint8_t* dst, OutputFormat fmt, double v) noexcept {
    switch (fmt) {
        case OutputFormat::Int8: {
            const auto o = clamp_double_to_int<std::int8_t>(v);
            std::memcpy(dst, &o, 1u);
            return;
        }
        case OutputFormat::UInt8: {
            const auto o = clamp_double_to_int<std::uint8_t>(v);
            std::memcpy(dst, &o, 1u);
            return;
        }
        case OutputFormat::Bool: {
            const std::uint8_t o = (v != 0.0 && v == v) ? 1u : 0u;
            std::memcpy(dst, &o, 1u);
            return;
        }
        case OutputFormat::Int16: {
            const auto o = clamp_double_to_int<std::int16_t>(v);
            std::memcpy(dst, &o, 2u);
            return;
        }
        case OutputFormat::UInt16: {
            const auto o = clamp_double_to_int<std::uint16_t>(v);
            std::memcpy(dst, &o, 2u);
            return;
        }
        case OutputFormat::Int32: {
            const auto o = clamp_double_to_int<std::int32_t>(v);
            std::memcpy(dst, &o, 4u);
            return;
        }
        case OutputFormat::UInt32: {
            const auto o = clamp_double_to_int<std::uint32_t>(v);
            std::memcpy(dst, &o, 4u);
            return;
        }
        case OutputFormat::Int64: {
            const auto o = clamp_double_to_int<std::int64_t>(v);
            std::memcpy(dst, &o, 8u);
            return;
        }
        case OutputFormat::UInt64: {
            const auto o = clamp_double_to_int<std::uint64_t>(v);
            std::memcpy(dst, &o, 8u);
            return;
        }
        case OutputFormat::Float32: {
            const auto o = static_cast<float>(v);
            std::memcpy(dst, &o, 4u);
            return;
        }
        case OutputFormat::Float64: {
            std::memcpy(dst, &v, 8u);
            return;
        }
        case OutputFormat::Float16: {
            const std::uint16_t o = f32_to_f16_scalar(static_cast<float>(v));
            std::memcpy(dst, &o, 2u);
            return;
        }
        case OutputFormat::UNorm8: {
            const std::uint8_t o = f32_to_unorm8(static_cast<float>(v));
            std::memcpy(dst, &o, 1u);
            return;
        }
        case OutputFormat::SNorm8: {
            const std::int8_t o = f32_to_snorm8(static_cast<float>(v));
            std::memcpy(dst, &o, 1u);
            return;
        }
        case OutputFormat::UNorm16: {
            const std::uint16_t o = f32_to_unorm16(static_cast<float>(v));
            std::memcpy(dst, &o, 2u);
            return;
        }
        case OutputFormat::SNorm16: {
            const std::int16_t o = f32_to_snorm16(static_cast<float>(v));
            std::memcpy(dst, &o, 2u);
            return;
        }
        case OutputFormat::Native:
        case OutputFormat::SNorm10_10_10_2:
        default:
            return;
    }
}

inline void convert_f32_to_f16_contiguous(
    std::uint16_t* dst, const float* src, std::size_t count, bool enable_simd) noexcept {
    std::size_t i = 0u;
#if DRACO_AOT_HAS_AVX2 && DRACO_AOT_HAS_F16C
    if (enable_simd) {
        for (; i + 8u <= count; i += 8u) {
            const __m256 v = _mm256_loadu_ps(src + i);
            const __m128i h = _mm256_cvtps_ph(v, _MM_FROUND_TO_NEAREST_INT | _MM_FROUND_NO_EXC);
            _mm_storeu_si128(reinterpret_cast<__m128i*>(dst + i), h);
        }
    }
#elif DRACO_AOT_HAS_NEON_FP16
    if (enable_simd) {
        for (; i + 4u <= count; i += 4u) {
            const float32x4_t v = vld1q_f32(src + i);
            const float16x4_t h = vcvt_f16_f32(v);
            vst1_u16(dst + i, vreinterpret_u16_f16(h));
        }
    }
#else
    (void)enable_simd;
#endif
    for (; i < count; ++i) {
        dst[i] = f32_to_f16_scalar(src[i]);
    }
}

inline void convert_f32_to_unorm8_contiguous(
    std::uint8_t* dst, const float* src, std::size_t count, bool enable_simd) noexcept {
    std::size_t i = 0u;
#if DRACO_AOT_HAS_AVX2
    if (enable_simd) {
        const __m256 zero = _mm256_setzero_ps();
        const __m256 one = _mm256_set1_ps(1.0f);
        const __m256 scale = _mm256_set1_ps(255.0f);
        const __m256 half = _mm256_set1_ps(0.5f);
        for (; i + 16u <= count; i += 16u) {
            const __m256 a = _mm256_min_ps(_mm256_max_ps(_mm256_loadu_ps(src + i), zero), one);
            const __m256 b = _mm256_min_ps(_mm256_max_ps(_mm256_loadu_ps(src + i + 8u), zero), one);
            const __m256i ai = _mm256_cvttps_epi32(_mm256_add_ps(_mm256_mul_ps(a, scale), half));
            const __m256i bi = _mm256_cvttps_epi32(_mm256_add_ps(_mm256_mul_ps(b, scale), half));
            const __m256i p16 = _mm256_permute4x64_epi64(_mm256_packus_epi32(ai, bi), 0xD8);
            const __m128i lo = _mm256_castsi256_si128(p16);
            const __m128i hi = _mm256_extracti128_si256(p16, 1);
            _mm_storeu_si128(reinterpret_cast<__m128i*>(dst + i), _mm_packus_epi16(lo, hi));
        }
    }
#elif DRACO_AOT_HAS_NEON
    if (enable_simd) {
        const float32x4_t zero = vdupq_n_f32(0.0f);
        const float32x4_t one = vdupq_n_f32(1.0f);
        const float32x4_t scale = vdupq_n_f32(255.0f);
        const float32x4_t half = vdupq_n_f32(0.5f);
        for (; i + 8u <= count; i += 8u) {
            const float32x4_t a = vminq_f32(vmaxq_f32(vld1q_f32(src + i), zero), one);
            const float32x4_t b = vminq_f32(vmaxq_f32(vld1q_f32(src + i + 4u), zero), one);
            const uint32x4_t au = vcvtq_u32_f32(vmlaq_f32(half, a, scale));
            const uint32x4_t bu = vcvtq_u32_f32(vmlaq_f32(half, b, scale));
            const uint16x8_t p16 = vcombine_u16(vqmovn_u32(au), vqmovn_u32(bu));
            vst1_u8(dst + i, vqmovn_u16(p16));
        }
    }
#else
    (void)enable_simd;
#endif
    for (; i < count; ++i) {
        dst[i] = f32_to_unorm8(src[i]);
    }
}

[[nodiscard]] inline StatusCode extract_mesh_indices_u32(
    const draco::Mesh& mesh, std::span<std::uint32_t> dst) noexcept {
    const std::uint32_t num_faces = mesh.num_faces();
    std::size_t total = 0u;
    if (!checked_mul(static_cast<std::size_t>(num_faces), 3u, total)) [[unlikely]] {
        return StatusCode::SizeOverflow;
    }
    if (dst.size() < total) [[unlikely]] {
        return StatusCode::BufferTooSmall;
    }
    if (num_faces == 0u) [[unlikely]] {
        return StatusCode::Ok;
    }
    if (dst.data() == nullptr) [[unlikely]] {
        return StatusCode::NullPointer;
    }
    std::uint32_t* const out = dst.data();
    std::uint32_t f = 0u;
    for (; f + 4u <= num_faces; f += 4u) {
        const auto& f0 = mesh.face(draco::FaceIndex(f));
        const auto& f1 = mesh.face(draco::FaceIndex(f + 1u));
        const auto& f2 = mesh.face(draco::FaceIndex(f + 2u));
        const auto& f3 = mesh.face(draco::FaceIndex(f + 3u));
        const std::size_t b = static_cast<std::size_t>(f) * 3u;
        out[b] = f0[0].value();
        out[b + 1u] = f0[1].value();
        out[b + 2u] = f0[2].value();
        out[b + 3u] = f1[0].value();
        out[b + 4u] = f1[1].value();
        out[b + 5u] = f1[2].value();
        out[b + 6u] = f2[0].value();
        out[b + 7u] = f2[1].value();
        out[b + 8u] = f2[2].value();
        out[b + 9u] = f3[0].value();
        out[b + 10u] = f3[1].value();
        out[b + 11u] = f3[2].value();
    }
    for (; f < num_faces; ++f) {
        const auto& face = mesh.face(draco::FaceIndex(f));
        const std::size_t b = static_cast<std::size_t>(f) * 3u;
        out[b] = face[0].value();
        out[b + 1u] = face[1].value();
        out[b + 2u] = face[2].value();
    }
    return StatusCode::Ok;
}

[[nodiscard]] inline StatusCode narrow_u32_to_u16_checked(
    std::uint16_t* dst, const std::uint32_t* src, std::size_t count, bool enable_simd) noexcept {
    std::size_t i = 0u;
    std::uint32_t scalar_or = 0u;
#if DRACO_AOT_HAS_AVX2
    if (enable_simd && count >= 16u) {
        __m256i acc_or = _mm256_setzero_si256();
        for (; i + 16u <= count; i += 16u) {
            const __m256i v0 = _mm256_loadu_si256(reinterpret_cast<const __m256i*>(src + i));
            const __m256i v1 = _mm256_loadu_si256(reinterpret_cast<const __m256i*>(src + i + 8u));
            acc_or = _mm256_or_si256(acc_or, _mm256_or_si256(v0, v1));
            const __m256i packed = _mm256_permute4x64_epi64(_mm256_packus_epi32(v0, v1), 0xD8);
            _mm256_storeu_si256(reinterpret_cast<__m256i*>(dst + i), packed);
        }
        const __m256i hi_mask = _mm256_set1_epi32(static_cast<int>(0xFFFF'0000u));
        if (_mm256_testz_si256(acc_or, hi_mask) == 0) [[unlikely]] {
            return StatusCode::IndexOverflow16;
        }
    }
#elif DRACO_AOT_HAS_SSE41
    if (enable_simd && count >= 8u) {
        __m128i acc_or = _mm_setzero_si128();
        for (; i + 8u <= count; i += 8u) {
            const __m128i v0 = _mm_loadu_si128(reinterpret_cast<const __m128i*>(src + i));
            const __m128i v1 = _mm_loadu_si128(reinterpret_cast<const __m128i*>(src + i + 4u));
            acc_or = _mm_or_si128(acc_or, _mm_or_si128(v0, v1));
            _mm_storeu_si128(reinterpret_cast<__m128i*>(dst + i), _mm_packus_epi32(v0, v1));
        }
        const __m128i hi_mask = _mm_set1_epi32(static_cast<int>(0xFFFF'0000u));
        if (_mm_testz_si128(acc_or, hi_mask) == 0) [[unlikely]] {
            return StatusCode::IndexOverflow16;
        }
    }
#elif DRACO_AOT_HAS_NEON
    if (enable_simd && count >= 8u) {
        uint32x4_t acc_or = vdupq_n_u32(0u);
        for (; i + 8u <= count; i += 8u) {
            const uint32x4_t v0 = vld1q_u32(src + i);
            const uint32x4_t v1 = vld1q_u32(src + i + 4u);
            acc_or = vorrq_u32(acc_or, vorrq_u32(v0, v1));
            vst1q_u16(dst + i, vcombine_u16(vqmovn_u32(v0), vqmovn_u32(v1)));
        }
        if (vmaxvq_u32(acc_or) > 0xFFFFu) [[unlikely]] {
            return StatusCode::IndexOverflow16;
        }
    }
#else
    (void)enable_simd;
#endif
    for (; i < count; ++i) {
        const std::uint32_t v = src[i];
        scalar_or |= v;
        dst[i] = static_cast<std::uint16_t>(v);
    }
    return (scalar_or > 0xFFFFu) ? StatusCode::IndexOverflow16 : StatusCode::Ok;
}

[[nodiscard]] inline StatusCode extract_mesh_indices_u16(
    const draco::Mesh& mesh, std::span<std::uint16_t> dst, bool enable_simd) noexcept {
    const std::uint32_t num_faces = mesh.num_faces();
    std::size_t total = 0u;
    if (!checked_mul(static_cast<std::size_t>(num_faces), 3u, total)) [[unlikely]] {
        return StatusCode::SizeOverflow;
    }
    if (dst.size() < total) [[unlikely]] {
        return StatusCode::BufferTooSmall;
    }
    if (num_faces == 0u) [[unlikely]] {
        return StatusCode::Ok;
    }
    if (dst.data() == nullptr) [[unlikely]] {
        return StatusCode::NullPointer;
    }

    constexpr std::uint32_t kBatchFaces = 64u;
    alignas(kCacheLineSize) std::array<std::uint32_t, kBatchFaces * 3u> tmp{};
    std::uint16_t* const out = dst.data();

    std::uint32_t f = 0u;
    while (f < num_faces) {
        const std::uint32_t batch = (num_faces - f < kBatchFaces) ? (num_faces - f) : kBatchFaces;
        for (std::uint32_t k = 0u; k < batch; ++k) {
            const auto& face = mesh.face(draco::FaceIndex(f + k));
            const std::size_t tb = static_cast<std::size_t>(k) * 3u;
            tmp[tb] = face[0].value();
            tmp[tb + 1u] = face[1].value();
            tmp[tb + 2u] = face[2].value();
        }
        const StatusCode rc = narrow_u32_to_u16_checked(
            out + static_cast<std::size_t>(f) * 3u,
            tmp.data(),
            static_cast<std::size_t>(batch) * 3u,
            enable_simd);
        if (rc != StatusCode::Ok) [[unlikely]] {
            return rc;
        }
        f += batch;
    }
    return StatusCode::Ok;
}

enum class FastChannelOp : std::uint8_t {
    CopyExact = 0u,
    Copy4 = 1u,
    Copy8 = 2u,
    Copy12 = 3u,
    Copy16 = 4u,
    F32ToF16 = 5u,
    F32ToUNorm8 = 6u,
    F32ToSNorm8 = 7u,
    F32ToUNorm16 = 8u,
    F32ToSNorm16 = 9u,
    F32ToSNorm10_10_10_2 = 10u,
    GenericConvert = 11u,
};

struct ResolvedChannel final {
    const draco::PointAttribute* att{nullptr};
    const std::uint8_t* src_base{nullptr};
    std::size_t src_stride{0u};
    std::size_t src_elem_bytes{0u};
    std::size_t src_buffer_bytes{0u};
    std::uint32_t dst_offset{0u};
    std::uint32_t num_components{0u};
    std::uint32_t att_size{0u};
    DataType src_dt{DataType::Invalid};
    OutputFormat dst_fmt{OutputFormat::Native};
    FastChannelOp op{FastChannelOp::GenericConvert};
    bool direct_identity{false};
};

[[nodiscard]] constexpr bool format_matches_native(OutputFormat fmt, DataType dt) noexcept {
    if (fmt == OutputFormat::Native) {
        return true;
    }
    const auto f = static_cast<std::uint32_t>(fmt);
    const auto d = static_cast<std::uint32_t>(dt);
    return f >= 1u && f <= 11u && f == d;
}

[[nodiscard]] constexpr FastChannelOp select_fast_op(
    DataType src_dt, OutputFormat dst_fmt, std::size_t elem_bytes) noexcept {
    if (format_matches_native(dst_fmt, src_dt)) {
        switch (elem_bytes) {
            case 4u: return FastChannelOp::Copy4;
            case 8u: return FastChannelOp::Copy8;
            case 12u: return FastChannelOp::Copy12;
            case 16u: return FastChannelOp::Copy16;
            default: return FastChannelOp::CopyExact;
        }
    }
    if (src_dt == DataType::Float32) {
        switch (dst_fmt) {
            case OutputFormat::Float16: return FastChannelOp::F32ToF16;
            case OutputFormat::UNorm8: return FastChannelOp::F32ToUNorm8;
            case OutputFormat::SNorm8: return FastChannelOp::F32ToSNorm8;
            case OutputFormat::UNorm16: return FastChannelOp::F32ToUNorm16;
            case OutputFormat::SNorm16: return FastChannelOp::F32ToSNorm16;
            case OutputFormat::SNorm10_10_10_2: return FastChannelOp::F32ToSNorm10_10_10_2;
            default: break;
        }
    }
    return FastChannelOp::GenericConvert;
}

DRACO_AOT_ALWAYS_INLINE void emit_channel_vertex(
    std::uint8_t* dst, const std::uint8_t* src, const ResolvedChannel& ch) noexcept {
    switch (ch.op) {
        case FastChannelOp::Copy12:
            std::memcpy(dst, src, 12u);
            return;
        case FastChannelOp::Copy8:
            std::memcpy(dst, src, 8u);
            return;
        case FastChannelOp::Copy16:
            std::memcpy(dst, src, 16u);
            return;
        case FastChannelOp::Copy4:
            std::memcpy(dst, src, 4u);
            return;
        case FastChannelOp::CopyExact:
            std::memcpy(dst, src, ch.src_elem_bytes);
            return;
        case FastChannelOp::F32ToF16:
            for (std::uint32_t c = 0u; c < ch.num_components; ++c) {
                float f = 0.0f;
                std::memcpy(&f, src + static_cast<std::size_t>(c) * 4u, 4u);
                const std::uint16_t h = f32_to_f16_scalar(f);
                std::memcpy(dst + static_cast<std::size_t>(c) * 2u, &h, 2u);
            }
            return;
        case FastChannelOp::F32ToUNorm8:
            for (std::uint32_t c = 0u; c < ch.num_components; ++c) {
                float f = 0.0f;
                std::memcpy(&f, src + static_cast<std::size_t>(c) * 4u, 4u);
                dst[c] = f32_to_unorm8(f);
            }
            return;
        case FastChannelOp::F32ToSNorm8:
            for (std::uint32_t c = 0u; c < ch.num_components; ++c) {
                float f = 0.0f;
                std::memcpy(&f, src + static_cast<std::size_t>(c) * 4u, 4u);
                const std::int8_t s = f32_to_snorm8(f);
                std::memcpy(dst + c, &s, 1u);
            }
            return;
        case FastChannelOp::F32ToUNorm16:
            for (std::uint32_t c = 0u; c < ch.num_components; ++c) {
                float f = 0.0f;
                std::memcpy(&f, src + static_cast<std::size_t>(c) * 4u, 4u);
                const std::uint16_t u = f32_to_unorm16(f);
                std::memcpy(dst + static_cast<std::size_t>(c) * 2u, &u, 2u);
            }
            return;
        case FastChannelOp::F32ToSNorm16:
            for (std::uint32_t c = 0u; c < ch.num_components; ++c) {
                float f = 0.0f;
                std::memcpy(&f, src + static_cast<std::size_t>(c) * 4u, 4u);
                const std::int16_t s = f32_to_snorm16(f);
                std::memcpy(dst + static_cast<std::size_t>(c) * 2u, &s, 2u);
            }
            return;
        case FastChannelOp::F32ToSNorm10_10_10_2: {
            float xyz[4] = {0.0f, 0.0f, 0.0f, 0.0f};
            std::memcpy(xyz, src, static_cast<std::size_t>(ch.num_components) * 4u);
            const std::uint32_t packed = f32x4_to_snorm10_10_10_2(xyz[0], xyz[1], xyz[2], xyz[3]);
            std::memcpy(dst, &packed, 4u);
            return;
        }
        case FastChannelOp::GenericConvert:
        default: {
            if (ch.dst_fmt == OutputFormat::SNorm10_10_10_2) {
                const std::size_t sc = data_type_size(ch.src_dt);
                float xyz[4] = {0.0f, 0.0f, 0.0f, 0.0f};
                for (std::uint32_t c = 0u; c < ch.num_components; ++c) {
                    xyz[c] = static_cast<float>(read_scalar_f64(src + static_cast<std::size_t>(c) * sc, ch.src_dt));
                }
                const std::uint32_t packed = f32x4_to_snorm10_10_10_2(xyz[0], xyz[1], xyz[2], xyz[3]);
                std::memcpy(dst, &packed, 4u);
                return;
            }
            const std::size_t sc = data_type_size(ch.src_dt);
            const std::size_t dc =
                output_format_elem_size(ch.dst_fmt, ch.src_dt, 1u);
            for (std::uint32_t c = 0u; c < ch.num_components; ++c) {
                const auto ci = static_cast<std::size_t>(c);
                const double val = read_scalar_f64(src + ci * sc, ch.src_dt);
                write_scalar_from_f64(dst + ci * dc, ch.dst_fmt, val);
            }
            return;
        }
    }
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode resolve_channels(
    const draco::PointCloud& pc,
    std::span<const AttributeExtractChannel> req,
    std::uint32_t vertex_stride_in,
    std::span<std::uint8_t> dst_bytes,
    std::array<ResolvedChannel, kMaxAttributes>& out_channels,
    std::uint32_t& out_stride,
    bool& out_all_identity) noexcept {
    if (req.empty() || req.size() > kMaxAttributes) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    const std::uint32_t num_points = pc.num_points();
    const int num_attrs = pc.num_attributes();
    if (num_attrs < 0) [[unlikely]] {
        return StatusCode::DecodeFailed;
    }

    struct ByteRange final {
        std::uint32_t begin;
        std::uint32_t end;
    };
    std::array<ByteRange, kMaxAttributes> ranges{};
    std::size_t max_end = 0u;
    bool all_identity = true;

    for (std::size_t i = 0u; i < req.size(); ++i) {
        const AttributeExtractChannel& c = req[i];
        if (c.flags != 0u) [[unlikely]] {
            return StatusCode::InvalidArgument;
        }
        if (c.attribute_index < 0 || c.attribute_index >= num_attrs) [[unlikely]] {
            return StatusCode::AttributeNotFound;
        }
        const draco::PointAttribute* const att = pc.attribute(c.attribute_index);
        if (att == nullptr || att->buffer() == nullptr) [[unlikely]] {
            return StatusCode::AttributeNotFound;
        }
        const DataType src_dt = from_draco_dt(att->data_type());
        const std::uint32_t src_comp_sz = data_type_size(src_dt);
        const auto comps = static_cast<std::uint32_t>(att->num_components());
        if (src_comp_sz == 0u || comps == 0u || comps > 16u) [[unlikely]] {
            return StatusCode::UnsupportedDataType;
        }
        const std::uint32_t dst_elem_bytes = output_format_elem_size(c.output_format, src_dt, comps);
        if (dst_elem_bytes == 0u) [[unlikely]] {
            return StatusCode::UnsupportedOutputFormat;
        }
        if (c.output_format == OutputFormat::SNorm10_10_10_2 && comps != 3u && comps != 4u) [[unlikely]] {
            return StatusCode::UnsupportedOutputFormat;
        }

        const std::size_t src_elem_bytes =
            static_cast<std::size_t>(comps) * static_cast<std::size_t>(src_comp_sz);
        const std::int64_t raw_stride = att->byte_stride();
        const std::int64_t raw_offset = att->byte_offset();
        if (raw_offset < 0 || raw_stride < static_cast<std::int64_t>(src_elem_bytes)) [[unlikely]] {
            return StatusCode::StrideMisaligned;
        }
        const auto src_stride = static_cast<std::size_t>(raw_stride);
        const auto src_offset = static_cast<std::size_t>(raw_offset);
        const std::size_t buf_sz = att->buffer()->data_size();
        if (src_offset > buf_sz) [[unlikely]] {
            return StatusCode::CorruptBitstream;
        }

        bool direct_id = false;
        if (att->is_mapping_identity() && att->size() >= num_points) {
            if (num_points == 0u) {
                direct_id = true;
            } else {
                std::size_t prefix = 0u;
                std::size_t req_src = 0u;
                if (checked_mul(static_cast<std::size_t>(num_points - 1u), src_stride, prefix) &&
                    checked_add(prefix, src_elem_bytes, req_src) &&
                    req_src <= (buf_sz - src_offset)) {
                    direct_id = true;
                }
            }
        }
        all_identity = all_identity && direct_id;

        ResolvedChannel rc{};
        rc.att = att;
        rc.src_base = (buf_sz > src_offset) ? (att->buffer()->data() + src_offset) : nullptr;
        rc.src_stride = src_stride;
        rc.src_elem_bytes = src_elem_bytes;
        rc.src_buffer_bytes = buf_sz - src_offset;
        rc.dst_offset = c.dst_byte_offset;
        rc.num_components = comps;
        rc.att_size = static_cast<std::uint32_t>(att->size());
        rc.src_dt = src_dt;
        rc.dst_fmt = c.output_format;
        rc.op = select_fast_op(src_dt, c.output_format, src_elem_bytes);
        rc.direct_identity = direct_id;
        out_channels[i] = rc;

        std::size_t field_end = 0u;
        if (!checked_add(static_cast<std::size_t>(c.dst_byte_offset),
                         static_cast<std::size_t>(dst_elem_bytes),
                         field_end) ||
            field_end > static_cast<std::size_t>(std::numeric_limits<std::uint32_t>::max())) [[unlikely]] {
            return StatusCode::SizeOverflow;
        }
        const auto r_begin = c.dst_byte_offset;
        const auto r_end = static_cast<std::uint32_t>(field_end);
        for (std::size_t j = 0u; j < i; ++j) {
            if (r_begin < ranges[j].end && ranges[j].begin < r_end) [[unlikely]] {
                return StatusCode::OverlappingLayout;
            }
        }
        ranges[i] = ByteRange{r_begin, r_end};
        if (field_end > max_end) {
            max_end = field_end;
        }
    }

    std::uint32_t eff_stride = vertex_stride_in;
    if (eff_stride == 0u && req.size() == 1u && req[0].dst_byte_offset == 0u) {
        eff_stride = static_cast<std::uint32_t>(max_end);
    }
    if (eff_stride == 0u || max_end > static_cast<std::size_t>(eff_stride)) [[unlikely]] {
        return StatusCode::StrideMisaligned;
    }

    if (num_points > 0u) {
        if (dst_bytes.data() == nullptr) [[unlikely]] {
            return StatusCode::NullPointer;
        }
        std::size_t prefix = 0u;
        std::size_t req_dst = 0u;
        if (!checked_mul(static_cast<std::size_t>(num_points - 1u),
                         static_cast<std::size_t>(eff_stride),
                         prefix) ||
            !checked_add(prefix, max_end, req_dst)) [[unlikely]] {
            return StatusCode::SizeOverflow;
        }
        if (dst_bytes.size() < req_dst) [[unlikely]] {
            return StatusCode::BufferTooSmall;
        }
    }

    out_stride = eff_stride;
    out_all_identity = all_identity;
    return StatusCode::Ok;
}

[[nodiscard]] inline StatusCode extract_channels_single_pass(
    const draco::PointCloud& pc,
    std::span<const AttributeExtractChannel> req,
    std::uint32_t vertex_stride_in,
    std::span<std::uint8_t> dst_bytes,
    bool enable_simd) noexcept {
    std::array<ResolvedChannel, kMaxAttributes> channels{};
    std::uint32_t stride = 0u;
    bool all_identity = false;
    if (const StatusCode rc =
            resolve_channels(pc, req, vertex_stride_in, dst_bytes, channels, stride, all_identity);
        rc != StatusCode::Ok) [[unlikely]] {
        return rc;
    }

    const std::uint32_t num_points = pc.num_points();
    if (num_points == 0u) [[unlikely]] {
        return StatusCode::Ok;
    }

    const std::size_t k = req.size();
    const auto dst_stride = static_cast<std::size_t>(stride);
    std::uint8_t* const dst_base = dst_bytes.data();

    if (k == 1u && channels[0].direct_identity) {
        const ResolvedChannel& ch = channels[0];
        std::uint8_t* const d0 = dst_base + ch.dst_offset;
        if (ch.op <= FastChannelOp::Copy16 &&
            dst_stride == ch.src_elem_bytes &&
            ch.src_stride == ch.src_elem_bytes) [[likely]] {
            std::memcpy(d0, ch.src_base, static_cast<std::size_t>(num_points) * ch.src_elem_bytes);
            return StatusCode::Ok;
        }
        if (ch.op == FastChannelOp::F32ToF16 &&
            ch.src_stride == ch.src_elem_bytes &&
            dst_stride == static_cast<std::size_t>(ch.num_components) * 2u &&
            is_ptr_aligned(ch.src_base, alignof(float)) &&
            is_ptr_aligned(d0, alignof(std::uint16_t))) {
            convert_f32_to_f16_contiguous(
                reinterpret_cast<std::uint16_t*>(d0),
                reinterpret_cast<const float*>(ch.src_base),
                static_cast<std::size_t>(num_points) * static_cast<std::size_t>(ch.num_components),
                enable_simd);
            return StatusCode::Ok;
        }
        if (ch.op == FastChannelOp::F32ToUNorm8 &&
            ch.src_stride == ch.src_elem_bytes &&
            dst_stride == static_cast<std::size_t>(ch.num_components) &&
            is_ptr_aligned(ch.src_base, alignof(float))) {
            convert_f32_to_unorm8_contiguous(
                d0,
                reinterpret_cast<const float*>(ch.src_base),
                static_cast<std::size_t>(num_points) * static_cast<std::size_t>(ch.num_components),
                enable_simd);
            return StatusCode::Ok;
        }
    }

    if (all_identity) [[likely]] {
        std::uint32_t v = 0u;
        for (; v + 4u <= num_points; v += 4u) {
            if (v + 16u < num_points) {
                for (std::size_t c = 0u; c < k; ++c) {
                    DRACO_AOT_PREFETCH_R(
                        channels[c].src_base + static_cast<std::size_t>(v + 16u) * channels[c].src_stride);
                }
            }
            for (std::uint32_t u = 0u; u < 4u; ++u) {
                const auto vi = static_cast<std::size_t>(v + u);
                std::uint8_t* const vdst = dst_base + vi * dst_stride;
                for (std::size_t c = 0u; c < k; ++c) {
                    const ResolvedChannel& ch = channels[c];
                    emit_channel_vertex(vdst + ch.dst_offset, ch.src_base + vi * ch.src_stride, ch);
                }
            }
        }
        for (; v < num_points; ++v) {
            const auto vi = static_cast<std::size_t>(v);
            std::uint8_t* const vdst = dst_base + vi * dst_stride;
            for (std::size_t c = 0u; c < k; ++c) {
                const ResolvedChannel& ch = channels[c];
                emit_channel_vertex(vdst + ch.dst_offset, ch.src_base + vi * ch.src_stride, ch);
            }
        }
        return StatusCode::Ok;
    }

    for (std::uint32_t v = 0u; v < num_points; ++v) {
        const auto vi = static_cast<std::size_t>(v);
        std::uint8_t* const vdst = dst_base + vi * dst_stride;
        for (std::size_t c = 0u; c < k; ++c) {
            const ResolvedChannel& ch = channels[c];
            const std::uint8_t* src = nullptr;
            if (ch.direct_identity) {
                src = ch.src_base + vi * ch.src_stride;
            } else {
                const draco::AttributeValueIndex avi = ch.att->mapped_index(draco::PointIndex(v));
                const std::uint32_t mapped = avi.value();
                if (mapped >= ch.att_size) [[unlikely]] {
                    return StatusCode::CorruptBitstream;
                }
                const std::size_t byte_off = static_cast<std::size_t>(mapped) * ch.src_stride;
                if (byte_off > ch.src_buffer_bytes - ch.src_elem_bytes) [[unlikely]] {
                    return StatusCode::CorruptBitstream;
                }
                src = ch.src_base + byte_off;
            }
            emit_channel_vertex(vdst + ch.dst_offset, src, ch);
        }
    }
    return StatusCode::Ok;
}

[[nodiscard]] inline GeometryHeader build_geometry_header(
    const draco::PointCloud& pc,
    const draco::Mesh* mesh_opt,
    std::size_t encoded_size) noexcept {
    GeometryHeader h{};
    h.geometry_type = (mesh_opt != nullptr) ? GeometryType::TriangularMesh : GeometryType::PointCloud;
    h.num_points = pc.num_points();
    h.num_faces = (mesh_opt != nullptr) ? mesh_opt->num_faces() : 0u;
    const int na = pc.num_attributes();
    h.num_attributes = (na > 0) ? static_cast<std::uint32_t>(na) : 0u;
    h.encoded_byte_size = static_cast<std::uint64_t>(encoded_size);

    std::uint32_t flags = 0u;
    if (mesh_opt != nullptr && h.num_points <= 65536u) {
        flags |= kGeomFlagFitsU16Indices;
    }
    for (std::uint32_t i = 0u; i < h.num_attributes; ++i) {
        const draco::PointAttribute* const att = pc.attribute(static_cast<int>(i));
        if (att != nullptr) {
            flags |= geom_flag_for_attr(from_draco_attr(att->attribute_type()));
        }
    }
    if (const draco::GeometryMetadata* const gm = pc.GetMetadata(); gm != nullptr) {
        flags |= kGeomFlagHasMetadata;
        const int ne = gm->num_entries();
        h.metadata_entry_count = (ne > 0) ? static_cast<std::uint32_t>(ne) : 0u;
    }
    h.flags = flags;
    return h;
}

[[nodiscard]] inline AttributeDesc build_attribute_desc(
    const draco::PointCloud& pc, std::uint32_t attr_idx) noexcept {
    AttributeDesc d{};
    const draco::PointAttribute* const att = pc.attribute(static_cast<int>(attr_idx));
    if (att == nullptr) [[unlikely]] {
        return d;
    }
    const DataType dt = from_draco_dt(att->data_type());
    const auto comps = static_cast<std::uint32_t>(att->num_components());
    const std::uint32_t elem_sz = comps * data_type_size(dt);
    d.attribute_index = static_cast<std::int32_t>(attr_idx);
    d.unique_id = att->unique_id();
    d.attribute_type = from_draco_attr(att->attribute_type());
    d.data_type = dt;
    d.num_components = comps;
    d.num_unique_values = static_cast<std::uint32_t>(att->size());
    d.element_byte_size = elem_sz;
    d.source_byte_stride =
        (att->byte_stride() > 0) ? static_cast<std::uint32_t>(att->byte_stride()) : elem_sz;
    if (const draco::AttributeTransformData* const td = att->GetAttributeTransformData(); td != nullptr) {
        d.transform_type = from_draco_transform(td->transform_type());
    }
    d.normalized = att->normalized() ? 1u : 0u;
    d.is_mapping_identity = att->is_mapping_identity() ? 1u : 0u;
    d.has_metadata =
        (pc.GetAttributeMetadataByAttributeId(static_cast<std::int32_t>(attr_idx)) != nullptr) ? 1u : 0u;
    return d;
}

[[nodiscard]] inline StatusCode query_attribute_transform(
    const draco::PointCloud& pc,
    std::int32_t attr_idx,
    AttributeTransformInfo& out_info) noexcept {
    out_info = AttributeTransformInfo{};
    if (attr_idx < 0 || attr_idx >= pc.num_attributes()) [[unlikely]] {
        return StatusCode::AttributeNotFound;
    }
    const draco::PointAttribute* const att = pc.attribute(attr_idx);
    if (att == nullptr) [[unlikely]] {
        return StatusCode::AttributeNotFound;
    }
    const draco::AttributeTransformData* const td = att->GetAttributeTransformData();
    if (td == nullptr) [[unlikely]] {
        return StatusCode::TransformNotFound;
    }
    if (td->transform_type() == draco::ATTRIBUTE_QUANTIZATION_TRANSFORM) {
        draco::AttributeQuantizationTransform qt;
        if (!qt.InitFromAttribute(*att)) [[unlikely]] {
            return StatusCode::TransformNotFound;
        }
        const auto dims = static_cast<std::uint32_t>(att->num_components());
        if (dims > kMaxQuantizationDims) [[unlikely]] {
            return StatusCode::InvalidArgument;
        }
        out_info.transform_type = TransformType::Quantization;
        out_info.quantization_bits = qt.quantization_bits();
        out_info.num_dimensions = dims;
        out_info.range = qt.range();
        for (std::uint32_t d = 0u; d < dims; ++d) {
            out_info.min_values[d] = qt.min_value(static_cast<std::int32_t>(d));
        }
        return StatusCode::Ok;
    }
    if (td->transform_type() == draco::ATTRIBUTE_OCTAHEDRON_TRANSFORM) {
        draco::AttributeOctahedronTransform ot;
        if (!ot.InitFromAttribute(*att)) [[unlikely]] {
            return StatusCode::TransformNotFound;
        }
        out_info.transform_type = TransformType::Octahedron;
        out_info.quantization_bits = ot.quantization_bits();
        out_info.num_dimensions = static_cast<std::uint32_t>(att->num_components());
        out_info.range = 0.0f;
        return StatusCode::Ok;
    }
    return StatusCode::TransformNotFound;
}

[[nodiscard]] inline const draco::Metadata* resolve_metadata_scope(
    const draco::PointCloud& pc, std::int32_t attr_idx) noexcept {
    if (attr_idx < 0) {
        return pc.GetMetadata();
    }
    if (attr_idx >= pc.num_attributes()) [[unlikely]] {
        return nullptr;
    }
    return pc.GetAttributeMetadataByAttributeId(attr_idx);
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode query_metadata_int32(
    const draco::PointCloud& pc,
    std::int32_t attr_idx,
    std::string_view key,
    std::int32_t& out_val) noexcept {
    const draco::Metadata* const md = resolve_metadata_scope(pc, attr_idx);
    if (md == nullptr) [[unlikely]] {
        return StatusCode::MetadataNotFound;
    }
    const std::string k(key);
    return md->GetEntryInt(k, &out_val) ? StatusCode::Ok : StatusCode::MetadataNotFound;
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode query_metadata_f64(
    const draco::PointCloud& pc,
    std::int32_t attr_idx,
    std::string_view key,
    double& out_val) noexcept {
    const draco::Metadata* const md = resolve_metadata_scope(pc, attr_idx);
    if (md == nullptr) [[unlikely]] {
        return StatusCode::MetadataNotFound;
    }
    const std::string k(key);
    return md->GetEntryDouble(k, &out_val) ? StatusCode::Ok : StatusCode::MetadataNotFound;
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode query_metadata_string(
    const draco::PointCloud& pc,
    std::int32_t attr_idx,
    std::string_view key,
    std::span<char> dst,
    std::size_t& out_len) noexcept {
    out_len = 0u;
    const draco::Metadata* const md = resolve_metadata_scope(pc, attr_idx);
    if (md == nullptr) [[unlikely]] {
        return StatusCode::MetadataNotFound;
    }
    std::string val;
    if (!md->GetEntryString(std::string(key), &val)) [[unlikely]] {
        return StatusCode::MetadataNotFound;
    }
    out_len = val.size();
    if (dst.size() < val.size()) [[unlikely]] {
        return StatusCode::BufferTooSmall;
    }
    if (!val.empty()) {
        if (dst.data() == nullptr) [[unlikely]] {
            return StatusCode::NullPointer;
        }
        std::memcpy(dst.data(), val.data(), val.size());
    }
    return StatusCode::Ok;
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode query_metadata_i32_array(
    const draco::PointCloud& pc,
    std::int32_t attr_idx,
    std::string_view key,
    std::span<std::int32_t> dst,
    std::size_t& out_count) noexcept {
    out_count = 0u;
    const draco::Metadata* const md = resolve_metadata_scope(pc, attr_idx);
    if (md == nullptr) [[unlikely]] {
        return StatusCode::MetadataNotFound;
    }
    std::vector<std::int32_t> vals;
    if (!md->GetEntryIntArray(std::string(key), &vals)) [[unlikely]] {
        return StatusCode::MetadataNotFound;
    }
    out_count = vals.size();
    if (dst.size() < vals.size()) [[unlikely]] {
        return StatusCode::BufferTooSmall;
    }
    if (!vals.empty()) {
        if (dst.data() == nullptr) [[unlikely]] {
            return StatusCode::NullPointer;
        }
        std::memcpy(dst.data(), vals.data(), vals.size() * sizeof(std::int32_t));
    }
    return StatusCode::Ok;
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode query_metadata_f64_array(
    const draco::PointCloud& pc,
    std::int32_t attr_idx,
    std::string_view key,
    std::span<double> dst,
    std::size_t& out_count) noexcept {
    out_count = 0u;
    const draco::Metadata* const md = resolve_metadata_scope(pc, attr_idx);
    if (md == nullptr) [[unlikely]] {
        return StatusCode::MetadataNotFound;
    }
    std::vector<double> vals;
    if (!md->GetEntryDoubleArray(std::string(key), &vals)) [[unlikely]] {
        return StatusCode::MetadataNotFound;
    }
    out_count = vals.size();
    if (dst.size() < vals.size()) [[unlikely]] {
        return StatusCode::BufferTooSmall;
    }
    if (!vals.empty()) {
        if (dst.data() == nullptr) [[unlikely]] {
            return StatusCode::NullPointer;
        }
        std::memcpy(dst.data(), vals.data(), vals.size() * sizeof(double));
    }
    return StatusCode::Ok;
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode validate_decode_options(
    const DecodeOptions& opts) noexcept {
    if (opts.struct_size != static_cast<std::uint32_t>(sizeof(DecodeOptions)) ||
        opts.reserved != 0u) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    const std::uint32_t allowed = kDecodeFlagPointCloudOnly | kDecodeFlagSkipAllTransforms;
    if ((opts.flags & ~allowed) != 0u) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    return StatusCode::Ok;
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode validate_encode_inputs(
    GeometryType geom_type,
    std::uint32_t num_points,
    std::span<const AttributeInput> inputs,
    const IndexBufferInput* indices_opt,
    const EncodeOptions& opts) noexcept {
    if (opts.struct_size != static_cast<std::uint32_t>(sizeof(EncodeOptions)) ||
        opts.reserved != 0u) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    if (!is_valid_geometry_type(geom_type)) [[unlikely]] {
        return StatusCode::UnsupportedGeometryType;
    }
    if (inputs.empty() || inputs.size() > kMaxAttributes) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    if (static_cast<std::uint32_t>(opts.encoding_method) >
        static_cast<std::uint32_t>(EncodingMethod::PointCloudKdTree)) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    if (opts.encode_speed < 0 || opts.encode_speed > 10 ||
        opts.decode_speed < 0 || opts.decode_speed > 10) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    const auto ok_q = [](std::int32_t q) noexcept { return q >= 0 && q <= 30; };
    if (!ok_q(opts.position_quantization_bits) ||
        !ok_q(opts.normal_quantization_bits) ||
        !ok_q(opts.tex_coord_quantization_bits) ||
        !ok_q(opts.color_quantization_bits) ||
        !ok_q(opts.generic_quantization_bits)) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    const std::uint32_t allowed_flags =
        kEncodeFlagValidateIndices | kEncodeFlagDeduplicateAttributes |
        kEncodeFlagDeduplicatePointIds | kEncodeFlagTrackProperties | kEncodeFlagForcePointCloud;
    if ((opts.flags & ~allowed_flags) != 0u) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    if (opts.metadata_entry_count > 0u && opts.metadata_entries == nullptr) [[unlikely]] {
        return StatusCode::NullPointer;
    }

    for (const AttributeInput& att : inputs) {
        if (!is_valid_attribute_type(att.attribute_type)) [[unlikely]] {
            return StatusCode::InvalidArgument;
        }
        const std::uint32_t comp_sz = data_type_size(att.data_type);
        if (comp_sz == 0u) [[unlikely]] {
            return StatusCode::UnsupportedDataType;
        }
        if (att.num_components == 0u || att.num_components > 16u ||
            att.reserved0 != 0u || att.reserved1 != 0u) [[unlikely]] {
            return StatusCode::InvalidArgument;
        }
        if (att.config_opt != nullptr) {
            const AttributeEncodeConfig& cfg = *att.config_opt;
            if (cfg.quantization_bits < -1 || cfg.quantization_bits > 30) [[unlikely]] {
                return StatusCode::InvalidArgument;
            }
            if ((cfg.flags & ~kAttrEncodeFlagExplicitQuantization) != 0u) [[unlikely]] {
                return StatusCode::InvalidArgument;
            }
            if ((cfg.flags & kAttrEncodeFlagExplicitQuantization) != 0u &&
                (att.num_components > kMaxQuantizationDims || !(cfg.range > 0.0f))) [[unlikely]] {
                return StatusCode::InvalidArgument;
            }
        }
        std::size_t elem_sz = 0u;
        if (!checked_mul(static_cast<std::size_t>(att.num_components),
                         static_cast<std::size_t>(comp_sz),
                         elem_sz)) [[unlikely]] {
            return StatusCode::SizeOverflow;
        }
        const std::size_t stride =
            (att.byte_stride == 0u) ? elem_sz : static_cast<std::size_t>(att.byte_stride);
        if (stride < elem_sz) [[unlikely]] {
            return StatusCode::StrideMisaligned;
        }
        if (num_points > 0u) {
            if (att.data == nullptr) [[unlikely]] {
                return StatusCode::NullPointer;
            }
            std::size_t prefix = 0u;
            std::size_t req = 0u;
            if (!checked_mul(static_cast<std::size_t>(num_points - 1u), stride, prefix) ||
                !checked_add(prefix, elem_sz, req)) [[unlikely]] {
                return StatusCode::SizeOverflow;
            }
            if (att.byte_length < req) [[unlikely]] {
                return StatusCode::BufferTooSmall;
            }
        }
    }

    const bool eff_mesh =
        (geom_type == GeometryType::TriangularMesh) &&
        ((opts.flags & kEncodeFlagForcePointCloud) == 0u);
    if (eff_mesh) {
        if (indices_opt == nullptr) [[unlikely]] {
            return StatusCode::NullPointer;
        }
        if ((indices_opt->index_count % 3u) != 0u) [[unlikely]] {
            return StatusCode::InvalidArgument;
        }
        if (indices_opt->index_stride != 2u && indices_opt->index_stride != 4u) [[unlikely]] {
            return StatusCode::StrideMisaligned;
        }
        if (indices_opt->index_count > 0u) {
            if (indices_opt->data == nullptr) [[unlikely]] {
                return StatusCode::NullPointer;
            }
            std::size_t req_bytes = 0u;
            if (!checked_mul(static_cast<std::size_t>(indices_opt->index_count),
                             static_cast<std::size_t>(indices_opt->index_stride),
                             req_bytes)) [[unlikely]] {
                return StatusCode::SizeOverflow;
            }
            if (indices_opt->byte_length < req_bytes) [[unlikely]] {
                return StatusCode::BufferTooSmall;
            }
            if ((opts.flags & kEncodeFlagValidateIndices) != 0u) {
                for (std::uint32_t i = 0u; i < indices_opt->index_count; ++i) {
                    const std::size_t off =
                        static_cast<std::size_t>(i) * static_cast<std::size_t>(indices_opt->index_stride);
                    std::uint32_t v = 0u;
                    if (indices_opt->index_stride == 2u) {
                        std::uint16_t v16 = 0u;
                        std::memcpy(&v16, indices_opt->data + off, 2u);
                        v = static_cast<std::uint32_t>(v16);
                    } else {
                        std::memcpy(&v, indices_opt->data + off, 4u);
                    }
                    if (v >= num_points) [[unlikely]] {
                        return StatusCode::FaceIndexOutOfBounds;
                    }
                }
            }
        }
    }
    return StatusCode::Ok;
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode attach_metadata_entries(
    draco::PointCloud& pc,
    std::span<const MetadataEntryInput> entries,
    std::span<const int> att_ids) noexcept {
    if (entries.empty()) {
        return StatusCode::Ok;
    }
    auto geom_md = std::make_unique<draco::GeometryMetadata>();
    std::array<std::unique_ptr<draco::AttributeMetadata>, kMaxAttributes> attr_mds{};

    const auto apply_entry = [](draco::Metadata& md, const MetadataEntryInput& e) noexcept -> StatusCode {
        if (e.key_utf8 == nullptr || e.key_length == 0u) [[unlikely]] {
            return StatusCode::InvalidArgument;
        }
        const std::string key(e.key_utf8, e.key_length);
        switch (e.kind) {
            case MetadataValueKind::Int32: {
                if (e.value_ptr == nullptr) [[unlikely]] {
                    return StatusCode::NullPointer;
                }
                std::int32_t v = 0;
                std::memcpy(&v, e.value_ptr, sizeof(v));
                md.AddEntryInt(key, v);
                return StatusCode::Ok;
            }
            case MetadataValueKind::Float64: {
                if (e.value_ptr == nullptr) [[unlikely]] {
                    return StatusCode::NullPointer;
                }
                double v = 0.0;
                std::memcpy(&v, e.value_ptr, sizeof(v));
                md.AddEntryDouble(key, v);
                return StatusCode::Ok;
            }
            case MetadataValueKind::Utf8String: {
                if (e.value_count > 0u && e.value_ptr == nullptr) [[unlikely]] {
                    return StatusCode::NullPointer;
                }
                md.AddEntryString(
                    key,
                    (e.value_count > 0u) ? std::string(static_cast<const char*>(e.value_ptr), e.value_count)
                                         : std::string{});
                return StatusCode::Ok;
            }
            case MetadataValueKind::Int32Array: {
                if (e.value_count > 0u && e.value_ptr == nullptr) [[unlikely]] {
                    return StatusCode::NullPointer;
                }
                std::vector<std::int32_t> arr(e.value_count);
                if (e.value_count > 0u) {
                    std::memcpy(arr.data(), e.value_ptr, static_cast<std::size_t>(e.value_count) * sizeof(std::int32_t));
                }
                md.AddEntryIntArray(key, arr);
                return StatusCode::Ok;
            }
            case MetadataValueKind::Float64Array: {
                if (e.value_count > 0u && e.value_ptr == nullptr) [[unlikely]] {
                    return StatusCode::NullPointer;
                }
                std::vector<double> arr(e.value_count);
                if (e.value_count > 0u) {
                    std::memcpy(arr.data(), e.value_ptr, static_cast<std::size_t>(e.value_count) * sizeof(double));
                }
                md.AddEntryDoubleArray(key, arr);
                return StatusCode::Ok;
            }
            default:
                return StatusCode::InvalidArgument;
        }
    };

    for (const MetadataEntryInput& e : entries) {
        if (e.target_attribute_index < 0) {
            if (const StatusCode rc = apply_entry(*geom_md, e); rc != StatusCode::Ok) [[unlikely]] {
                return rc;
            }
        } else {
            const auto ti = static_cast<std::size_t>(e.target_attribute_index);
            if (ti >= att_ids.size()) [[unlikely]] {
                return StatusCode::AttributeNotFound;
            }
            if (attr_mds[ti] == nullptr) {
                attr_mds[ti] = std::make_unique<draco::AttributeMetadata>();
                const draco::PointAttribute* const att = pc.attribute(att_ids[ti]);
                if (att != nullptr) {
                    attr_mds[ti]->set_att_unique_id(att->unique_id());
                }
            }
            if (const StatusCode rc = apply_entry(*attr_mds[ti], e); rc != StatusCode::Ok) [[unlikely]] {
                return rc;
            }
        }
    }

    for (std::size_t i = 0u; i < att_ids.size(); ++i) {
        if (attr_mds[i] != nullptr) {
            geom_md->AddAttributeMetadata(std::move(attr_mds[i]));
        }
    }
    pc.AddMetadata(std::move(geom_md));
    return StatusCode::Ok;
}

[[nodiscard]] constexpr int default_quant_for_attr(
    AttributeType t, const EncodeOptions& opts) noexcept {
    switch (t) {
        case AttributeType::Position: return opts.position_quantization_bits;
        case AttributeType::Normal: return opts.normal_quantization_bits;
        case AttributeType::TexCoord: return opts.tex_coord_quantization_bits;
        case AttributeType::Color: return opts.color_quantization_bits;
        case AttributeType::Generic: return opts.generic_quantization_bits;
        case AttributeType::Invalid:
        default: return 0;
    }
}

[[nodiscard]] DRACO_AOT_NOINLINE inline StatusCode encode_draco_buffer(
    GeometryType geom_type,
    std::uint32_t num_points,
    std::span<const AttributeInput> inputs,
    const IndexBufferInput* indices_opt,
    const EncodeOptions& opts,
    draco::EncoderBuffer& out_buf,
    EncodeStats& out_stats) noexcept {
    out_buf.Clear();
    out_stats = EncodeStats{};

    const bool eff_mesh =
        (geom_type == GeometryType::TriangularMesh) &&
        ((opts.flags & kEncodeFlagForcePointCloud) == 0u);

    draco::Mesh mesh;
    draco::PointCloud pc;
    draco::PointCloud* const target =
        eff_mesh ? static_cast<draco::PointCloud*>(&mesh) : &pc;
    target->set_num_points(num_points);

    std::array<int, kMaxAttributes> att_ids{};
    for (std::size_t i = 0u; i < inputs.size(); ++i) {
        const AttributeInput& in = inputs[i];
        const std::size_t elem_sz =
            static_cast<std::size_t>(in.num_components) *
            static_cast<std::size_t>(data_type_size(in.data_type));
        const std::size_t src_stride =
            (in.byte_stride == 0u) ? elem_sz : static_cast<std::size_t>(in.byte_stride);

        draco::GeometryAttribute ga;
        ga.Init(to_draco_attr(in.attribute_type),
                nullptr,
                static_cast<std::int8_t>(in.num_components),
                to_draco_dt(in.data_type),
                in.normalized != 0u,
                static_cast<std::int64_t>(elem_sz),
                0);
        const int att_id = target->AddAttribute(ga, true, num_points);
        if (att_id < 0) [[unlikely]] {
            return StatusCode::EncodeFailed;
        }
        att_ids[i] = att_id;
        draco::PointAttribute* const att = target->attribute(att_id);
        if (in.unique_id != kAutoUniqueId) {
            att->set_unique_id(in.unique_id);
        }
        if (num_points > 0u) {
            if (src_stride == elem_sz && att->buffer() != nullptr &&
                att->byte_stride() == static_cast<std::int64_t>(elem_sz) &&
                att->byte_offset() == 0 &&
                att->buffer()->data_size() >= static_cast<std::size_t>(num_points) * elem_sz) {
                std::memcpy(att->buffer()->data(),
                            in.data,
                            static_cast<std::size_t>(num_points) * elem_sz);
            } else {
                for (std::uint32_t p = 0u; p < num_points; ++p) {
                    att->SetAttributeValue(
                        draco::AttributeValueIndex(p),
                        in.data + static_cast<std::size_t>(p) * src_stride);
                }
            }
        }
    }

    if (eff_mesh && indices_opt != nullptr) {
        const std::uint32_t num_faces = indices_opt->index_count / 3u;
        mesh.SetNumFaces(num_faces);
        if (indices_opt->index_stride == 2u) {
            for (std::uint32_t f = 0u; f < num_faces; ++f) {
                const std::size_t b = static_cast<std::size_t>(f) * 3u;
                std::uint16_t idx[3] = {0u, 0u, 0u};
                std::memcpy(idx, indices_opt->data + b * 2u, 6u);
                mesh.SetFace(draco::FaceIndex(f),
                             {draco::PointIndex(idx[0]),
                              draco::PointIndex(idx[1]),
                              draco::PointIndex(idx[2])});
            }
        } else {
            for (std::uint32_t f = 0u; f < num_faces; ++f) {
                const std::size_t b = static_cast<std::size_t>(f) * 3u;
                std::uint32_t idx[3] = {0u, 0u, 0u};
                std::memcpy(idx, indices_opt->data + b * 4u, 12u);
                mesh.SetFace(draco::FaceIndex(f),
                             {draco::PointIndex(idx[0]),
                              draco::PointIndex(idx[1]),
                              draco::PointIndex(idx[2])});
            }
        }
    }

    if (opts.metadata_entry_count > 0u) {
        if (const StatusCode rc = attach_metadata_entries(
                *target,
                std::span<const MetadataEntryInput>{opts.metadata_entries, opts.metadata_entry_count},
                std::span<const int>{att_ids.data(), inputs.size()});
            rc != StatusCode::Ok) [[unlikely]] {
            return rc;
        }
    }

#ifdef DRACO_ATTRIBUTE_DEDUPLICATION_SUPPORTED
    if ((opts.flags & kEncodeFlagDeduplicateAttributes) != 0u) {
        if (!target->DeduplicateAttributeValues()) [[unlikely]] {
            return StatusCode::EncodeFailed;
        }
    }
#endif
#ifdef DRACO_ATTRIBUTE_INDICES_DEDUPLICATION_SUPPORTED
    if ((opts.flags & kEncodeFlagDeduplicatePointIds) != 0u) {
        target->DeduplicatePointIds();
    }
#endif

    draco::ExpertEncoder encoder =
        eff_mesh ? draco::ExpertEncoder(mesh) : draco::ExpertEncoder(pc);
    encoder.SetSpeedOptions(opts.encode_speed, opts.decode_speed);
    encoder.SetTrackEncodedProperties((opts.flags & kEncodeFlagTrackProperties) != 0u);

    switch (opts.encoding_method) {
        case EncodingMethod::MeshSequential:
            encoder.SetEncodingMethod(draco::MESH_SEQUENTIAL_ENCODING);
            break;
        case EncodingMethod::MeshEdgebreaker:
            encoder.SetEncodingMethod(draco::MESH_EDGEBREAKER_ENCODING);
            break;
        case EncodingMethod::PointCloudSequential:
            encoder.SetEncodingMethod(draco::POINT_CLOUD_SEQUENTIAL_ENCODING);
            break;
        case EncodingMethod::PointCloudKdTree:
            encoder.SetEncodingMethod(draco::POINT_CLOUD_KD_TREE_ENCODING);
            break;
        case EncodingMethod::Auto:
        default:
            break;
    }

    for (std::size_t i = 0u; i < inputs.size(); ++i) {
        const AttributeInput& in = inputs[i];
        const int aid = att_ids[i];
        const AttributeEncodeConfig* const cfg = in.config_opt;
        const int qbits = (cfg != nullptr && cfg->quantization_bits >= 0)
                              ? cfg->quantization_bits
                              : default_quant_for_attr(in.attribute_type, opts);
        if (cfg != nullptr && (cfg->flags & kAttrEncodeFlagExplicitQuantization) != 0u) {
            if (qbits > 0) {
                encoder.SetAttributeExplicitQuantization(
                    aid,
                    qbits,
                    static_cast<int>(in.num_components),
                    cfg->origin.data(),
                    cfg->range);
            }
        } else if (qbits > 0) {
            encoder.SetAttributeQuantization(aid, qbits);
        }

        if (cfg != nullptr && cfg->prediction_scheme != PredictionScheme::Default) {
            const draco::Status ps =
                encoder.SetAttributePredictionScheme(aid, static_cast<int>(cfg->prediction_scheme));
            if (!ps.ok()) [[unlikely]] {
                return StatusCode::EncodeFailed;
            }
        }
    }

    const draco::Status st = encoder.EncodeToBuffer(&out_buf);
    if (!st.ok()) [[unlikely]] {
        return StatusCode::EncodeFailed;
    }

    out_stats.encoded_byte_size = out_buf.size();
    out_stats.num_encoded_points = static_cast<std::uint64_t>(encoder.num_encoded_points());
    out_stats.num_encoded_faces = static_cast<std::uint64_t>(encoder.num_encoded_faces());
    return StatusCode::Ok;
}

class DecodedSlot final {
public:
    DecodedSlot() noexcept = default;
    DecodedSlot(const DecodedSlot&) = delete;
    DecodedSlot& operator=(const DecodedSlot&) = delete;

    ~DecodedSlot() noexcept {
        clear();
    }

    void clear() noexcept {
        if (mesh_ != nullptr) {
            std::destroy_at(mesh_);
            mesh_ = nullptr;
        }
        if (pc_ != nullptr) {
            std::destroy_at(pc_);
            pc_ = nullptr;
        }
        header_ = GeometryHeader{};
    }

    [[nodiscard]] StatusCode decode_in_place(
        std::span<const std::uint8_t> encoded,
        const DecodeOptions& options) noexcept {
        clear();
        if (encoded.empty()) [[unlikely]] {
            return StatusCode::CorruptBitstream;
        }
        if (encoded.data() == nullptr) [[unlikely]] {
            return StatusCode::NullPointer;
        }

        draco::DecoderBuffer buffer;
        buffer.Init(reinterpret_cast<const char*>(encoded.data()), encoded.size());

        const auto gtype_or = draco::Decoder::GetEncodedGeometryType(&buffer);
        if (!gtype_or.ok()) [[unlikely]] {
            return StatusCode::CorruptBitstream;
        }
        const draco::EncodedGeometryType gtype = gtype_or.value();
        if (gtype != draco::TRIANGULAR_MESH && gtype != draco::POINT_CLOUD) [[unlikely]] {
            return StatusCode::UnsupportedGeometryType;
        }

        draco::Decoder decoder;
        const bool skip_all = (options.flags & kDecodeFlagSkipAllTransforms) != 0u;
        constexpr std::array<AttributeType, 5u> kAllTypes = {
            AttributeType::Position,
            AttributeType::Normal,
            AttributeType::Color,
            AttributeType::TexCoord,
            AttributeType::Generic};
        for (const AttributeType at : kAllTypes) {
            if (skip_all || ((options.skip_transform_mask & skip_transform_bit(at)) != 0u)) {
                decoder.SetSkipAttributeTransform(to_draco_attr(at));
            }
        }

        const bool decode_mesh =
            (gtype == draco::TRIANGULAR_MESH) &&
            ((options.flags & kDecodeFlagPointCloudOnly) == 0u);

        if (decode_mesh) {
            mesh_ = std::construct_at(reinterpret_cast<draco::Mesh*>(mesh_storage_));
            const draco::Status st = decoder.DecodeBufferToGeometry(&buffer, mesh_);
            if (!st.ok()) [[unlikely]] {
                clear();
                return StatusCode::DecodeFailed;
            }
            if (mesh_->num_attributes() < 0 ||
                static_cast<std::uint32_t>(mesh_->num_attributes()) > kMaxAttributes) [[unlikely]] {
                clear();
                return StatusCode::DecodeFailed;
            }
            header_ = build_geometry_header(*mesh_, mesh_, encoded.size());
            return StatusCode::Ok;
        }

        pc_ = std::construct_at(reinterpret_cast<draco::PointCloud*>(pc_storage_));
        const draco::Status st = decoder.DecodeBufferToGeometry(&buffer, pc_);
        if (!st.ok()) [[unlikely]] {
            clear();
            return StatusCode::DecodeFailed;
        }
        if (pc_->num_attributes() < 0 ||
            static_cast<std::uint32_t>(pc_->num_attributes()) > kMaxAttributes) [[unlikely]] {
            clear();
            return StatusCode::DecodeFailed;
        }
        header_ = build_geometry_header(*pc_, nullptr, encoded.size());
        return StatusCode::Ok;
    }

    [[nodiscard]] bool has_geometry() const noexcept {
        return mesh_ != nullptr || pc_ != nullptr;
    }

    [[nodiscard]] const draco::PointCloud* active_cloud() const noexcept {
        return (mesh_ != nullptr) ? static_cast<const draco::PointCloud*>(mesh_) : pc_;
    }

    [[nodiscard]] const draco::Mesh* active_mesh() const noexcept {
        return mesh_;
    }

    [[nodiscard]] const GeometryHeader& header() const noexcept {
        return header_;
    }

private:
    draco::Mesh* mesh_{nullptr};
    draco::PointCloud* pc_{nullptr};
    GeometryHeader header_{};
    alignas(draco::Mesh) std::byte mesh_storage_[sizeof(draco::Mesh)]{};
    alignas(draco::PointCloud) std::byte pc_storage_[sizeof(draco::PointCloud)]{};
};

[[nodiscard]] inline StatusCode execute_direct_extract_plan(
    const DecodedSlot& slot,
    const DirectExtractPlan& plan,
    bool enable_simd) noexcept {
    if (plan.struct_size != static_cast<std::uint32_t>(sizeof(DirectExtractPlan))) [[unlikely]] {
        return StatusCode::InvalidArgument;
    }
    const draco::PointCloud* const pc = slot.active_cloud();
    if (pc == nullptr) [[unlikely]] {
        return StatusCode::NoDecodedGeometry;
    }

    if (plan.channel_count > 0u) {
        if (plan.channels == nullptr) [[unlikely]] {
            return StatusCode::NullPointer;
        }
        const StatusCode rc = extract_channels_single_pass(
            *pc,
            std::span<const AttributeExtractChannel>{plan.channels, plan.channel_count},
            plan.vertex_byte_stride,
            std::span<std::uint8_t>{plan.vertex_dst, plan.vertex_dst_capacity},
            enable_simd);
        if (rc != StatusCode::Ok) [[unlikely]] {
            return rc;
        }
    }

    if (plan.index_element_size != 0u) {
        const draco::Mesh* const mesh = slot.active_mesh();
        if (mesh == nullptr) [[unlikely]] {
            return StatusCode::UnsupportedGeometryType;
        }
        if (plan.index_element_size == 2u) {
            if (!is_ptr_aligned(plan.index_dst, alignof(std::uint16_t)) && plan.index_dst != nullptr) [[unlikely]] {
                return StatusCode::StrideMisaligned;
            }
            return extract_mesh_indices_u16(
                *mesh,
                std::span<std::uint16_t>{
                    reinterpret_cast<std::uint16_t*>(plan.index_dst),
                    plan.index_dst_capacity / sizeof(std::uint16_t)},
                enable_simd);
        }
        if (plan.index_element_size == 4u) {
            if (!is_ptr_aligned(plan.index_dst, alignof(std::uint32_t)) && plan.index_dst != nullptr) [[unlikely]] {
                return StatusCode::StrideMisaligned;
            }
            return extract_mesh_indices_u32(
                *mesh,
                std::span<std::uint32_t>{
                    reinterpret_cast<std::uint32_t*>(plan.index_dst),
                    plan.index_dst_capacity / sizeof(std::uint32_t)});
        }
        return StatusCode::StrideMisaligned;
    }
    return StatusCode::Ok;
}

DRACO_AOT_MSVC_ALIGN_PUSH
struct alignas(kCacheLineSize) StoreSlot final {
    static constexpr std::uint64_t kReadersMask = 0x7FFF'FFFFULL;
    static constexpr std::uint64_t kAliveBit = 1ULL << 31u;
    static constexpr std::uint32_t kGenShift = 32u;

    std::atomic<std::uint64_t> state{std::uint64_t{1u} << kGenShift};
    DecodedSlot* payload{nullptr};
    std::atomic<std::uint32_t> next_free{0x000F'FFFFu};
};
DRACO_AOT_MSVC_ALIGN_POP

class GenerationalSlotTable final {
public:
    static constexpr std::uint32_t kChunkShift = 8u;
    static constexpr std::uint32_t kChunkSize = 1u << kChunkShift;
    static constexpr std::uint32_t kChunkMask = kChunkSize - 1u;
    static constexpr std::uint32_t kMaxChunks = 256u;
    static constexpr std::uint32_t kMaxSlots = kMaxChunks * kChunkSize;
    static constexpr std::uint32_t kInvalidSlot = 0x000F'FFFFu;
    static constexpr std::uint64_t kFreeIndexMask = 0x000F'FFFFULL;
    static constexpr std::uint32_t kFreeTagShift = 20u;
    static constexpr std::uint64_t kEmptyFreeHead = static_cast<std::uint64_t>(kInvalidSlot);

    class ReadLease final {
    public:
        ReadLease() noexcept = default;
        ReadLease(StoreSlot* slot, const DecodedSlot* ptr) noexcept : slot_(slot), ptr_(ptr) {}
        ReadLease(const ReadLease&) = delete;
        ReadLease& operator=(const ReadLease&) = delete;

        ReadLease(ReadLease&& other) noexcept
            : slot_(std::exchange(other.slot_, nullptr)),
              ptr_(std::exchange(other.ptr_, nullptr)) {}

        ReadLease& operator=(ReadLease&& other) noexcept {
            if (this != &other) {
                release();
                slot_ = std::exchange(other.slot_, nullptr);
                ptr_ = std::exchange(other.ptr_, nullptr);
            }
            return *this;
        }

        ~ReadLease() noexcept {
            release();
        }

        [[nodiscard]] const DecodedSlot* get() const noexcept { return ptr_; }

    private:
        void release() noexcept {
            if (slot_ != nullptr) {
                slot_->state.fetch_sub(1u, std::memory_order_release);
                slot_ = nullptr;
                ptr_ = nullptr;
            }
        }

        StoreSlot* slot_{nullptr};
        const DecodedSlot* ptr_{nullptr};
    };

    using ReclaimFn = void (*)(DecodedSlot* payload, void* ctx) noexcept;

    GenerationalSlotTable() noexcept = default;
    GenerationalSlotTable(const GenerationalSlotTable&) = delete;
    GenerationalSlotTable& operator=(const GenerationalSlotTable&) = delete;

    GenerationalSlotTable(GenerationalSlotTable&& other) noexcept {
        move_from(other);
    }

    GenerationalSlotTable& operator=(GenerationalSlotTable&& other) noexcept {
        if (this != &other) {
            release_chunks();
            move_from(other);
        }
        return *this;
    }

    ~GenerationalSlotTable() noexcept {
        release_chunks();
    }

    [[nodiscard]] std::expected<std::uint64_t, StatusCode> insert(DecodedSlot* payload) noexcept {
        assert(payload != nullptr);
        std::uint32_t idx = kInvalidSlot;
        StoreSlot* slot = nullptr;
        if (const StatusCode rc = acquire_free_slot(idx, slot); rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        const std::uint64_t dormant = slot->state.load(std::memory_order_relaxed);
        const auto gen = static_cast<std::uint32_t>(dormant >> StoreSlot::kGenShift);
        slot->payload = payload;
        slot->state.store(
            (static_cast<std::uint64_t>(gen) << StoreSlot::kGenShift) | StoreSlot::kAliveBit,
            std::memory_order_release);
        return encode_handle(idx, gen);
    }

    [[nodiscard]] std::expected<ReadLease, StatusCode> acquire_read(std::uint64_t bits) const noexcept {
        std::uint32_t idx = 0u;
        std::uint32_t gen = 0u;
        if (!decode_handle(bits, idx, gen)) [[unlikely]] {
            return std::unexpected(StatusCode::InvalidHandle);
        }
        StoreSlot* const slot = find_slot(idx);
        if (slot == nullptr) [[unlikely]] {
            return std::unexpected(StatusCode::InvalidHandle);
        }
        std::uint64_t cur = slot->state.load(std::memory_order_acquire);
        for (;;) {
            if (static_cast<std::uint32_t>(cur >> StoreSlot::kGenShift) != gen ||
                (cur & StoreSlot::kAliveBit) == 0u) [[unlikely]] {
                return std::unexpected(StatusCode::InvalidHandle);
            }
            if ((cur & StoreSlot::kReadersMask) == StoreSlot::kReadersMask) [[unlikely]] {
                return std::unexpected(StatusCode::HandleBusy);
            }
            if (slot->state.compare_exchange_weak(
                    cur, cur + 1u, std::memory_order_acquire, std::memory_order_acquire)) [[likely]] {
                return ReadLease{slot, slot->payload};
            }
        }
    }

    [[nodiscard]] StatusCode remove(std::uint64_t bits, DecodedSlot*& out_payload) noexcept {
        out_payload = nullptr;
        std::uint32_t idx = 0u;
        std::uint32_t gen = 0u;
        if (!decode_handle(bits, idx, gen)) [[unlikely]] {
            return StatusCode::InvalidHandle;
        }
        StoreSlot* const slot = find_slot(idx);
        if (slot == nullptr) [[unlikely]] {
            return StatusCode::InvalidHandle;
        }
        const std::uint64_t expected =
            (static_cast<std::uint64_t>(gen) << StoreSlot::kGenShift) | StoreSlot::kAliveBit;
        const std::uint32_t next_gen = (gen == 0xFFFF'FFFFu) ? 1u : (gen + 1u);
        const std::uint64_t dead = static_cast<std::uint64_t>(next_gen) << StoreSlot::kGenShift;
        std::uint64_t observed = expected;
        if (!slot->state.compare_exchange_strong(
                observed, dead, std::memory_order_acq_rel, std::memory_order_acquire)) [[unlikely]] {
            if (static_cast<std::uint32_t>(observed >> StoreSlot::kGenShift) == gen &&
                (observed & StoreSlot::kAliveBit) != 0u &&
                (observed & StoreSlot::kReadersMask) != 0u) {
                return StatusCode::HandleBusy;
            }
            return StatusCode::InvalidHandle;
        }
        out_payload = std::exchange(slot->payload, nullptr);
        push_free_slot(idx, slot);
        return StatusCode::Ok;
    }

    void drain_all(ReclaimFn reclaim, void* ctx) noexcept {
        assert(reclaim != nullptr);
        for (std::atomic<SlotChunk*>& entry : chunks_) {
            SlotChunk* const chunk = entry.load(std::memory_order_acquire);
            if (chunk == nullptr) {
                continue;
            }
            for (StoreSlot& slot : chunk->slots) {
                const std::uint64_t prev = slot.state.exchange(
                    std::uint64_t{1u} << StoreSlot::kGenShift, std::memory_order_acq_rel);
                if ((prev & StoreSlot::kAliveBit) != 0u) {
                    if (DecodedSlot* p = std::exchange(slot.payload, nullptr); p != nullptr) {
                        reclaim(p, ctx);
                    }
                }
            }
        }
        free_head_.store(kEmptyFreeHead, std::memory_order_release);
        next_virgin_.store(0u, std::memory_order_release);
    }

private:
    struct SlotChunk final {
        std::array<StoreSlot, kChunkSize> slots{};
    };

    [[nodiscard]] static constexpr std::uint16_t compute_tag(
        std::uint32_t idx, std::uint32_t gen) noexcept {
        const std::uint32_t h = (idx * 0x9E37'79B1u) ^ (gen * 0x85EB'CA77u);
        return static_cast<std::uint16_t>(((h >> 16u) ^ h) & 0xFFFFu);
    }

    [[nodiscard]] static constexpr std::uint64_t encode_handle(
        std::uint32_t idx, std::uint32_t gen) noexcept {
        const std::uint16_t tag = compute_tag(idx, gen);
        return static_cast<std::uint64_t>(idx & 0xFFFFu) |
               (static_cast<std::uint64_t>(gen) << 16u) |
               (static_cast<std::uint64_t>(tag) << 48u);
    }

    [[nodiscard]] static constexpr bool decode_handle(
        std::uint64_t bits, std::uint32_t& out_idx, std::uint32_t& out_gen) noexcept {
        if (bits == 0u) [[unlikely]] {
            return false;
        }
        const auto idx = static_cast<std::uint32_t>(bits & 0xFFFFu);
        const auto gen = static_cast<std::uint32_t>((bits >> 16u) & 0xFFFF'FFFFu);
        const auto tag = static_cast<std::uint16_t>((bits >> 48u) & 0xFFFFu);
        if (gen == 0u || tag != compute_tag(idx, gen)) [[unlikely]] {
            return false;
        }
        out_idx = idx;
        out_gen = gen;
        return true;
    }

    [[nodiscard]] StoreSlot* find_slot(std::uint32_t idx) const noexcept {
        const std::uint32_t ci = idx >> kChunkShift;
        if (ci >= kMaxChunks) [[unlikely]] {
            return nullptr;
        }
        SlotChunk* const chunk = chunks_[ci].load(std::memory_order_acquire);
        return (chunk != nullptr) ? &chunk->slots[idx & kChunkMask] : nullptr;
    }

    [[nodiscard]] DRACO_AOT_NOINLINE SlotChunk* ensure_chunk(std::uint32_t ci) noexcept {
        SlotChunk* existing = chunks_[ci].load(std::memory_order_acquire);
        if (existing != nullptr) {
            return existing;
        }
        void* raw = ::operator new(sizeof(SlotChunk), std::align_val_t{alignof(SlotChunk)}, std::nothrow);
        if (raw == nullptr) [[unlikely]] {
            return nullptr;
        }
        SlotChunk* created = std::construct_at(static_cast<SlotChunk*>(raw));
        SlotChunk* expected = nullptr;
        if (chunks_[ci].compare_exchange_strong(
                expected, created, std::memory_order_release, std::memory_order_acquire)) {
            return created;
        }
        std::destroy_at(created);
        ::operator delete(created, sizeof(SlotChunk), std::align_val_t{alignof(SlotChunk)});
        return expected;
    }

    [[nodiscard]] StatusCode acquire_free_slot(std::uint32_t& out_idx, StoreSlot*& out_slot) noexcept {
        std::uint64_t head = free_head_.load(std::memory_order_acquire);
        for (;;) {
            const auto idx = static_cast<std::uint32_t>(head & kFreeIndexMask);
            if (idx == kInvalidSlot) {
                break;
            }
            StoreSlot* const slot = find_slot(idx);
            assert(slot != nullptr);
            const std::uint32_t next_idx = slot->next_free.load(std::memory_order_relaxed);
            const std::uint64_t next_tag = ((head >> kFreeTagShift) + 1ULL) << kFreeTagShift;
            if (free_head_.compare_exchange_weak(
                    head,
                    next_tag | static_cast<std::uint64_t>(next_idx),
                    std::memory_order_acq_rel,
                    std::memory_order_acquire)) [[likely]] {
                out_idx = idx;
                out_slot = slot;
                return StatusCode::Ok;
            }
        }
        std::uint32_t cur = next_virgin_.load(std::memory_order_acquire);
        for (;;) {
            if (cur >= kMaxSlots) [[unlikely]] {
                return StatusCode::HandleTableFull;
            }
            SlotChunk* const chunk = ensure_chunk(cur >> kChunkShift);
            if (chunk == nullptr) [[unlikely]] {
                return StatusCode::OutOfMemory;
            }
            if (next_virgin_.compare_exchange_weak(
                    cur, cur + 1u, std::memory_order_acq_rel, std::memory_order_acquire)) [[likely]] {
                out_idx = cur;
                out_slot = &chunk->slots[cur & kChunkMask];
                return StatusCode::Ok;
            }
        }
    }

    void push_free_slot(std::uint32_t idx, StoreSlot* slot) noexcept {
        std::uint64_t head = free_head_.load(std::memory_order_relaxed);
        for (;;) {
            const auto old_idx = static_cast<std::uint32_t>(head & kFreeIndexMask);
            slot->next_free.store(old_idx, std::memory_order_relaxed);
            const std::uint64_t next_tag = ((head >> kFreeTagShift) + 1ULL) << kFreeTagShift;
            if (free_head_.compare_exchange_weak(
                    head,
                    next_tag | static_cast<std::uint64_t>(idx),
                    std::memory_order_release,
                    std::memory_order_relaxed)) [[likely]] {
                return;
            }
        }
    }

    void move_from(GenerationalSlotTable& other) noexcept {
        free_head_.store(
            other.free_head_.exchange(kEmptyFreeHead, std::memory_order_acq_rel),
            std::memory_order_release);
        next_virgin_.store(
            other.next_virgin_.exchange(0u, std::memory_order_acq_rel),
            std::memory_order_release);
        for (std::size_t i = 0u; i < kMaxChunks; ++i) {
            SlotChunk* c = other.chunks_[i].exchange(nullptr, std::memory_order_acq_rel);
            chunks_[i].store(c, std::memory_order_release);
        }
    }

    void release_chunks() noexcept {
        for (std::atomic<SlotChunk*>& entry : chunks_) {
            if (SlotChunk* c = entry.exchange(nullptr, std::memory_order_acq_rel); c != nullptr) {
                std::destroy_at(c);
                ::operator delete(c, sizeof(SlotChunk), std::align_val_t{alignof(SlotChunk)});
            }
        }
    }

    DRACO_AOT_MSVC_ALIGN_PUSH
    alignas(kCacheLineSize) std::atomic<std::uint64_t> free_head_{kEmptyFreeHead};
    alignas(kCacheLineSize) std::atomic<std::uint32_t> next_virgin_{0u};
    alignas(kCacheLineSize) std::array<std::atomic<SlotChunk*>, kMaxChunks> chunks_{};
    DRACO_AOT_MSVC_ALIGN_POP
};

} // namespace detail

template <SimdPolicy TSimd = NativeSimdPolicy, AllocatorPolicy TAlloc = AlignedHeapAllocator>
class BasicDecoderContext final {
public:
    using simd_policy = TSimd;
    using allocator_policy = TAlloc;

    BasicDecoderContext() noexcept = default;
    explicit BasicDecoderContext(TAlloc alloc) noexcept : alloc_(std::move(alloc)) {}

    BasicDecoderContext(const BasicDecoderContext&) = delete;
    BasicDecoderContext& operator=(const BasicDecoderContext&) = delete;

    BasicDecoderContext(BasicDecoderContext&& other) noexcept
        : slot_(std::exchange(other.slot_, nullptr)),
          alloc_(std::move(other.alloc_)) {}

    BasicDecoderContext& operator=(BasicDecoderContext&& other) noexcept {
        if (this != &other) {
            destroy_slot();
            slot_ = std::exchange(other.slot_, nullptr);
            alloc_ = std::move(other.alloc_);
        }
        return *this;
    }

    ~BasicDecoderContext() noexcept {
        destroy_slot();
    }

    [[nodiscard]] static std::expected<GeometryType, StatusCode> sniff(
        std::span<const std::uint8_t> encoded) noexcept {
        if (encoded.empty()) [[unlikely]] {
            return std::unexpected(StatusCode::CorruptBitstream);
        }
        if (encoded.data() == nullptr) [[unlikely]] {
            return std::unexpected(StatusCode::NullPointer);
        }
        draco::DecoderBuffer buf;
        buf.Init(reinterpret_cast<const char*>(encoded.data()), encoded.size());
        const auto gt = draco::Decoder::GetEncodedGeometryType(&buf);
        if (!gt.ok()) [[unlikely]] {
            return std::unexpected(StatusCode::CorruptBitstream);
        }
        if (gt.value() == draco::TRIANGULAR_MESH) {
            return GeometryType::TriangularMesh;
        }
        if (gt.value() == draco::POINT_CLOUD) {
            return GeometryType::PointCloud;
        }
        return std::unexpected(StatusCode::UnsupportedGeometryType);
    }

    [[nodiscard]] std::expected<GeometryHeader, StatusCode> decode(
        std::span<const std::uint8_t> encoded,
        const DecodeOptions& options = {}) noexcept {
        if (const StatusCode rc = detail::validate_decode_options(options); rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        if (const StatusCode rc = ensure_slot(); rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        if (const StatusCode rc = slot_->decode_in_place(encoded, options); rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return slot_->header();
    }

    [[nodiscard]] std::expected<GeometryHeader, StatusCode> decode_direct(
        std::span<const std::uint8_t> encoded,
        const DirectExtractPlan& plan,
        const DecodeOptions& options = {}) noexcept {
        auto hdr = decode(encoded, options);
        if (!hdr) [[unlikely]] {
            return std::unexpected(hdr.error());
        }
        if (const StatusCode rc = detail::execute_direct_extract_plan(*slot_, plan, TSimd::kEnableSimd);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return *hdr;
    }

    void reset() noexcept {
        if (slot_ != nullptr) {
            slot_->clear();
        }
    }

    [[nodiscard]] bool has_geometry() const noexcept {
        return slot_ != nullptr && slot_->has_geometry();
    }

    [[nodiscard]] std::expected<GeometryHeader, StatusCode> header() const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        return slot_->header();
    }

    [[nodiscard]] std::expected<std::uint32_t, StatusCode> get_attributes(
        std::span<AttributeDesc> dst) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        const draco::PointCloud* const pc = slot_->active_cloud();
        const std::uint32_t count = slot_->header().num_attributes;
        if (dst.size() < static_cast<std::size_t>(count)) [[unlikely]] {
            return std::unexpected(StatusCode::BufferTooSmall);
        }
        if (count > 0u && dst.data() == nullptr) [[unlikely]] {
            return std::unexpected(StatusCode::NullPointer);
        }
        for (std::uint32_t i = 0u; i < count; ++i) {
            dst[i] = detail::build_attribute_desc(*pc, i);
        }
        return count;
    }

    [[nodiscard]] std::expected<std::int32_t, StatusCode> find_attribute(
        AttributeType type, std::uint32_t occurrence = 0u) const noexcept {
        if (!detail::is_valid_attribute_type(type)) [[unlikely]] {
            return std::unexpected(StatusCode::InvalidArgument);
        }
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        const draco::PointCloud* const pc = slot_->active_cloud();
        const std::uint32_t count = slot_->header().num_attributes;
        const draco::GeometryAttribute::Type dt = detail::to_draco_attr(type);
        std::uint32_t seen = 0u;
        for (std::uint32_t i = 0u; i < count; ++i) {
            const draco::PointAttribute* const att = pc->attribute(static_cast<int>(i));
            if (att != nullptr && att->attribute_type() == dt) {
                if (seen == occurrence) {
                    return static_cast<std::int32_t>(i);
                }
                ++seen;
            }
        }
        return std::unexpected(StatusCode::AttributeNotFound);
    }

    [[nodiscard]] std::expected<std::int32_t, StatusCode> find_attribute_by_unique_id(
        std::uint32_t unique_id) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        const draco::PointCloud* const pc = slot_->active_cloud();
        const int id = pc->GetAttributeIdByUniqueId(unique_id);
        if (id < 0) [[unlikely]] {
            return std::unexpected(StatusCode::AttributeNotFound);
        }
        return static_cast<std::int32_t>(id);
    }

    [[nodiscard]] std::expected<AttributeTransformInfo, StatusCode> get_attribute_transform(
        std::int32_t attr_index) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        AttributeTransformInfo info{};
        if (const StatusCode rc =
                detail::query_attribute_transform(*slot_->active_cloud(), attr_index, info);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return info;
    }

    [[nodiscard]] StatusCode extract(
        std::span<const AttributeExtractChannel> channels,
        std::uint32_t vertex_stride,
        std::span<std::uint8_t> dst_bytes) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return StatusCode::NoDecodedGeometry;
        }
        return detail::extract_channels_single_pass(
            *slot_->active_cloud(), channels, vertex_stride, dst_bytes, TSimd::kEnableSimd);
    }

    [[nodiscard]] StatusCode extract_plan(const DirectExtractPlan& plan) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return StatusCode::NoDecodedGeometry;
        }
        return detail::execute_direct_extract_plan(*slot_, plan, TSimd::kEnableSimd);
    }

    [[nodiscard]] std::expected<std::size_t, StatusCode> extract_indices_u32(
        std::span<std::uint32_t> dst) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        const draco::Mesh* const mesh = slot_->active_mesh();
        if (mesh == nullptr) [[unlikely]] {
            return std::unexpected(StatusCode::UnsupportedGeometryType);
        }
        if (const StatusCode rc = detail::extract_mesh_indices_u32(*mesh, dst);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return static_cast<std::size_t>(mesh->num_faces()) * 3u;
    }

    [[nodiscard]] std::expected<std::size_t, StatusCode> extract_indices_u16(
        std::span<std::uint16_t> dst) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        const draco::Mesh* const mesh = slot_->active_mesh();
        if (mesh == nullptr) [[unlikely]] {
            return std::unexpected(StatusCode::UnsupportedGeometryType);
        }
        if (const StatusCode rc = detail::extract_mesh_indices_u16(*mesh, dst, TSimd::kEnableSimd);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return static_cast<std::size_t>(mesh->num_faces()) * 3u;
    }

    [[nodiscard]] std::expected<std::int32_t, StatusCode> get_metadata_int32(
        std::int32_t attr_index, std::string_view key) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        std::int32_t val = 0;
        if (const StatusCode rc =
                detail::query_metadata_int32(*slot_->active_cloud(), attr_index, key, val);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return val;
    }

    [[nodiscard]] std::expected<double, StatusCode> get_metadata_f64(
        std::int32_t attr_index, std::string_view key) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        double val = 0.0;
        if (const StatusCode rc =
                detail::query_metadata_f64(*slot_->active_cloud(), attr_index, key, val);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return val;
    }

    [[nodiscard]] std::expected<std::size_t, StatusCode> get_metadata_string(
        std::int32_t attr_index, std::string_view key, std::span<char> dst) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        std::size_t len = 0u;
        if (const StatusCode rc =
                detail::query_metadata_string(*slot_->active_cloud(), attr_index, key, dst, len);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return len;
    }

    [[nodiscard]] std::expected<std::size_t, StatusCode> get_metadata_i32_array(
        std::int32_t attr_index, std::string_view key, std::span<std::int32_t> dst) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        std::size_t cnt = 0u;
        if (const StatusCode rc =
                detail::query_metadata_i32_array(*slot_->active_cloud(), attr_index, key, dst, cnt);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return cnt;
    }

    [[nodiscard]] std::expected<std::size_t, StatusCode> get_metadata_f64_array(
        std::int32_t attr_index, std::string_view key, std::span<double> dst) const noexcept {
        if (!has_geometry()) [[unlikely]] {
            return std::unexpected(StatusCode::NoDecodedGeometry);
        }
        std::size_t cnt = 0u;
        if (const StatusCode rc =
                detail::query_metadata_f64_array(*slot_->active_cloud(), attr_index, key, dst, cnt);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return cnt;
    }

    [[nodiscard]] detail::DecodedSlot* release_slot_for_store() noexcept {
        return std::exchange(slot_, nullptr);
    }

private:
    [[nodiscard]] StatusCode ensure_slot() noexcept {
        if (slot_ != nullptr) [[likely]] {
            return StatusCode::Ok;
        }
        void* raw = alloc_.allocate(sizeof(detail::DecodedSlot), alignof(detail::DecodedSlot));
        if (raw == nullptr) [[unlikely]] {
            return StatusCode::OutOfMemory;
        }
        if (!detail::is_ptr_aligned(raw, alignof(detail::DecodedSlot))) [[unlikely]] {
            alloc_.deallocate(raw, sizeof(detail::DecodedSlot), alignof(detail::DecodedSlot));
            return StatusCode::StrideMisaligned;
        }
        slot_ = std::construct_at(static_cast<detail::DecodedSlot*>(raw));
        return StatusCode::Ok;
    }

    void destroy_slot() noexcept {
        if (slot_ != nullptr) {
            std::destroy_at(slot_);
            alloc_.deallocate(slot_, sizeof(detail::DecodedSlot), alignof(detail::DecodedSlot));
            slot_ = nullptr;
        }
    }

    detail::DecodedSlot* slot_{nullptr};
    DRACO_AOT_NO_UNIQUE_ADDRESS TAlloc alloc_{};
};

class EncoderContext final {
public:
    EncoderContext() noexcept = default;
    EncoderContext(const EncoderContext&) = delete;
    EncoderContext& operator=(const EncoderContext&) = delete;
    EncoderContext(EncoderContext&&) noexcept = default;
    EncoderContext& operator=(EncoderContext&&) noexcept = default;
    ~EncoderContext() noexcept = default;

    [[nodiscard]] std::expected<EncodeStats, StatusCode> encode(
        GeometryType geometry_type,
        std::uint32_t num_points,
        std::span<const AttributeInput> attributes,
        const IndexBufferInput* indices_opt,
        const EncodeOptions& options = {}) noexcept {
        if (const StatusCode rc = detail::validate_encode_inputs(
                geometry_type, num_points, attributes, indices_opt, options);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        EncodeStats stats{};
        if (const StatusCode rc = detail::encode_draco_buffer(
                geometry_type, num_points, attributes, indices_opt, options, buffer_, stats);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return stats;
    }

    [[nodiscard]] std::expected<EncodeStats, StatusCode> encode_into(
        GeometryType geometry_type,
        std::uint32_t num_points,
        std::span<const AttributeInput> attributes,
        const IndexBufferInput* indices_opt,
        std::span<std::uint8_t> dst,
        const EncodeOptions& options = {}) noexcept {
        auto stats = encode(geometry_type, num_points, attributes, indices_opt, options);
        if (!stats) [[unlikely]] {
            return std::unexpected(stats.error());
        }
        if (dst.size() < buffer_.size()) [[unlikely]] {
            return std::unexpected(StatusCode::BufferTooSmall);
        }
        if (buffer_.size() != 0u) {
            if (dst.data() == nullptr) [[unlikely]] {
                return std::unexpected(StatusCode::NullPointer);
            }
            std::memcpy(dst.data(), buffer_.data(), buffer_.size());
        }
        return *stats;
    }

    [[nodiscard]] ByteSpanView encoded_view() const noexcept {
        return ByteSpanView{
            reinterpret_cast<const std::uint8_t*>(buffer_.data()),
            buffer_.size()};
    }

    void reset() noexcept {
        buffer_.Clear();
    }

private:
    draco::EncoderBuffer buffer_{};
};

struct StoredGeometryResult final {
    GeometryHandle handle{};
    GeometryHeader header{};
};

template <SimdPolicy TSimd = NativeSimdPolicy, AllocatorPolicy TAlloc = AlignedHeapAllocator>
class BasicGeometryStore final {
public:
    using simd_policy = TSimd;
    using allocator_policy = TAlloc;

    static constexpr std::uint64_t kMaxHandles = detail::GenerationalSlotTable::kMaxSlots;

    BasicGeometryStore() noexcept = default;
    explicit BasicGeometryStore(TAlloc alloc) noexcept : alloc_(std::move(alloc)) {}

    BasicGeometryStore(const BasicGeometryStore&) = delete;
    BasicGeometryStore& operator=(const BasicGeometryStore&) = delete;

    BasicGeometryStore(BasicGeometryStore&& other) noexcept
        : table_(std::move(other.table_)),
          alloc_(std::move(other.alloc_)) {}

    BasicGeometryStore& operator=(BasicGeometryStore&& other) noexcept {
        if (this != &other) {
            table_.drain_all(&reclaim_thunk, this);
            table_ = std::move(other.table_);
            alloc_ = std::move(other.alloc_);
        }
        return *this;
    }

    ~BasicGeometryStore() noexcept {
        table_.drain_all(&reclaim_thunk, this);
    }

    [[nodiscard]] static constexpr AbiInfo abi_info() noexcept {
        AbiInfo info{};
        info.abi_version = kAbiVersion;
        info.struct_size = static_cast<std::uint32_t>(sizeof(AbiInfo));
        info.simd_flags = TSimd::kSimdFlags;
        info.feature_flags =
            kFeatureOneShotDecode | kFeatureSinglePassInterleave | kFeatureGpuPackedFormats |
            kFeatureQuantizationTransforms | kFeatureMetadata | kFeatureExpertEncoder |
            kFeatureGenerationalStore;
        info.cacheline_bytes = kCacheLineSize;
        info.max_store_handles = kMaxHandles;
        return info;
    }

    [[nodiscard]] std::expected<StoredGeometryResult, StatusCode> decode(
        std::span<const std::uint8_t> encoded,
        const DecodeOptions& options = {}) noexcept {
        if (const StatusCode rc = detail::validate_decode_options(options); rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        void* raw = alloc_.allocate(sizeof(detail::DecodedSlot), alignof(detail::DecodedSlot));
        if (raw == nullptr) [[unlikely]] {
            return std::unexpected(StatusCode::OutOfMemory);
        }
        if (!detail::is_ptr_aligned(raw, alignof(detail::DecodedSlot))) [[unlikely]] {
            alloc_.deallocate(raw, sizeof(detail::DecodedSlot), alignof(detail::DecodedSlot));
            return std::unexpected(StatusCode::StrideMisaligned);
        }
        auto* slot = std::construct_at(static_cast<detail::DecodedSlot*>(raw));
        if (const StatusCode rc = slot->decode_in_place(encoded, options); rc != StatusCode::Ok) [[unlikely]] {
            destroy_slot(slot);
            return std::unexpected(rc);
        }
        const GeometryHeader hdr = slot->header();
        auto bits = table_.insert(slot);
        if (!bits) [[unlikely]] {
            destroy_slot(slot);
            return std::unexpected(bits.error());
        }
        return StoredGeometryResult{GeometryHandle{*bits}, hdr};
    }

    [[nodiscard]] std::expected<GeometryHeader, StatusCode> header(GeometryHandle h) const noexcept {
        auto lease = table_.acquire_read(h.bits);
        if (!lease) [[unlikely]] {
            return std::unexpected(lease.error());
        }
        return lease->get()->header();
    }

    [[nodiscard]] std::expected<std::uint32_t, StatusCode> get_attributes(
        GeometryHandle h, std::span<AttributeDesc> dst) const noexcept {
        auto lease = table_.acquire_read(h.bits);
        if (!lease) [[unlikely]] {
            return std::unexpected(lease.error());
        }
        const detail::DecodedSlot* const slot = lease->get();
        const std::uint32_t count = slot->header().num_attributes;
        if (dst.size() < static_cast<std::size_t>(count)) [[unlikely]] {
            return std::unexpected(StatusCode::BufferTooSmall);
        }
        if (count > 0u && dst.data() == nullptr) [[unlikely]] {
            return std::unexpected(StatusCode::NullPointer);
        }
        const draco::PointCloud* const pc = slot->active_cloud();
        for (std::uint32_t i = 0u; i < count; ++i) {
            dst[i] = detail::build_attribute_desc(*pc, i);
        }
        return count;
    }

    [[nodiscard]] std::expected<AttributeTransformInfo, StatusCode> get_attribute_transform(
        GeometryHandle h, std::int32_t attr_index) const noexcept {
        auto lease = table_.acquire_read(h.bits);
        if (!lease) [[unlikely]] {
            return std::unexpected(lease.error());
        }
        AttributeTransformInfo info{};
        if (const StatusCode rc =
                detail::query_attribute_transform(*lease->get()->active_cloud(), attr_index, info);
            rc != StatusCode::Ok) [[unlikely]] {
            return std::unexpected(rc);
        }
        return info;
    }

    [[nodiscard]] StatusCode extract_plan(
        GeometryHandle h, const DirectExtractPlan& plan) const noexcept {
        auto lease = table_.acquire_read(h.bits);
        if (!lease) [[unlikely]] {
            return lease.error();
        }
        return detail::execute_direct_extract_plan(*lease->get(), plan, TSimd::kEnableSimd);
    }

    [[nodiscard]] StatusCode destroy(GeometryHandle h) noexcept {
        detail::DecodedSlot* slot = nullptr;
        if (const StatusCode rc = table_.remove(h.bits, slot); rc != StatusCode::Ok) [[unlikely]] {
            return rc;
        }
        if (slot != nullptr) [[likely]] {
            destroy_slot(slot);
        }
        return StatusCode::Ok;
    }

private:
    void destroy_slot(detail::DecodedSlot* slot) noexcept {
        std::destroy_at(slot);
        alloc_.deallocate(slot, sizeof(detail::DecodedSlot), alignof(detail::DecodedSlot));
    }

    static void reclaim_thunk(detail::DecodedSlot* slot, void* ctx) noexcept {
        static_cast<BasicGeometryStore*>(ctx)->destroy_slot(slot);
    }

    detail::GenerationalSlotTable table_{};
    DRACO_AOT_NO_UNIQUE_ADDRESS TAlloc alloc_{};
};

using DecoderContext = BasicDecoderContext<NativeSimdPolicy, AlignedHeapAllocator>;
using GeometryStore = BasicGeometryStore<NativeSimdPolicy, AlignedHeapAllocator>;
using HostAllocDecoderContext = BasicDecoderContext<NativeSimdPolicy, HostCallbackAllocator>;
using HostAllocGeometryStore = BasicGeometryStore<NativeSimdPolicy, HostCallbackAllocator>;

struct DecoderHandle final {
    DecoderContext impl{};
};

struct EncoderHandle final {
    EncoderContext impl{};
};

struct StoreHandle final {
    GeometryStore impl{};
};

template <class TStore = GeometryStore>
class [[nodiscard]] ScopedStoredGeometry final {
public:
    ScopedStoredGeometry() noexcept = default;
    ScopedStoredGeometry(TStore& store, GeometryHandle handle) noexcept
        : store_(&store), handle_(handle) {}

    ScopedStoredGeometry(const ScopedStoredGeometry&) = delete;
    ScopedStoredGeometry& operator=(const ScopedStoredGeometry&) = delete;

    ScopedStoredGeometry(ScopedStoredGeometry&& other) noexcept
        : store_(std::exchange(other.store_, nullptr)),
          handle_(std::exchange(other.handle_, GeometryHandle{})) {}

    ScopedStoredGeometry& operator=(ScopedStoredGeometry&& other) noexcept {
        if (this != &other) {
            reset();
            store_ = std::exchange(other.store_, nullptr);
            handle_ = std::exchange(other.handle_, GeometryHandle{});
        }
        return *this;
    }

    ~ScopedStoredGeometry() noexcept {
        reset();
    }

    void reset() noexcept {
        if (store_ != nullptr && handle_.is_valid()) {
            [[maybe_unused]] const StatusCode rc = store_->destroy(handle_);
            assert(rc == StatusCode::Ok);
        }
        store_ = nullptr;
        handle_ = GeometryHandle{};
    }

    [[nodiscard]] GeometryHandle release() noexcept {
        store_ = nullptr;
        return std::exchange(handle_, GeometryHandle{});
    }

    [[nodiscard]] GeometryHandle get() const noexcept { return handle_; }
    [[nodiscard]] explicit operator bool() const noexcept { return store_ != nullptr && handle_.is_valid(); }

private:
    TStore* store_{nullptr};
    GeometryHandle handle_{};
};

[[nodiscard]] DRACO_AOT_NOINLINE inline std::string_view status_message(StatusCode code) noexcept {
    switch (code) {
        case StatusCode::Ok: return "Ok";
        case StatusCode::InvalidArgument: return "Invalid argument";
        case StatusCode::NullPointer: return "Null pointer";
        case StatusCode::InvalidHandle: return "Invalid or expired handle";
        case StatusCode::HandleBusy: return "Handle pinned by active reader";
        case StatusCode::HandleTableFull: return "Handle table full";
        case StatusCode::NoDecodedGeometry: return "Decoder context holds no geometry";
        case StatusCode::BufferTooSmall: return "Buffer too small";
        case StatusCode::OutOfMemory: return "Out of memory";
        case StatusCode::CorruptBitstream: return "Corrupt Draco bitstream";
        case StatusCode::UnsupportedGeometryType: return "Unsupported geometry type";
        case StatusCode::UnsupportedDataType: return "Unsupported data type";
        case StatusCode::UnsupportedOutputFormat: return "Unsupported output format";
        case StatusCode::AttributeNotFound: return "Attribute not found";
        case StatusCode::MetadataNotFound: return "Metadata entry not found";
        case StatusCode::TransformNotFound: return "Attribute transform not found";
        case StatusCode::IndexOverflow16: return "Index exceeds uint16 range";
        case StatusCode::StrideMisaligned: return "Stride or alignment invalid";
        case StatusCode::SizeOverflow: return "Arithmetic size overflow";
        case StatusCode::EncodeFailed: return "Draco encode failed";
        case StatusCode::DecodeFailed: return "Draco decode failed";
        case StatusCode::FaceIndexOutOfBounds: return "Face index out of bounds";
        case StatusCode::OverlappingLayout: return "Overlapping extract layout";
        default: return "Unknown status";
    }
}

extern "C" {

using FnGetAbiInfo = std::int32_t (*)(AbiInfo*) noexcept;
using FnStatusMessage = std::int32_t (*)(std::int32_t, const char**, std::size_t*) noexcept;
using FnSniff = std::int32_t (*)(const std::uint8_t*, std::size_t, GeometryType*) noexcept;
using FnDecoderCreate = std::int32_t (*)(DecoderHandle**) noexcept;
using FnDecoderDestroy = std::int32_t (*)(DecoderHandle*) noexcept;
using FnDecoderReset = std::int32_t (*)(DecoderHandle*) noexcept;
using FnDecoderDecode = std::int32_t (*)(
    DecoderHandle*, const std::uint8_t*, std::size_t, const DecodeOptions*, GeometryHeader*) noexcept;
using FnDecoderDecodeDirect = std::int32_t (*)(
    DecoderHandle*, const std::uint8_t*, std::size_t, const DecodeOptions*, const DirectExtractPlan*, GeometryHeader*) noexcept;
using FnDecoderGetAttributes = std::int32_t (*)(
    DecoderHandle*, AttributeDesc*, std::uint32_t, std::uint32_t*) noexcept;
using FnDecoderFindAttribute = std::int32_t (*)(
    DecoderHandle*, AttributeType, std::uint32_t, std::int32_t*) noexcept;
using FnDecoderFindAttributeByUid = std::int32_t (*)(
    DecoderHandle*, std::uint32_t, std::int32_t*) noexcept;
using FnDecoderGetTransform = std::int32_t (*)(
    DecoderHandle*, std::int32_t, AttributeTransformInfo*) noexcept;
using FnDecoderExtractPlan = std::int32_t (*)(
    DecoderHandle*, const DirectExtractPlan*) noexcept;
using FnDecoderMetadataI32 = std::int32_t (*)(
    DecoderHandle*, std::int32_t, const char*, std::size_t, std::int32_t*) noexcept;
using FnDecoderMetadataF64 = std::int32_t (*)(
    DecoderHandle*, std::int32_t, const char*, std::size_t, double*) noexcept;
using FnDecoderMetadataStr = std::int32_t (*)(
    DecoderHandle*, std::int32_t, const char*, std::size_t, char*, std::size_t, std::size_t*) noexcept;
using FnDecoderMetadataI32Arr = std::int32_t (*)(
    DecoderHandle*, std::int32_t, const char*, std::size_t, std::int32_t*, std::size_t, std::size_t*) noexcept;
using FnDecoderMetadataF64Arr = std::int32_t (*)(
    DecoderHandle*, std::int32_t, const char*, std::size_t, double*, std::size_t, std::size_t*) noexcept;
using FnEncoderCreate = std::int32_t (*)(EncoderHandle**) noexcept;
using FnEncoderDestroy = std::int32_t (*)(EncoderHandle*) noexcept;
using FnEncoderEncode = std::int32_t (*)(
    EncoderHandle*, GeometryType, std::uint32_t, const AttributeInput*, std::uint32_t,
    const IndexBufferInput*, const EncodeOptions*, ByteSpanView*, EncodeStats*) noexcept;
using FnEncoderEncodeInto = std::int32_t (*)(
    EncoderHandle*, GeometryType, std::uint32_t, const AttributeInput*, std::uint32_t,
    const IndexBufferInput*, const EncodeOptions*, std::uint8_t*, std::size_t, EncodeStats*) noexcept;
using FnStoreCreate = std::int32_t (*)(StoreHandle**) noexcept;
using FnStoreDestroy = std::int32_t (*)(StoreHandle*) noexcept;
using FnStoreDecode = std::int32_t (*)(
    StoreHandle*, const std::uint8_t*, std::size_t, const DecodeOptions*, std::uint64_t*, GeometryHeader*) noexcept;
using FnStoreGetAttributes = std::int32_t (*)(
    StoreHandle*, std::uint64_t, AttributeDesc*, std::uint32_t, std::uint32_t*) noexcept;
using FnStoreGetTransform = std::int32_t (*)(
    StoreHandle*, std::uint64_t, std::int32_t, AttributeTransformInfo*) noexcept;
using FnStoreExtractPlan = std::int32_t (*)(
    StoreHandle*, std::uint64_t, const DirectExtractPlan*) noexcept;
using FnStoreReleaseGeometry = std::int32_t (*)(StoreHandle*, std::uint64_t) noexcept;

}

struct AbiVTable final {
    std::uint32_t abi_version{kAbiVersion};
    std::uint32_t struct_size{static_cast<std::uint32_t>(sizeof(AbiVTable))};
    FnGetAbiInfo get_abi_info{nullptr};
    FnStatusMessage status_message{nullptr};
    FnSniff sniff{nullptr};
    FnDecoderCreate decoder_create{nullptr};
    FnDecoderDestroy decoder_destroy{nullptr};
    FnDecoderReset decoder_reset{nullptr};
    FnDecoderDecode decoder_decode{nullptr};
    FnDecoderDecodeDirect decoder_decode_direct{nullptr};
    FnDecoderGetAttributes decoder_get_attributes{nullptr};
    FnDecoderFindAttribute decoder_find_attribute{nullptr};
    FnDecoderFindAttributeByUid decoder_find_attribute_by_uid{nullptr};
    FnDecoderGetTransform decoder_get_transform{nullptr};
    FnDecoderExtractPlan decoder_extract_plan{nullptr};
    FnDecoderMetadataI32 decoder_metadata_i32{nullptr};
    FnDecoderMetadataF64 decoder_metadata_f64{nullptr};
    FnDecoderMetadataStr decoder_metadata_str{nullptr};
    FnDecoderMetadataI32Arr decoder_metadata_i32_arr{nullptr};
    FnDecoderMetadataF64Arr decoder_metadata_f64_arr{nullptr};
    FnEncoderCreate encoder_create{nullptr};
    FnEncoderDestroy encoder_destroy{nullptr};
    FnEncoderEncode encoder_encode{nullptr};
    FnEncoderEncodeInto encoder_encode_into{nullptr};
    FnStoreCreate store_create{nullptr};
    FnStoreDestroy store_destroy{nullptr};
    FnStoreDecode store_decode{nullptr};
    FnStoreGetAttributes store_get_attributes{nullptr};
    FnStoreGetTransform store_get_transform{nullptr};
    FnStoreExtractPlan store_extract_plan{nullptr};
    FnStoreReleaseGeometry store_release_geometry{nullptr};
};

static_assert(std::is_standard_layout_v<AbiVTable> && std::is_trivially_copyable_v<AbiVTable>);
static_assert(sizeof(AbiVTable) == 8u + 29u * sizeof(void*));

} // namespace draco_aot

extern "C" {

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_get_abi_info(draco_aot::AbiInfo* out_info) noexcept {
    if (out_info == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    *out_info = draco_aot::GeometryStore::abi_info();
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_status_message(
    std::int32_t code, const char** out_utf8, std::size_t* out_len) noexcept {
    if (out_utf8 == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    const std::string_view sv = draco_aot::status_message(static_cast<draco_aot::StatusCode>(code));
    *out_utf8 = sv.data();
    if (out_len != nullptr) {
        *out_len = sv.size();
    }
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_sniff(
    const std::uint8_t* data, std::size_t size, draco_aot::GeometryType* out_type) noexcept {
    if (out_type == nullptr || (data == nullptr && size != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = draco_aot::DecoderContext::sniff(std::span<const std::uint8_t>{data, size});
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_type = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_create(draco_aot::DecoderHandle** out_decoder) noexcept {
    if (out_decoder == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    *out_decoder = nullptr;
    void* raw = ::operator new(sizeof(draco_aot::DecoderHandle),
                               std::align_val_t{alignof(draco_aot::DecoderHandle)},
                               std::nothrow);
    if (raw == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::OutOfMemory);
    }
    *out_decoder = std::construct_at(static_cast<draco_aot::DecoderHandle*>(raw));
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_destroy(draco_aot::DecoderHandle* decoder) noexcept {
    if (decoder == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::Ok);
    }
    std::destroy_at(decoder);
    ::operator delete(decoder,
                      sizeof(draco_aot::DecoderHandle),
                      std::align_val_t{alignof(draco_aot::DecoderHandle)});
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_reset(draco_aot::DecoderHandle* decoder) noexcept {
    if (decoder == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    decoder->impl.reset();
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_decode(
    draco_aot::DecoderHandle* decoder,
    const std::uint8_t* data,
    std::size_t size,
    const draco_aot::DecodeOptions* opts_opt,
    draco_aot::GeometryHeader* out_header) noexcept {
    if (decoder == nullptr || (data == nullptr && size != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    const draco_aot::DecodeOptions opts =
        (opts_opt != nullptr) ? *opts_opt : draco_aot::DecodeOptions{};
    auto res = decoder->impl.decode(std::span<const std::uint8_t>{data, size}, opts);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    if (out_header != nullptr) {
        *out_header = *res;
    }
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_decode_direct(
    draco_aot::DecoderHandle* decoder,
    const std::uint8_t* data,
    std::size_t size,
    const draco_aot::DecodeOptions* opts_opt,
    const draco_aot::DirectExtractPlan* plan,
    draco_aot::GeometryHeader* out_header) noexcept {
    if (decoder == nullptr || plan == nullptr || (data == nullptr && size != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    const draco_aot::DecodeOptions opts =
        (opts_opt != nullptr) ? *opts_opt : draco_aot::DecodeOptions{};
    auto res = decoder->impl.decode_direct(std::span<const std::uint8_t>{data, size}, *plan, opts);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    if (out_header != nullptr) {
        *out_header = *res;
    }
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_get_attributes(
    draco_aot::DecoderHandle* decoder,
    draco_aot::AttributeDesc* out_descs,
    std::uint32_t capacity,
    std::uint32_t* out_written) noexcept {
    if (decoder == nullptr || (out_descs == nullptr && capacity != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.get_attributes(
        std::span<draco_aot::AttributeDesc>{out_descs, static_cast<std::size_t>(capacity)});
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    if (out_written != nullptr) {
        *out_written = *res;
    }
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_find_attribute(
    draco_aot::DecoderHandle* decoder,
    draco_aot::AttributeType type,
    std::uint32_t occurrence,
    std::int32_t* out_index) noexcept {
    if (decoder == nullptr || out_index == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.find_attribute(type, occurrence);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_index = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_find_attribute_by_uid(
    draco_aot::DecoderHandle* decoder,
    std::uint32_t unique_id,
    std::int32_t* out_index) noexcept {
    if (decoder == nullptr || out_index == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.find_attribute_by_unique_id(unique_id);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_index = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_get_transform(
    draco_aot::DecoderHandle* decoder,
    std::int32_t attr_index,
    draco_aot::AttributeTransformInfo* out_info) noexcept {
    if (decoder == nullptr || out_info == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.get_attribute_transform(attr_index);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_info = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_extract_plan(
    draco_aot::DecoderHandle* decoder,
    const draco_aot::DirectExtractPlan* plan) noexcept {
    if (decoder == nullptr || plan == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    return std::to_underlying(decoder->impl.extract_plan(*plan));
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_metadata_i32(
    draco_aot::DecoderHandle* decoder,
    std::int32_t attr_index,
    const char* key_utf8,
    std::size_t key_len,
    std::int32_t* out_val) noexcept {
    if (decoder == nullptr || key_utf8 == nullptr || out_val == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.get_metadata_int32(attr_index, std::string_view{key_utf8, key_len});
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_val = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_metadata_f64(
    draco_aot::DecoderHandle* decoder,
    std::int32_t attr_index,
    const char* key_utf8,
    std::size_t key_len,
    double* out_val) noexcept {
    if (decoder == nullptr || key_utf8 == nullptr || out_val == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.get_metadata_f64(attr_index, std::string_view{key_utf8, key_len});
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_val = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_metadata_str(
    draco_aot::DecoderHandle* decoder,
    std::int32_t attr_index,
    const char* key_utf8,
    std::size_t key_len,
    char* dst,
    std::size_t dst_cap,
    std::size_t* out_len) noexcept {
    if (decoder == nullptr || key_utf8 == nullptr || out_len == nullptr ||
        (dst == nullptr && dst_cap != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.get_metadata_string(
        attr_index, std::string_view{key_utf8, key_len}, std::span<char>{dst, dst_cap});
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_len = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_metadata_i32_arr(
    draco_aot::DecoderHandle* decoder,
    std::int32_t attr_index,
    const char* key_utf8,
    std::size_t key_len,
    std::int32_t* dst,
    std::size_t dst_cap,
    std::size_t* out_count) noexcept {
    if (decoder == nullptr || key_utf8 == nullptr || out_count == nullptr ||
        (dst == nullptr && dst_cap != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.get_metadata_i32_array(
        attr_index, std::string_view{key_utf8, key_len}, std::span<std::int32_t>{dst, dst_cap});
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_count = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_decoder_metadata_f64_arr(
    draco_aot::DecoderHandle* decoder,
    std::int32_t attr_index,
    const char* key_utf8,
    std::size_t key_len,
    double* dst,
    std::size_t dst_cap,
    std::size_t* out_count) noexcept {
    if (decoder == nullptr || key_utf8 == nullptr || out_count == nullptr ||
        (dst == nullptr && dst_cap != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = decoder->impl.get_metadata_f64_array(
        attr_index, std::string_view{key_utf8, key_len}, std::span<double>{dst, dst_cap});
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_count = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_encoder_create(draco_aot::EncoderHandle** out_encoder) noexcept {
    if (out_encoder == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    *out_encoder = nullptr;
    void* raw = ::operator new(sizeof(draco_aot::EncoderHandle),
                               std::align_val_t{alignof(draco_aot::EncoderHandle)},
                               std::nothrow);
    if (raw == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::OutOfMemory);
    }
    *out_encoder = std::construct_at(static_cast<draco_aot::EncoderHandle*>(raw));
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_encoder_destroy(draco_aot::EncoderHandle* encoder) noexcept {
    if (encoder == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::Ok);
    }
    std::destroy_at(encoder);
    ::operator delete(encoder,
                      sizeof(draco_aot::EncoderHandle),
                      std::align_val_t{alignof(draco_aot::EncoderHandle)});
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_encoder_encode(
    draco_aot::EncoderHandle* encoder,
    draco_aot::GeometryType geometry_type,
    std::uint32_t num_points,
    const draco_aot::AttributeInput* attributes,
    std::uint32_t attribute_count,
    const draco_aot::IndexBufferInput* indices_opt,
    const draco_aot::EncodeOptions* opts_opt,
    draco_aot::ByteSpanView* out_slice,
    draco_aot::EncodeStats* out_stats) noexcept {
    if (encoder == nullptr || out_slice == nullptr ||
        (attributes == nullptr && attribute_count != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    *out_slice = draco_aot::ByteSpanView{};
    const draco_aot::EncodeOptions opts =
        (opts_opt != nullptr) ? *opts_opt : draco_aot::EncodeOptions{};
    auto res = encoder->impl.encode(
        geometry_type,
        num_points,
        std::span<const draco_aot::AttributeInput>{attributes, static_cast<std::size_t>(attribute_count)},
        indices_opt,
        opts);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_slice = encoder->impl.encoded_view();
    if (out_stats != nullptr) {
        *out_stats = *res;
    }
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_encoder_encode_into(
    draco_aot::EncoderHandle* encoder,
    draco_aot::GeometryType geometry_type,
    std::uint32_t num_points,
    const draco_aot::AttributeInput* attributes,
    std::uint32_t attribute_count,
    const draco_aot::IndexBufferInput* indices_opt,
    const draco_aot::EncodeOptions* opts_opt,
    std::uint8_t* dst,
    std::size_t dst_cap,
    draco_aot::EncodeStats* out_stats) noexcept {
    if (encoder == nullptr ||
        (attributes == nullptr && attribute_count != 0u) ||
        (dst == nullptr && dst_cap != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    const draco_aot::EncodeOptions opts =
        (opts_opt != nullptr) ? *opts_opt : draco_aot::EncodeOptions{};
    auto res = encoder->impl.encode_into(
        geometry_type,
        num_points,
        std::span<const draco_aot::AttributeInput>{attributes, static_cast<std::size_t>(attribute_count)},
        indices_opt,
        std::span<std::uint8_t>{dst, dst_cap},
        opts);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    if (out_stats != nullptr) {
        *out_stats = *res;
    }
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_store_create(draco_aot::StoreHandle** out_store) noexcept {
    if (out_store == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    *out_store = nullptr;
    void* raw = ::operator new(sizeof(draco_aot::StoreHandle),
                               std::align_val_t{alignof(draco_aot::StoreHandle)},
                               std::nothrow);
    if (raw == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::OutOfMemory);
    }
    *out_store = std::construct_at(static_cast<draco_aot::StoreHandle*>(raw));
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_store_destroy(draco_aot::StoreHandle* store) noexcept {
    if (store == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::Ok);
    }
    std::destroy_at(store);
    ::operator delete(store,
                      sizeof(draco_aot::StoreHandle),
                      std::align_val_t{alignof(draco_aot::StoreHandle)});
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_store_decode(
    draco_aot::StoreHandle* store,
    const std::uint8_t* data,
    std::size_t size,
    const draco_aot::DecodeOptions* opts_opt,
    std::uint64_t* out_handle,
    draco_aot::GeometryHeader* out_header) noexcept {
    if (store == nullptr || out_handle == nullptr || (data == nullptr && size != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    *out_handle = 0u;
    const draco_aot::DecodeOptions opts =
        (opts_opt != nullptr) ? *opts_opt : draco_aot::DecodeOptions{};
    auto res = store->impl.decode(std::span<const std::uint8_t>{data, size}, opts);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_handle = res->handle.bits;
    if (out_header != nullptr) {
        *out_header = res->header;
    }
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_store_get_attributes(
    draco_aot::StoreHandle* store,
    std::uint64_t handle_bits,
    draco_aot::AttributeDesc* out_descs,
    std::uint32_t capacity,
    std::uint32_t* out_written) noexcept {
    if (store == nullptr || (out_descs == nullptr && capacity != 0u)) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = store->impl.get_attributes(
        draco_aot::GeometryHandle{handle_bits},
        std::span<draco_aot::AttributeDesc>{out_descs, static_cast<std::size_t>(capacity)});
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    if (out_written != nullptr) {
        *out_written = *res;
    }
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_store_get_transform(
    draco_aot::StoreHandle* store,
    std::uint64_t handle_bits,
    std::int32_t attr_index,
    draco_aot::AttributeTransformInfo* out_info) noexcept {
    if (store == nullptr || out_info == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    auto res = store->impl.get_attribute_transform(draco_aot::GeometryHandle{handle_bits}, attr_index);
    if (!res) [[unlikely]] {
        return std::to_underlying(res.error());
    }
    *out_info = *res;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_store_extract_plan(
    draco_aot::StoreHandle* store,
    std::uint64_t handle_bits,
    const draco_aot::DirectExtractPlan* plan) noexcept {
    if (store == nullptr || plan == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    return std::to_underlying(
        store->impl.extract_plan(draco_aot::GeometryHandle{handle_bits}, *plan));
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_store_release_geometry(
    draco_aot::StoreHandle* store, std::uint64_t handle_bits) noexcept {
    if (store == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    return std::to_underlying(store->impl.destroy(draco_aot::GeometryHandle{handle_bits}));
}

DRACO_AOT_C_API_EXPORT DRACO_AOT_C_API_LINKAGE std::int32_t
draco_aot_get_vtable(draco_aot::AbiVTable* out_vtable) noexcept {
    if (out_vtable == nullptr) [[unlikely]] {
        return std::to_underlying(draco_aot::StatusCode::NullPointer);
    }
    draco_aot::AbiVTable vt{};
    vt.abi_version = draco_aot::kAbiVersion;
    vt.struct_size = static_cast<std::uint32_t>(sizeof(draco_aot::AbiVTable));
    vt.get_abi_info = &draco_aot_get_abi_info;
    vt.status_message = &draco_aot_status_message;
    vt.sniff = &draco_aot_sniff;
    vt.decoder_create = &draco_aot_decoder_create;
    vt.decoder_destroy = &draco_aot_decoder_destroy;
    vt.decoder_reset = &draco_aot_decoder_reset;
    vt.decoder_decode = &draco_aot_decoder_decode;
    vt.decoder_decode_direct = &draco_aot_decoder_decode_direct;
    vt.decoder_get_attributes = &draco_aot_decoder_get_attributes;
    vt.decoder_find_attribute = &draco_aot_decoder_find_attribute;
    vt.decoder_find_attribute_by_uid = &draco_aot_decoder_find_attribute_by_uid;
    vt.decoder_get_transform = &draco_aot_decoder_get_transform;
    vt.decoder_extract_plan = &draco_aot_decoder_extract_plan;
    vt.decoder_metadata_i32 = &draco_aot_decoder_metadata_i32;
    vt.decoder_metadata_f64 = &draco_aot_decoder_metadata_f64;
    vt.decoder_metadata_str = &draco_aot_decoder_metadata_str;
    vt.decoder_metadata_i32_arr = &draco_aot_decoder_metadata_i32_arr;
    vt.decoder_metadata_f64_arr = &draco_aot_decoder_metadata_f64_arr;
    vt.encoder_create = &draco_aot_encoder_create;
    vt.encoder_destroy = &draco_aot_encoder_destroy;
    vt.encoder_encode = &draco_aot_encoder_encode;
    vt.encoder_encode_into = &draco_aot_encoder_encode_into;
    vt.store_create = &draco_aot_store_create;
    vt.store_destroy = &draco_aot_store_destroy;
    vt.store_decode = &draco_aot_store_decode;
    vt.store_get_attributes = &draco_aot_store_get_attributes;
    vt.store_get_transform = &draco_aot_store_get_transform;
    vt.store_extract_plan = &draco_aot_store_extract_plan;
    vt.store_release_geometry = &draco_aot_store_release_geometry;
    *out_vtable = vt;
    return std::to_underlying(draco_aot::StatusCode::Ok);
}

}

#undef DRACO_AOT_ALWAYS_INLINE
#undef DRACO_AOT_NOINLINE
#undef DRACO_AOT_NO_UNIQUE_ADDRESS
#undef DRACO_AOT_MSVC_ALIGN_PUSH
#undef DRACO_AOT_MSVC_ALIGN_POP
#undef DRACO_AOT_C_API_EXPORT
#undef DRACO_AOT_C_API_LINKAGE
#undef DRACO_AOT_HAS_AVX2
#undef DRACO_AOT_HAS_F16C
#undef DRACO_AOT_HAS_SSE41
#undef DRACO_AOT_HAS_NEON
#undef DRACO_AOT_HAS_NEON_FP16
#undef DRACO_AOT_PREFETCH_R
