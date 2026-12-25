using Gift.Core.Capture;

namespace Gift.Core.Encoding;

/// <summary>Synchronous, single-threaded GIF encoding of an in-memory frame sequence.</summary>
public static class GifEncoder
{
    /// <summary>Encodes <paramref name="frames"/> (same size, ordered by timestamp) as a looping GIF.</summary>
    /// <param name="endTime">When the last frame stops being shown, on the same clock as the frame timestamps.</param>
    /// <returns>The number of GIF frames written and the total play time.</returns>
    public static (int FrameCount, TimeSpan Duration) Encode(IEnumerable<Frame> frames, TimeSpan endTime, Stream output, int maxColors = 256)
    {
        var encoder = new FrameEncoder();
        GifSequenceWriter? writer = null;
        Frame? previous = null;
        foreach (var frame in frames)
        {
            if (previous is not null && (frame.Width != previous.Width || frame.Height != previous.Height))
            {
                throw new ArgumentException("All frames must have the same size.", nameof(frames));
            }

            writer ??= new GifSequenceWriter(output, frame.Width, frame.Height);
            writer.Add(encoder.Encode(previous, frame, maxColors));
            previous = frame;
        }

        if (writer is null)
        {
            throw new ArgumentException("At least one frame is required.", nameof(frames));
        }

        writer.Complete(endTime);
        return (writer.FrameCount, writer.Duration);
    }
}
