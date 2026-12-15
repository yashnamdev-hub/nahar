using FluentAssertions;
using MC.DMS.Domain.Helpers;
using MC.DMS.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace MC.DMS.Infrastructure.Tests;

public class LocalFileSystemStorageServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly LocalFileSystemStorageService _service;

    public LocalFileSystemStorageServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"mc_dms_storage_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Storage:LocalPath"] = _tempRoot
            })
            .Build();

        _service = new LocalFileSystemStorageService(config, NullLogger<LocalFileSystemStorageService>.Instance);
    }

    [Fact]
    public async Task UploadAsync_WithZoneBlockAndDate_CreatesNestedDirectoriesAndSavesFile()
    {
        await using var content = new MemoryStream("hello-world"u8.ToArray());
        var uploadDate = new DateTime(2026, 11, 26);

        var storageKey = await _service.UploadAsync(
            content,
            "Birth Cert 01.pdf",
            "application/pdf",
            "Zone - A",
            "Ward 12",
            uploadDate);

        storageKey.Should().StartWith("Zone_-_A/Block_12/26__11__2026/");
        storageKey.Should().EndWith("_Birth Cert 01.pdf");

        var expectedDiskPath = Path.Combine(_tempRoot, storageKey.Replace('/', Path.DirectorySeparatorChar));
        File.Exists(expectedDiskPath).Should().BeTrue();

        await using var downloaded = await _service.DownloadAsync(storageKey);
        using var reader = new StreamReader(downloaded);
        (await reader.ReadToEndAsync()).Should().Be("hello-world");
    }

    [Fact]
    public async Task UploadAsync_WithNullBlock_RoutesToUnblockedFolder()
    {
        await using var content = new MemoryStream("test-bytes"u8.ToArray());
        var uploadDate = new DateTime(2026, 7, 29);

        var storageKey = await _service.UploadAsync(
            content,
            "scan.pdf",
            "application/pdf",
            "Zone B",
            null,
            uploadDate);

        storageKey.Should().StartWith("Zone_B/Unblocked/29__07__2026/");
        (await _service.ExistsAsync(storageKey)).Should().BeTrue();
    }

    [Fact]
    public async Task MoveAsync_MovesFlatFileToSegregatedFolderAndIsIdempotent()
    {
        // Create legacy flat file
        var legacyKey = $"{Guid.NewGuid():N}_legacy.pdf";
        var legacyDiskPath = Path.Combine(_tempRoot, legacyKey);
        await File.WriteAllTextAsync(legacyDiskPath, "legacy-content");

        var targetKey = StoragePathHelper.BuildStorageKey(
            "Zone C",
            "Block 4",
            new DateTime(2026, 8, 3),
            legacyKey);

        targetKey.Should().StartWith("Zone_C/Block_4/03__08__2026/");

        var movedFirst = await _service.MoveAsync(legacyKey, targetKey);
        movedFirst.Should().BeTrue();
        File.Exists(legacyDiskPath).Should().BeFalse();

        var targetDiskPath = Path.Combine(_tempRoot, targetKey.Replace('/', Path.DirectorySeparatorChar));
        File.Exists(targetDiskPath).Should().BeTrue();

        // Idempotent re-run when destination already exists
        var movedSecond = await _service.MoveAsync(legacyKey, targetKey);
        movedSecond.Should().BeTrue();

        await using var downloaded = await _service.DownloadAsync(targetKey);
        using var reader = new StreamReader(downloaded);
        (await reader.ReadToEndAsync()).Should().Be("legacy-content");
    }

    [Fact]
    public void SanitizeFolderName_PreventsTraversalAndHandlesEdgeCases()
    {
        StoragePathHelper.SanitizeFolderName("../../etc/passwd", "Unzoned").Should().NotContain("..");
        StoragePathHelper.SanitizeFolderName("   ", "Unblocked").Should().Be("Unblocked");
        StoragePathHelper.SanitizeFolderName("Zone / A\\B", "Unzoned").Should().Be("Zone_A_B");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }
}
