using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Axrone.AssetGltf;

namespace Axrone.AssetGltf.Codecs;

/// <summary>
/// Native Draco mesh decoder policy for <c>KHR_draco_mesh_compression</c>.
/// Backed by the <c>draco_aot</c> C++ bridge over the official google/draco
/// sources (Apache-2.0), built per RID from <c>native/extern/draco-bridge</c>.
/// Behaves like <see cref="NoDracoCompressionPolicy"/> when the native library
/// for the current RID is absent or ABI-incompatible, so the core importer
/// keeps working.
/// </summary>
public readonly struct NativeDracoMeshPolicy : IDracoMeshPolicy
{
    /// <summary>
    /// Whether the RID-specific native library is present and ABI-compatible,
    /// so a required <c>KHR_draco_mesh_compression</c> payload can be decoded.
    /// </summary>
    public static bool IsSupported => DracoAotInterop.IsAvailable && DracoAotInterop.IsAbiCompatible;

    /// <summary>Whether the RID-specific native library was found next to the app.</summary>
    public static bool IsNativeLibraryAvailable => DracoAotInterop.IsAvailable;

    /// <inheritdoc/>
    public static unsafe GltfDracoDecodeStatus TryDecodeMesh(
        ReadOnlySpan<byte> dracoBytes,
        GltfDracoDecodeLimits limits,
        [NotNullWhen(true)] out GltfDracoDecodedMesh? mesh,
        out long decodedBytes)
    {
        mesh = null;
        decodedBytes = 0;
        if (dracoBytes.IsEmpty)
        {
            return GltfDracoDecodeStatus.InvalidData;
        }

        if (!IsSupported)
        {
            return GltfDracoDecodeStatus.NativeUnavailable;
        }

        DracoAotDecoder? decoder = null;
        try
        {
            if (!DracoAotDecoder.TryCreate(out decoder))
            {
                return GltfDracoDecodeStatus.NativeUnavailable;
            }

            DracoAotStatusCode status = decoder.Decode(
                dracoBytes, DracoAotDecodeOptions.CreateDefault(), out DracoAotGeometryHeader header);
            if (status != DracoAotStatusCode.Ok)
            {
                return MapStatus(status);
            }

            if (header.GeometryType != DracoAotGeometryType.TriangularMesh ||
                header.NumPoints == 0 ||
                header.NumPoints > int.MaxValue)
            {
                return GltfDracoDecodeStatus.InvalidData;
            }

            int vertexCount = (int)header.NumPoints;
            uint attributeCount = header.NumAttributes;
            if (attributeCount == 0 || attributeCount > 64)
            {
                return GltfDracoDecodeStatus.InvalidData;
            }

            Span<DracoAotAttributeDesc> descs = stackalloc DracoAotAttributeDesc[64];
            status = decoder.GetAttributes(descs.Slice(0, (int)attributeCount), out uint written);
            if (status != DracoAotStatusCode.Ok || written != attributeCount)
            {
                return MapStatus(status);
            }

            long indexLong = (long)header.NumFaces * 3;
            if (indexLong > int.MaxValue)
            {
                return GltfDracoDecodeStatus.InvalidData;
            }

            // Pass 1: measure the decoded buffers before allocating anything.
            long required = indexLong * sizeof(uint);
            if (required > limits.MaxDecodedBytes)
            {
                decodedBytes = required;
                return GltfDracoDecodeStatus.LimitExceeded;
            }

            for (int i = 0; i < (int)attributeCount; i++)
            {
                DracoAotAttributeDesc desc = descs[i];
                if (desc.NumComponents == 0 || desc.NumComponents > 4 || desc.UniqueId > int.MaxValue)
                {
                    return GltfDracoDecodeStatus.Unsupported;
                }

                long attributeBytes = (long)vertexCount * desc.NumComponents * sizeof(float);
                if (attributeBytes > limits.MaxDecodedBytes - required)
                {
                    decodedBytes = required + attributeBytes;
                    return GltfDracoDecodeStatus.LimitExceeded;
                }

                if ((long)vertexCount * desc.NumComponents > int.MaxValue)
                {
                    decodedBytes = required + attributeBytes;
                    return GltfDracoDecodeStatus.LimitExceeded;
                }

                required += attributeBytes;
            }

            // Pass 2: allocate and pull the values through single-pass extraction.
            var attributes = ImmutableDictionary.CreateBuilder<int, float[]>();
            var attributeDataTypes = ImmutableDictionary.CreateBuilder<int, GltfDracoAttributeDataType>();
            DracoAotAttributeExtractChannel[] channels = new DracoAotAttributeExtractChannel[1];
            for (int i = 0; i < (int)attributeCount; i++)
            {
                DracoAotAttributeDesc desc = descs[i];
                int components = (int)desc.NumComponents;
                int floatCount = vertexCount * components;
                float[] values = new float[floatCount];
                channels[0] = new DracoAotAttributeExtractChannel
                {
                    AttributeIndex = desc.AttributeIndex,
                    OutputFormat = DracoAotOutputFormat.Float32,
                    DstByteOffset = 0,
                    Flags = 0,
                };

                fixed (float* destination = values)
                fixed (DracoAotAttributeExtractChannel* channelPtr = channels)
                {
                    DracoAotDirectExtractPlan plan = DracoAotDirectExtractPlan.CreateDefault();
                    plan.ChannelCount = 1;
                    plan.Channels = (nint)channelPtr;
                    plan.VertexDst = (nint)destination;
                    plan.VertexDstCapacity = (nuint)(values.Length * sizeof(float));
                    plan.VertexByteStride = (uint)(components * sizeof(float));
                    status = decoder.ExtractPlan(in plan);
                }

                if (status != DracoAotStatusCode.Ok)
                {
                    return MapStatus(status);
                }

                attributes[(int)desc.UniqueId] = values;
                attributeDataTypes[(int)desc.UniqueId] = MapDataType(desc.DataType);
            }

            int indexCount = (int)indexLong;
            uint[] indices = new uint[indexCount];
            if (indexCount > 0)
            {
                fixed (uint* destination = indices)
                {
                    DracoAotDirectExtractPlan plan = DracoAotDirectExtractPlan.CreateDefault();
                    plan.IndexElementSize = sizeof(uint);
                    plan.IndexDst = (nint)destination;
                    plan.IndexDstCapacity = (nuint)(indices.Length * sizeof(uint));
                    status = decoder.ExtractPlan(in plan);
                }

                if (status != DracoAotStatusCode.Ok)
                {
                    return MapStatus(status);
                }
            }

            mesh = new GltfDracoDecodedMesh
            {
                VertexCount = vertexCount,
                Attributes = attributes.ToImmutable(),
                AttributeDataTypes = attributeDataTypes.ToImmutable(),
                Indices = indices.ToImmutableArray(),
            };

            decodedBytes = required;
            return GltfDracoDecodeStatus.Success;
        }
        catch (Exception exception) when (exception is DllNotFoundException
            or BadImageFormatException
            or EntryPointNotFoundException
            or TypeInitializationException)
        {
            mesh = null;
            return GltfDracoDecodeStatus.NativeUnavailable;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            mesh = null;
            return GltfDracoDecodeStatus.InvalidData;
        }
        finally
        {
            decoder?.Dispose();
        }
    }

    private static GltfDracoDecodeStatus MapStatus(DracoAotStatusCode status) => status switch
    {
        DracoAotStatusCode.Ok => GltfDracoDecodeStatus.Success,
        DracoAotStatusCode.UnsupportedGeometryType
            or DracoAotStatusCode.UnsupportedDataType
            or DracoAotStatusCode.UnsupportedOutputFormat
            or DracoAotStatusCode.AttributeNotFound => GltfDracoDecodeStatus.Unsupported,
        _ => GltfDracoDecodeStatus.InvalidData,
    };

    private static GltfDracoAttributeDataType MapDataType(DracoAotDataType dataType) => dataType switch
    {
        DracoAotDataType.Int8 => GltfDracoAttributeDataType.Int8,
        DracoAotDataType.UInt8 => GltfDracoAttributeDataType.UInt8,
        DracoAotDataType.Int16 => GltfDracoAttributeDataType.Int16,
        DracoAotDataType.UInt16 => GltfDracoAttributeDataType.UInt16,
        DracoAotDataType.Int32 => GltfDracoAttributeDataType.Int32,
        DracoAotDataType.UInt32 => GltfDracoAttributeDataType.UInt32,
        DracoAotDataType.Float32 => GltfDracoAttributeDataType.Float32,
        _ => GltfDracoAttributeDataType.Other,
    };
}
