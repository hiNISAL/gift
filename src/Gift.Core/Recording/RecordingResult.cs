namespace Gift.Core.Recording;

public sealed record RecordingResult(
    string FilePath,
    int Width,
    int Height,
    int FrameCount,
    TimeSpan Duration,
    long FileSize);
