using MangaShelf.Common.Models;
using MangaShelf.DAL;
using MangaShelf.DAL.Interfaces;
using MangaShelf.DAL.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MangaShelf.Tests;

public class VolumeDomainServiceTests : IDisposable
{
    private readonly DbContextOptions<MangaDbContext> _options;

    public VolumeDomainServiceTests()
    {
        var databaseName = Guid.NewGuid().ToString();

        _options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(databaseName)
            .EnableSensitiveDataLogging()
            .Options;
    }


    [Fact]
    public async Task FindVolumeFromParsedInfo_WhenUrlDoesNotMatch_ReturnsIsbnMatch()
    {
        await using var context = CreateContext();

        var isbnMatch = CreateVolume(CreateSeries("Series A"), "Volume A", 1, purchaseUrl: "https://example.com/volume-a", isbn: "isbn-a");
        context.Volumes.Add(isbnMatch);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeFromParsedInfo(isbnMatch.VolumeGroup!.SeriesId, new VolumeInfoRequest
        {
            Series = "Other Series",
            VolumeNumber = 99,
            Title = "Other Volume",
            Url = "https://example.com/missing",
            ISBN = "isbn-a"
        });

        Assert.NotNull(result);
        Assert.Equal(isbnMatch.Id, result.Id);
    }

    [Fact]
    public async Task FindVolumeFromParsedInfo_WhenUrlAndIsbnDoNotMatch_ReturnsNullForNumberedVariant()
    {
        await using var context = CreateContext();

        var titleMatch = CreateVolume(CreateSeries("Matched Series"), "Matched Title", 7, purchaseUrl: "https://example.com/volume-a", isbn: "isbn-a");
        context.Volumes.Add(titleMatch);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeFromParsedInfo(titleMatch.VolumeGroup!.SeriesId, new VolumeInfoRequest
        {
            Series = "Matched Series",
            VolumeNumber = 7,
            Title = "Matched Title",
            Url = "https://example.com/missing",
            ISBN = "missing-isbn"
        });

        Assert.Null(result);
    }

    [Fact]
    public async Task FindVolumeGroupFromParsedInfo_WhenSeriesAndNumberMatch_ReturnsExistingGroup()
    {
        await using var context = CreateContext();
        var series = CreateSeries("Matched Series");
        var volume = CreateVolume(series, "Matched Title", 7, purchaseUrl: "https://example.com/volume-a", isbn: "isbn-a");
        context.Volumes.Add(volume);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeGroupFromParsedInfo(series.Id, 7);

        Assert.NotNull(result);
        Assert.Equal(volume.VolumeGroup!.Id, result.Id);
    }

    [Fact]
    public async Task FindVolumeGroupFromParsedInfo_WhenMultipleGroupsMatch_ReturnsOldestGroup()
    {
        await using var context = CreateContext();
        var series = CreateSeries("Matched Series");
        var now = DateTimeOffset.UtcNow;
        var olderGroup = new VolumeGroup
        {
            Id = Guid.NewGuid(),
            SeriesId = series.Id,
            Series = series,
            Number = 7,
            CreatedAt = now.AddDays(-2),
            CreatedBy = "TestSystem"
        };
        var newerGroup = new VolumeGroup
        {
            Id = Guid.NewGuid(),
            SeriesId = series.Id,
            Series = series,
            Number = 7,
            CreatedAt = now.AddDays(-1),
            CreatedBy = "TestSystem"
        };
        context.VolumeGroups.AddRange(olderGroup, newerGroup);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeGroupFromParsedInfo(series.Id, 7);

        Assert.NotNull(result);
        Assert.Equal(olderGroup.Id, result.Id);
    }

    [Theory]
    [InlineData("Lesser Evil", "Lesser Evil Special Edition")]
    [InlineData("Lesser Evil Special Edition", "Lesser Evil")]
    public async Task FindVolumeGroupFromParsedInfo_WhenTitlesPartiallyMatch_ReturnsExistingGroup(string existingTitle, string parsedTitle)
    {
        await using var context = CreateContext();
        var series = CreateSeries("Lesser Evil Series");
        var existingVolume = CreateVolume(series, existingTitle, null, "https://example.com/existing", "existing-isbn");
        context.Volumes.Add(existingVolume);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeGroupFromParsedInfo(series.Id, parsedTitle);

        Assert.NotNull(result);
        Assert.Equal(existingVolume.VolumeGroup!.Id, result.Id);
    }

