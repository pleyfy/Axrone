namespace Axrone.Simd;

// Named SimdThrowHelper (not ThrowHelper) so it never collides with
// Axrone.Utility.Internal.ThrowHelper, which shares every scope via global using.
internal static class SimdThrowHelper
{
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowInvalidRegisterWidth(ushort bitWidth)
    {
        throw new ArgumentOutOfRangeException(nameof(bitWidth), bitWidth, "Register width must be 0, 64, 128, 256, or 512 bits.");
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowInvalidAlignment(ushort boundary)
    {
        throw new ArgumentException($"Alignment must be a non-zero power of two: {boundary}.", nameof(boundary));
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowEmptySpan(string paramName)
    {
        throw new ArgumentException("Source span must not be empty.", paramName);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowLengthMismatch(string paramName)
    {
        throw new ArgumentException("Span lengths must match.", paramName);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowNegativeCount(string paramName)
    {
        throw new ArgumentOutOfRangeException(paramName);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowNullPointer(string paramName)
    {
        throw new ArgumentNullException(paramName);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowObjectDisposed(string objectName)
    {
        throw new ObjectDisposedException(objectName);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowInvalidCheckpoint()
    {
        throw new InvalidOperationException("Checkpoint does not belong to the current arena epoch.");
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowInvalidScopeOrder()
    {
        throw new InvalidOperationException("Scratch scopes must be exited in LIFO order within the current epoch.");
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowInvalidHandle()
    {
        throw new InvalidOperationException("Vector handle is invalid or belongs to a previous arena epoch.");
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowOutOfMemory()
    {
        throw new OutOfMemoryException("Aligned slab allocation failed.");
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThrowInvalidFormat()
    {
        throw new FormatException();
    }
}
