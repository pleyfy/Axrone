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