    [Fact]
    public async Task FindVolumeGroupFromParsedInfo_WhenTitlesMatchDifferentGroups_ReturnsNull()
    {
        await using var context = CreateContext();
        var series = CreateSeries("Lesser Evil Series");
        context.Volumes.AddRange(
            CreateVolume(series, "Lesser Evil", null, "https://example.com/regular", "regular-isbn"),
            CreateVolume(series, "Lesser Evil Special Edition Deluxe", null, "https://example.com/deluxe", "deluxe-isbn"));
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeGroupFromParsedInfo(series.Id, "Lesser Evil Special Edition");

        Assert.Null(result);
    }

    [Fact]
    public async Task FindVolumeFromParsedInfo_WhenOnlyDeletedVolumeMatches_ReturnsDeletedVolume()
    {
        await using var context = CreateContext();

        var deletedVolume = CreateVolume(CreateSeries("Deleted Series"), "Deleted Title", 5, purchaseUrl: "https://example.com/deleted", isbn: "deleted-isbn", isDeleted: true);
        context.Volumes.Add(deletedVolume);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeFromParsedInfo(deletedVolume.VolumeGroup!.SeriesId, new VolumeInfoRequest
        {
            Series = "Deleted Series",
            VolumeNumber = 5,
            Title = "Deleted Title",
            Url = "https://example.com/deleted",
            ISBN = "deleted-isbn"
        });

        Assert.NotNull(result);
        Assert.Equal(deletedVolume.Id, result.Id);
        Assert.True(result.IsDeleted);
    }

    [Fact]
    public async Task FindVolumeFromParsedInfo_WhenMoreThanOneVolumeHasSameIsbn_ReturnsSeriesNumberAndTitleMatch()
    {
        await using var context = CreateContext();

        var firstVolume = CreateVolume(CreateSeries("Series A"), "Volume A", 1, purchaseUrl: "https://example.com/volume-a", isbn: "shared-isbn");
        var expectedVolume = CreateVolume(CreateSeries("Series B"), "Volume B", 2, purchaseUrl: "https://example.com/volume-b", isbn: "shared-isbn");

        context.Volumes.AddRange(firstVolume, expectedVolume);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeFromParsedInfo(expectedVolume.VolumeGroup!.SeriesId, new VolumeInfoRequest
        {
            Series = "Series B",
            VolumeNumber = 2,
            Title = "Volume B",
            Url = "https://example.com/missing",
            ISBN = "shared-isbn"
        });

        Assert.NotNull(result);
        Assert.Equal(expectedVolume.Id, result.Id);
    }

    [Fact]
    public async Task FindVolumeFromParsedInfo_WhenMoreThanOneVolumeHasSameIsbnAndNoOtherUniqueMatch_ReturnsNull()
    {
        await using var context = CreateContext();

        var firstVolume = CreateVolume(CreateSeries("Series A"), "Volume A", 1, purchaseUrl: "https://example.com/volume-a", isbn: "shared-isbn");
        var secondVolume = CreateVolume(CreateSeries("Series B"), "Volume B", 2, purchaseUrl: "https://example.com/volume-b", isbn: "shared-isbn");

        context.Volumes.AddRange(firstVolume, secondVolume);
        await context.SaveChangesAsync();

        var service = CreateService(context);

        var result = await service.FindVolumeFromParsedInfo(Guid.NewGuid(), new VolumeInfoRequest
        {
            Series = "Missing Series",
            VolumeNumber = 999,
            Title = "Missing Title",
            Url = "https://example.com/missing",
            ISBN = "shared-isbn"
        });

        Assert.Null(result);
    }

    public void Dispose()
    {
        using var context = CreateContext();
        context.Database.EnsureDeleted();
    }

    private MangaDbContext CreateContext()
    {
        return new TestMangaDbContext(_options);
    }

    private static IVolumeDomainService CreateService(MangaDbContext context)
    {
        return new DomainServiceFactory(context).GetDomainService<IVolumeDomainService>();
    }

    private static Series CreateSeries(string title)
    {
        return new Series
        {
            Id = Guid.NewGuid(),
            Title = title,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = "TestSystem"
        };
    }

    private static Volume CreateVolume(Series series, string title, int? number, string? purchaseUrl, string? isbn, bool isDeleted = false)
    {
        return new Volume
        {
            Id = Guid.NewGuid(),
            VolumeGroup = new VolumeGroup
            {
                SeriesId = series.Id,
                Series = series,
                Number = number
            },
            Title = title,
            PurchaseUrl = purchaseUrl,
            ISBN = isbn,
            ReleaseDate = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = "TestSystem",
            IsDeleted = isDeleted
        };
    }
}
