using System;
using System.IO;
using Gift.Services;
using Xunit;

namespace Gift.Tests;

public sealed class TempFilesTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("Gift-cleanup-");
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    [Fact]
    public void Cleanup_DeletesOnlyExpiredRecordings()
    {
        var expired = AddFile("Gift_20240101_123456.gif");
        var duplicate = AddFile("Gift_20240101_123456_2.gif");
        var recent = AddFile("Gift_20240101_123456_10.gif", expired: false);
        var unrelated = AddFile("user-kept.gif");
        var renamed = AddFile("Gift_20240101_123456_edited.gif");
        var invalidDate = AddFile("Gift_20241301_123456.gif");
        var invalidSuffix = AddFile("Gift_20240101_123456_1.gif");
        var otherFormat = AddFile("Gift_20240101_123456.png");

        TempFiles.DeleteOlderThan(_folder.FullName, MaxAge);

        Assert.False(File.Exists(expired));
        Assert.False(File.Exists(duplicate));
        Assert.True(File.Exists(recent));
        Assert.True(File.Exists(unrelated));
        Assert.True(File.Exists(renamed));
        Assert.True(File.Exists(invalidDate));
        Assert.True(File.Exists(invalidSuffix));
        Assert.True(File.Exists(otherFormat));
    }

    [Fact]
    public void Cleanup_SkipsLockedFilesAndContinues()
    {
        var locked = AddFile("Gift_20240101_123456.gif");
        var other = AddFile("Gift_20240101_123456_10.gif");
        using var handle = File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.Read);

        TempFiles.DeleteOlderThan(_folder.FullName, MaxAge);

        Assert.True(File.Exists(locked));
        Assert.False(File.Exists(other));
    }

    [Fact]
    public void Cleanup_AllowsMissingOrUnavailableDirectory()
    {
        string path = Path.Combine(_folder.FullName, "not-a-folder");
        TempFiles.DeleteOlderThan(path, MaxAge);
        File.WriteAllText(path, "not a directory");
        TempFiles.DeleteOlderThan(path, MaxAge);
        Assert.True(File.Exists(path));
    }

    private string AddFile(string name, bool expired = true)
    {
        var path = Path.Combine(_folder.FullName, name);
        File.WriteAllText(path, "test");
        if (expired)
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));
        }

        return path;
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
