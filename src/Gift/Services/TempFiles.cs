using System;
using System.Globalization;
using System.IO;

namespace Gift.Services;

/// <summary>
/// Recordings are written to %TEMP%\Gift first. They stay there after the result window closes because a
/// copied GIF is pasted from that file; old ones are cleaned up on the next start.
/// </summary>
internal static class TempFiles
{
    private const string Prefix = "Gift_";
    private const string TimestampFormat = "yyyyMMdd_HHmmss";

    public static string Folder => Path.Combine(Path.GetTempPath(), "Gift");

    public static string NewRecordingPath()
    {
        Directory.CreateDirectory(Folder);
        string stem = Prefix + DateTime.Now.ToString(TimestampFormat, CultureInfo.InvariantCulture);
        string path = Path.Combine(Folder, stem + ".gif");
        for (int i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(Folder, $"{stem}_{i}.gif");
        }

        return path;
    }

    public static void DeleteOlderThan(TimeSpan age) => DeleteOlderThan(Folder, age);

    internal static void DeleteOlderThan(string folder, TimeSpan age)
    {
        var cutoff = DateTime.UtcNow - age;
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles(Prefix + "*.gif"))
            {
                try
                {
                    if (file.LastWriteTimeUtc < cutoff && IsRecordingName(file.Name))
                    {
                        file.Delete();
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Skip locked files without interrupting the rest of the cleanup.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The directory can be missing or become unavailable during enumeration.
        }
    }

    private static bool IsRecordingName(string name)
    {
        if (!name.StartsWith(Prefix, StringComparison.Ordinal) || !name.EndsWith(".gif", StringComparison.Ordinal))
        {
            return false;
        }

        var stamp = Path.GetFileNameWithoutExtension(name.AsSpan())[Prefix.Length..];
        if (stamp.Length > TimestampFormat.Length && stamp[TimestampFormat.Length] == '_')
        {
            var suffix = stamp[(TimestampFormat.Length + 1)..];
            if (suffix.IsEmpty || suffix[0] == '0' ||
                !int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 2)
            {
                return false;
            }

            stamp = stamp[..TimestampFormat.Length];
        }

        return DateTime.TryParseExact(stamp, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }
}
