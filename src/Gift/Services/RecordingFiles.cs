using System;
using System.IO;
using System.Threading.Tasks;

namespace Gift.Services;

internal static class RecordingFiles
{
    internal static void CheckDestination(string destination)
    {
        if (File.Exists(destination) || Directory.Exists(destination))
        {
            throw new IOException($"Output already exists: {destination}");
        }
        if (!Directory.Exists(Path.GetDirectoryName(destination)))
        {
            throw new DirectoryNotFoundException($"Output directory does not exist: {Path.GetDirectoryName(destination)}");
        }
    }

    // Copy beside the destination first. A competing writer can never be overwritten,
    // and a failed export leaves the original recording available for another save.
    internal static async Task SaveAsync(string source, string destination)
    {
        CheckDestination(destination);
        string staging = Path.Combine(Path.GetDirectoryName(destination)!, Path.GetRandomFileName());
        await using var input = File.OpenRead(source);
        var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
        try
        {
            await using (output)
            {
                await input.CopyToAsync(output).ConfigureAwait(false);
            }
            File.Move(staging, destination);
        }
        finally
        {
            File.Delete(staging);
        }
    }
}
