namespace Axrone.Simd;

/// <summary>Validation shared by every view accessor.</summary>
internal static class SoaViewHelper
{
    /// <summary>
    /// Fails when the view is default-constructed, its slab was disposed, or
    /// the table changed structurally after the view was captured.
    /// </summary>
    internal static void ValidateState(SoaSlabState? state, int expectedVersion)
    {
        if (state is null)
            SoaThrowHelper.ThrowInvalidOperation("Cannot access columns through a default (uninitialized) SoA view.");
        if (state.IsDisposed)
            SoaThrowHelper.ThrowObjectDisposed("SoaTable");
        if (state.Version != expectedVersion)
            SoaThrowHelper.ThrowInvalidOperation("Stale SoA view: the underlying table was grown, resized or disposed after this view was captured. Capture a fresh view.");
    }

    /// <summary><see cref="ValidateState"/> plus a row-index bounds check against the captured length.</summary>
    internal static void ValidateAccess(SoaSlabState? state, int expectedVersion, int index, int length)
    {
        ValidateState(state, expectedVersion);
        if ((uint)index >= (uint)length)
            SoaThrowHelper.ThrowArgumentOutOfRange(nameof(index), $"Row index {index} is outside the captured view length {length}.");
    }
}
