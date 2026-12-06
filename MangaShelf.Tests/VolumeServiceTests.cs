using MangaShelf.BL.Services;
using MangaShelf.BL.Dto;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL;
using MangaShelf.DAL.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace MangaShelf.Tests;

public class VolumeServiceTests
{
    [Fact]
    public async Task GetVolumeVariants_ReturnsOnlyPublishedSiblingsFromSameGroup()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new TestDbContextFactory(options);
        var series = new Series { Id = Guid.NewGuid(), Title = "Variant Series" };
        var group = new VolumeGroup { Id = Guid.NewGuid(), SeriesId = series.Id, Series = series };
        var otherGroup = new VolumeGroup { Id = Guid.NewGuid(), SeriesId = series.Id, Series = series };
        var current = CreateVolume(group, "Regular Edition", true);
        var publishedVariant = CreateVolume(group, "Special Edition", true);
        var unpublishedVariant = CreateVolume(group, "Unpublished Edition", false);
        var unrelatedVolume = CreateVolume(otherGroup, "Another Volume", true);

        await using (var context = factory.CreateDbContext())
        {
            context.Volumes.AddRange(current, publishedVariant, unpublishedVariant, unrelatedVolume);
            await context.SaveChangesAsync();
        }

        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(),
            factory,
            Mock.Of<IImageManager>());

        var variants = (await service.GetVolumeVariants(current.Id)).ToList();

        var variant = Assert.Single(variants);
        Assert.Equal(publishedVariant.Id, variant.Id);
        Assert.Equal("Special Edition", variant.Title);
    }

    [Fact]
    public async Task GetVolumeVariants_WhenVolumeDoesNotExist_ReturnsEmptyList()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(),
            new TestDbContextFactory(options),
            Mock.Of<IImageManager>());

        var variants = await service.GetVolumeVariants(Guid.NewGuid());

        Assert.Empty(variants);
    }

    [Fact]
    public async Task SearchVolumeGroupsAsync_ReturnsMatchingGroupsExceptCurrentGroup()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new TestDbContextFactory(options);
        var series = new Series { Id = Guid.NewGuid(), Title = "Search Series", Type = SeriesType.Manhwa };
        var currentGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 1, SeriesId = series.Id, Series = series };
        var targetGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 2, SeriesId = series.Id, Series = series };
        var current = CreateVolume(currentGroup, "Current", true);
        var targetVariant = CreateVolume(targetGroup, "Target edition", true);

        await using (var context = factory.CreateDbContext())
        {
            context.Volumes.AddRange(current, targetVariant);
            await context.SaveChangesAsync();
        }

        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(),
            factory,
            Mock.Of<IImageManager>());

        var groups = await service.SearchVolumeGroupsAsync(current.Id, "Search", CancellationToken.None);

        var target = Assert.Single(groups);
        Assert.Equal(targetGroup.Id, target.Id);
        Assert.Equal("Search Series", target.SeriesTitle);
        Assert.Equal(SeriesType.Manhwa, target.SeriesType);
        Assert.Equal(2, target.Number);
        Assert.Equal("Target edition", target.FirstVolumeTitle);
        Assert.Equal(1, target.VariantCount);
    }

    [Fact]
    public async Task RelinkVolumeVariantAsync_UpdatesVolumeGroup()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new TestDbContextFactory(options);
        var series = new Series { Id = Guid.NewGuid(), Title = "Relink Series" };
        var sourceGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 1, SeriesId = series.Id, Series = series };
        var targetGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 2, SeriesId = series.Id, Series = series };
        var volume = CreateVolume(sourceGroup, "Variant", true);

        await using (var context = factory.CreateDbContext())
        {
            context.Volumes.Add(volume);
            context.VolumeGroups.Add(targetGroup);
            await context.SaveChangesAsync();
        }

        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(),
            factory,
            Mock.Of<IImageManager>());

        var moved = await service.RelinkVolumeVariantAsync(volume.Id, targetGroup.Id);

        Assert.True(moved);
        await using var verifyContext = factory.CreateDbContext();
        var updatedVolume = await verifyContext.Volumes.SingleAsync(item => item.Id == volume.Id);
        Assert.Equal(targetGroup.Id, updatedVolume.VolumeGroupId);
    }

    [Fact]
    public async Task RelinkVolumeVariantAsync_WhenDestinationDoesNotExist_ReturnsFalse()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new TestDbContextFactory(options);
        var series = new Series { Id = Guid.NewGuid(), Title = "Relink Series" };
        var sourceGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 1, SeriesId = series.Id, Series = series };
        var volume = CreateVolume(sourceGroup, "Variant", true);

        await using (var context = factory.CreateDbContext())
        {
            context.Volumes.Add(volume);
            await context.SaveChangesAsync();
        }

        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(),
            factory,
            Mock.Of<IImageManager>());

        var moved = await service.RelinkVolumeVariantAsync(volume.Id, Guid.NewGuid());

        Assert.False(moved);
        await using var verifyContext = factory.CreateDbContext();
        var unchangedVolume = await verifyContext.Volumes.SingleAsync(item => item.Id == volume.Id);
        Assert.Equal(sourceGroup.Id, unchangedVolume.VolumeGroupId);
    }

    [Fact]
    public async Task CreateVolumeGroupAndRelinkAsync_CreatesGroupInExistingSeries()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new TestDbContextFactory(options);
        var sourceSeries = new Series { Id = Guid.NewGuid(), Title = "Source Series" };
        var targetSeries = new Series { Id = Guid.NewGuid(), Title = "Target Series" };
        var sourceGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 1, SeriesId = sourceSeries.Id, Series = sourceSeries };
        var volume = CreateVolume(sourceGroup, "Variant", true);

        await using (var context = factory.CreateDbContext())
        {
            context.Volumes.Add(volume);
            context.Series.Add(targetSeries);
            await context.SaveChangesAsync();
        }

        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(),
            factory,
            Mock.Of<IImageManager>());

        var moved = await service.CreateVolumeGroupAndRelinkAsync(
            volume.Id,
            new VolumeGroupMoveRequestDto { SeriesId = targetSeries.Id },
            "admin");

        Assert.True(moved);
        await using var verifyContext = factory.CreateDbContext();
        var updatedVolume = await verifyContext.Volumes.Include(item => item.VolumeGroup).SingleAsync(item => item.Id == volume.Id);
        Assert.Equal(targetSeries.Id, updatedVolume.VolumeGroup!.SeriesId);
        Assert.Null(updatedVolume.VolumeGroup.Number);
    }

    [Fact]
    public async Task CreateVolumeGroupAndRelinkAsync_CreatesNewSeriesWithSelectedPublisher()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new TestDbContextFactory(options);
        var country = new Country
        {
            Id = Guid.NewGuid(),
            Name = "Test Country",
            CountryCode = "TC",
            FlagUrl = "flag.svg"
        };
        var publisher = new Publisher
        {
            Id = Guid.NewGuid(),
            Name = "Test Publisher",
            CountryId = country.Id,
            Country = country
        };
        var sourceSeries = new Series { Id = Guid.NewGuid(), Title = "Source Series" };
        var sourceGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 1, SeriesId = sourceSeries.Id, Series = sourceSeries };
        var volume = CreateVolume(sourceGroup, "Variant", true);

        await using (var context = factory.CreateDbContext())
        {
            context.Volumes.Add(volume);
            context.Publishers.Add(publisher);
            await context.SaveChangesAsync();
        }

        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(),
            factory,
            Mock.Of<IImageManager>());

        var moved = await service.CreateVolumeGroupAndRelinkAsync(
            volume.Id,
            new VolumeGroupMoveRequestDto
            {
                NewSeriesTitle = "New Series",
                PublisherId = publisher.Id,
                Number = 3
            },
            "admin");

        Assert.True(moved);
        await using var verifyContext = factory.CreateDbContext();
        var updatedVolume = await verifyContext.Volumes
            .Include(item => item.VolumeGroup)
                .ThenInclude(group => group!.Series)
            .SingleAsync(item => item.Id == volume.Id);
        Assert.Equal("New Series", updatedVolume.VolumeGroup!.Series!.Title);
        Assert.Equal(publisher.Id, updatedVolume.VolumeGroup.Series.PublisherId);
        Assert.Equal(3, updatedVolume.VolumeGroup.Number);
        Assert.Equal(SeriesType.Unknown, updatedVolume.VolumeGroup.Series.Type);
        Assert.Equal(SeriesStatus.Unknown, updatedVolume.VolumeGroup.Series.Status);
    }

    private static Volume CreateVolume(VolumeGroup group, string title, bool isPublished)
    {
        return new Volume
        {
            Id = Guid.NewGuid(),
            PublicId = Guid.NewGuid().ToString(),
            Title = title,
            CoverImageUrlSmall = $"images/{title}.jpg",
            PurchaseUrl = $"https://example.com/{Guid.NewGuid()}",
            ReleaseDate = DateTimeOffset.UtcNow,
            VolumeGroup = group,
            VolumeGroupId = group.Id,
            IsPublishedOnSite = isPublished,
            CreatedBy = "TestSystem"
        };
    }
}
