using System.Runtime.InteropServices;

namespace Axrone.AssetGltf.Codecs;

/// <summary>Status codes returned by the <c>draco_aot</c> C ABI (mirrors <c>StatusCode</c> in draco_aot.h).</summary>
internal enum DracoAotStatusCode : int
{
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
}

/// <summary>Decoded geometry kind (mirrors <c>GeometryType</c>).</summary>
internal enum DracoAotGeometryType : uint
{
    Invalid = 0,
    PointCloud = 1,
    TriangularMesh = 2,
}

/// <summary>Draco attribute semantic (mirrors <c>AttributeType</c>).</summary>
internal enum DracoAotAttributeType : uint
{
    Invalid = 0,
    Position = 1,
    Normal = 2,
    Color = 3,
    TexCoord = 4,
    Generic = 5,
}

/// <summary>Decoded attribute storage type (mirrors <c>DataType</c>).</summary>
internal enum DracoAotDataType : uint
{
    Invalid = 0,
    Int8 = 1,
    UInt8 = 2,
    Int16 = 3,
    UInt16 = 4,
    Int32 = 5,
    UInt32 = 6,
    Int64 = 7,
    UInt64 = 8,
    Float32 = 9,
    Float64 = 10,
    Bool = 11,
}

/// <summary>Extraction output element format (mirrors <c>OutputFormat</c>).</summary>
internal enum DracoAotOutputFormat : uint
{
    Native = 0,
    Int8 = 1,
    UInt8 = 2,
    Int16 = 3,
    UInt16 = 4,
    Int32 = 5,
    UInt32 = 6,
    Int64 = 7,
    UInt64 = 8,
    Float32 = 9,
    Float64 = 10,
    Bool = 11,
    Float16 = 12,
    UNorm8 = 13,
    SNorm8 = 14,
    UNorm16 = 15,
    SNorm16 = 16,
    SNorm10_10_10_2 = 17,
}

/// <summary>Attribute transform kinds (mirrors <c>TransformType</c>).</summary>
internal enum DracoAotTransformType : uint
{
    None = 0,
    Quantization = 1,
    Octahedron = 2,
}

/// <summary>ABI handshake payload (mirrors <c>AbiInfo</c>, 32 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DracoAotAbiInfo
{
    public uint AbiVersion;
    public uint StructSize;
    public uint SimdFlags;
    public uint FeatureFlags;
    public ulong CachelineBytes;
    public ulong MaxStoreHandles;
}

/// <summary>Decoded geometry summary (mirrors <c>GeometryHeader</c>, 32 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DracoAotGeometryHeader
{
    public DracoAotGeometryType GeometryType;
    public uint NumPoints;
    public uint NumFaces;
    public uint NumAttributes;
    public uint Flags;
    public uint MetadataEntryCount;
    public ulong EncodedByteSize;
}

/// <summary>One decoded attribute descriptor (mirrors <c>AttributeDesc</c>, 40 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DracoAotAttributeDesc
{
    public int AttributeIndex;
    public uint UniqueId;
    public DracoAotAttributeType AttributeType;
    public DracoAotDataType DataType;
    public uint NumComponents;
    public uint NumUniqueValues;
    public uint ElementByteSize;
    public uint SourceByteStride;
    public DracoAotTransformType TransformType;
    public byte Normalized;
    public byte IsMappingIdentity;
    public byte HasMetadata;
    public byte Reserved;
}

/// <summary>Decode options (mirrors <c>DecodeOptions</c>, 16 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DracoAotDecodeOptions
{
    public uint StructSize;
    public uint SkipTransformMask;
    public uint Flags;
    public uint Reserved;

    internal static DracoAotDecodeOptions CreateDefault() => new()
    {
        StructSize = (uint)Marshal.SizeOf<DracoAotDecodeOptions>(),
    };
}

/// <summary>One channel of a direct extraction plan (mirrors <c>AttributeExtractChannel</c>, 16 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DracoAotAttributeExtractChannel
{
    public int AttributeIndex;
    public DracoAotOutputFormat OutputFormat;
    public uint DstByteOffset;
    public uint Flags;
}

/// <summary>
/// Single-pass extraction plan (mirrors <c>DirectExtractPlan</c>, 56 bytes on
/// 64-bit). Channel and destination pointers are borrowed for the call only;
/// the caller pins the backing arrays for the call duration.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DracoAotDirectExtractPlan
{
    public uint StructSize;
    public uint ChannelCount;
    public nint Channels;
    public nint VertexDst;
    public nuint VertexDstCapacity;
    public uint VertexByteStride;
    public uint IndexElementSize;
    public nint IndexDst;
    public nuint IndexDstCapacity;

    internal static DracoAotDirectExtractPlan CreateDefault() => new()
    {
        StructSize = (uint)Marshal.SizeOf<DracoAotDirectExtractPlan>(),
    };
}

/// <summary>
/// Raw P/Invoke surface for the <c>draco_aot</c> native library (header-only
/// C++20 bridge in <c>native/extern/draco-bridge/draco_aot.h</c>). Availability
/// is probed once; ABI compatibility is verified once via
/// <c>draco_aot_get_abi_info</c> so a stale or mismatched library degrades to
/// "unavailable" instead of corrupting memory through layout drift.
/// </summary>
internal static partial class DracoAotInterop
{
    internal const string LibraryName = "draco_aot";

