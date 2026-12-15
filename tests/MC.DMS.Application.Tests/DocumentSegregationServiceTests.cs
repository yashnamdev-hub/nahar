using FluentAssertions;
using MC.DMS.Application.Services;
using MC.DMS.Domain.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace MC.DMS.Application.Tests;

public class DocumentSegregationServiceTests
{
    private readonly IDocumentRepository _docRepo = Substitute.For<IDocumentRepository>();
    private readonly IDocumentStorageService _storage = Substitute.For<IDocumentStorageService>();
    private readonly DocumentSegregationStatusTracker _tracker = new();

    [Fact]
    public async Task GetPreviewAsync_CountsPendingVsAlreadySegregatedAccurately()
    {
        var createdUtc = new DateTimeOffset(2026, 7, 29, 10, 0, 0, TimeSpan.Zero); // IST: 29__07__2026
        _docRepo.GetDocumentsForFolderMigrationAsync(Arg.Any<CancellationToken>())
            .Returns(new List<DocumentFolderMigrationItem>
            {
                new()
                {
                    Id = 1,
                    StorageKey = "abc123_doc1.pdf",
                    ZoneId = 1,
                    ZoneName = "Zone A",
                    BlockId = 2,
                    BlockName = "Ward 10",
                    CreatedAt = createdUtc
                },
                new()
                {
                    Id = 2,
                    StorageKey = "Zone_A/Block_10/29__07__2026/xyz789_doc2.pdf",
                    ZoneId = 1,
                    ZoneName = "Zone A",
                    BlockId = 2,
                    BlockName = "Block 10",
                    CreatedAt = createdUtc
                }
            });
        _docRepo.GetDocumentVersionsForMigrationAsync(Arg.Any<CancellationToken>())
            .Returns(Array.Empty<DocumentVersionMigrationItem>());

        var svc = new DocumentSegregationService(
            _docRepo, _storage, _tracker, NullLogger<DocumentSegregationService>.Instance);

        var preview = await svc.GetPreviewAsync();

        preview.TotalDocuments.Should().Be(2);
        preview.PendingSegregationCount.Should().Be(1);
        preview.AlreadySegregatedCount.Should().Be(1);
        preview.SampleMoves.Should().ContainSingle(m =>
            m.DocumentId == 1 &&
            m.BlockName == "Block 10" &&
            m.UploadDate == "29__07__2026" &&
            m.NewStorageKey == "Zone_A/Block_10/29__07__2026/abc123_doc1.pdf");
    }

    [Fact]
    public async Task ExecuteSegregationAsync_MigratesPendingSkipsExistingAndTracksMissing()
    {
        var createdUtc = new DateTimeOffset(2026, 8, 3, 12, 0, 0, TimeSpan.Zero); // IST: 03__08__2026
        _docRepo.GetDocumentsForFolderMigrationAsync(Arg.Any<CancellationToken>())
            .Returns(new List<DocumentFolderMigrationItem>
            {
                new()
                {
                    Id = 10,
                    StorageKey = "flat10.pdf",
                    ZoneName = "Zone B",
                    BlockName = "Block 4",
                    CreatedAt = createdUtc
                },
                new()
                {
                    Id = 11,
                    StorageKey = "Zone_B/Block_4/03__08__2026/already11.pdf",
                    ZoneName = "Zone B",
                    BlockName = "Block 4",
                    CreatedAt = createdUtc
                },
                new()
                {
                    Id = 12,
                    StorageKey = "missing12.pdf",
                    ZoneName = "Zone B",
                    BlockName = "Unblocked",
                    CreatedAt = createdUtc
                }
            });
        _docRepo.GetDocumentVersionsForMigrationAsync(Arg.Any<CancellationToken>())
            .Returns(Array.Empty<DocumentVersionMigrationItem>());

        _storage.MoveAsync("flat10.pdf", "Zone_B/Block_4/03__08__2026/flat10.pdf", Arg.Any<CancellationToken>())
            .Returns(true);
        _storage.MoveAsync("missing12.pdf", "Zone_B/Unblocked/03__08__2026/missing12.pdf", Arg.Any<CancellationToken>())
            .Returns(false);

        _docRepo.UpdateStoragePathAsync(10, "Zone_B/Block_4/03__08__2026/flat10.pdf", Arg.Any<CancellationToken>())
            .Returns(true);

        var svc = new DocumentSegregationService(
            _docRepo, _storage, _tracker, NullLogger<DocumentSegregationService>.Instance);

        var status = await svc.ExecuteSegregationAsync(triggeredByUserId: 1);

        status.State.Should().Be("Completed");
        status.TotalDocuments.Should().Be(3);
        status.MigratedCount.Should().Be(1);
        status.SkippedCount.Should().Be(1);
        status.MissingFilesCount.Should().Be(1);
        status.ErrorCount.Should().Be(0);
        status.RecentIssues.Should().ContainSingle(i => i.DocumentId == 12);

        await _docRepo.Received(1).UpdateStoragePathAsync(10, "Zone_B/Block_4/03__08__2026/flat10.pdf", Arg.Any<CancellationToken>());
        await _docRepo.DidNotReceive().UpdateStoragePathAsync(12, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
