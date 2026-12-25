namespace Gift.Core.Capture;

/// <summary>
/// A captured image. Pixels are 32-bit BGRA values (0xAARRGGBB when read as <see cref="uint"/>) with the
/// alpha channel always 0xFF, so two pixels can be compared with a single integer comparison.
/// </summary>
public sealed class Frame
{
    private int _references;

    public Frame(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        Pixels = new uint[checked(width * height)];
    }

    public int Width { get; }

    public int Height { get; }

    public uint[] Pixels { get; }

    /// <summary>Time since the recording started at which this frame was captured.</summary>
    public TimeSpan Timestamp { get; set; }

    // Reference counting lets the recorder recycle frame buffers once every encoder task that
    // reads the frame (as "current" and as the next frame's "previous") has finished with it.
    internal void SetReferences(int count) => Volatile.Write(ref _references, count);

    internal bool Release() => Interlocked.Decrement(ref _references) == 0;
}
