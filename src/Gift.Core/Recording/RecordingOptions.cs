namespace Gift.Core.Recording;

public sealed record RecordingOptions
{
    /// <summary>Frames captured per second (1..50; GIF timing cannot express more than 50).</summary>
    public int FrameRate { get; init; } = 15;

    /// <summary>Draw the mouse cursor into the recording.</summary>
    public bool CaptureCursor { get; init; } = true;

    /// <summary>Maximum palette size per frame (2..256). Lower values give smaller files.</summary>
    public int MaxColors { get; init; } = 256;

    /// <summary>Use CAPTUREBLT when reading the screen (see <see cref="Capture.ScreenCapturer"/>).</summary>
    public bool UseCaptureBlt { get; init; }
}