    internal const uint ExpectedAbiVersion = 0x0002_0000;

    private static readonly bool s_isAvailable =
        NativeLibraryProbe.IsOperatingSystemSupported &&
        NativeLibraryProbe.FindLibraryPathFor(LibraryName) is not null;

    private static readonly Lazy<bool> s_abiCompatible = new(
        ProbeAbiCompatibility, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Whether the RID-native <c>draco_aot</c> library file is present next to the app.</summary>
    internal static bool IsAvailable => s_isAvailable;

    /// <summary>Whether the present library answers the ABI handshake at the expected version.</summary>
    internal static bool IsAbiCompatible => s_isAvailable && s_abiCompatible.Value;

    private static bool ProbeAbiCompatibility()
    {
        try
        {
            return GetAbiInfo(out DracoAotAbiInfo info) == DracoAotStatusCode.Ok &&
                   info.AbiVersion == ExpectedAbiVersion &&
                   info.StructSize == (uint)Marshal.SizeOf<DracoAotAbiInfo>();
        }
        catch (Exception exception) when (exception is DllNotFoundException
            or BadImageFormatException
            or EntryPointNotFoundException
            or TypeInitializationException)
        {
            return false;
        }
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport(LibraryName, EntryPoint = "draco_aot_get_abi_info")]
    internal static partial DracoAotStatusCode GetAbiInfo(out DracoAotAbiInfo info);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport(LibraryName, EntryPoint = "draco_aot_decoder_create")]
    internal static partial DracoAotStatusCode DecoderCreate(out nint decoder);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport(LibraryName, EntryPoint = "draco_aot_decoder_destroy")]
    internal static partial void DecoderDestroy(nint decoder);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport(LibraryName, EntryPoint = "draco_aot_decoder_decode")]
    internal static unsafe partial DracoAotStatusCode DecoderDecode(
        nint decoder,
        byte* data,
        nuint size,
        ref DracoAotDecodeOptions options,
        out DracoAotGeometryHeader header);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport(LibraryName, EntryPoint = "draco_aot_decoder_get_attributes")]
    internal static unsafe partial DracoAotStatusCode DecoderGetAttributes(
        nint decoder,
        DracoAotAttributeDesc* descs,
        uint capacity,
        out uint written);

    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    [LibraryImport(LibraryName, EntryPoint = "draco_aot_decoder_extract_plan")]
    internal static partial DracoAotStatusCode DecoderExtractPlan(
        nint decoder,
        ref DracoAotDirectExtractPlan plan);
}

/// <summary>
/// Owning decoder context over a native <c>DecoderHandle</c>. Single-geometry
/// by contract: each <see cref="Decode"/> replaces the held geometry.
/// Not thread-safe; dispose releases the native slot exactly once.
/// </summary>
internal sealed class DracoAotDecoder : IDisposable
{
    private nint _handle;

    private DracoAotDecoder(nint handle)
    {
        _handle = handle;
    }

    /// <summary>Creates a decoder context; false when the native call fails.</summary>
    internal static bool TryCreate([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out DracoAotDecoder? decoder)
    {
        DracoAotStatusCode status = DracoAotInterop.DecoderCreate(out nint handle);
        if (status != DracoAotStatusCode.Ok || handle == 0)
        {
            decoder = null;
            return false;
        }

        decoder = new DracoAotDecoder(handle);
        return true;
    }

    /// <summary>Decodes one bitstream into the context; returns the native status.</summary>
    internal unsafe DracoAotStatusCode Decode(
        ReadOnlySpan<byte> encoded,
        in DracoAotDecodeOptions options,
        out DracoAotGeometryHeader header)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        DracoAotDecodeOptions mutableOptions = options;
        fixed (byte* data = encoded)
        {
            return DracoAotInterop.DecoderDecode(_handle, data, (nuint)encoded.Length, ref mutableOptions, out header);
        }
    }

    /// <summary>Describes the decoded attributes into <paramref name="descs"/>.</summary>
    internal unsafe DracoAotStatusCode GetAttributes(Span<DracoAotAttributeDesc> descs, out uint written)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        fixed (DracoAotAttributeDesc* ptr = descs)
        {
            return DracoAotInterop.DecoderGetAttributes(_handle, ptr, (uint)descs.Length, out written);
        }
    }

    /// <summary>Runs one direct extraction plan against the decoded geometry.</summary>
    internal DracoAotStatusCode ExtractPlan(in DracoAotDirectExtractPlan plan)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        DracoAotDirectExtractPlan mutablePlan = plan;
        return DracoAotInterop.DecoderExtractPlan(_handle, ref mutablePlan);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    ~DracoAotDecoder() => Dispose(disposing: false);

    private void Dispose(bool disposing)
    {
        nint handle = Interlocked.Exchange(ref _handle, 0);
        if (handle != 0)
        {
            DracoAotInterop.DecoderDestroy(handle);
        }
    }
}
