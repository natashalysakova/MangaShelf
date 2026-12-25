using MangaShelf.BL.Services;
using MangaShelf.BL.Dto;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL;
using MangaShelf.DAL.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using System.Data.Common;
using Xunit;

namespace MangaShelf.Tests;

public class VolumeServiceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PageQueries_TranslateToSingleMySqlCommand(bool statsQuery)
    {
        var interceptor = new CaptureCommandInterceptor();
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseMySql("Server=localhost;Database=unused;User ID=unused", ServerVersion.Parse("8.0"))
            .AddInterceptors(new SuppressConnectionInterceptor(), interceptor)
            .Options;
        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(), new TestDbContextFactory(options), Mock.Of<IImageManager>());

        await Assert.ThrowsAsync<QueryCapturedException>(async () =>
        {
            if (statsQuery)
                await service.GetVolumeStats(Guid.NewGuid());
            else
                await service.GetVolumeVariants(Guid.NewGuid());
        });

        var sql = Assert.Single(interceptor.Commands);
        if (statsQuery)
        {
            Assert.Contains("COUNT(", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("JOIN `Ownership`", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("JOIN `Reading`", sql, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.Contains("SELECT", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("VolumeGroupId", sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("IsPublishedOnSite", sql, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task GetVolumeStats_CountsOnlyMatchingNonDeletedRecords()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new TestDbContextFactory(options);
        var series = new Series { Id = Guid.NewGuid(), Title = "Stats Series" };
        var group = new VolumeGroup { Id = Guid.NewGuid(), SeriesId = series.Id, Series = series };
        var volume = CreateVolume(group, "Volume", true);
        volume.AvgRating = 4.5;
        volume.Owners = [
            new Ownership { Status = VolumeStatus.Own },
            new Ownership { Status = VolumeStatus.Own },
            new Ownership { Status = VolumeStatus.Gone },
            new Ownership { Status = VolumeStatus.Preorder },
            new Ownership { Status = VolumeStatus.Wishlist },
            new Ownership { Status = VolumeStatus.Own, IsDeleted = true }
        ];
        volume.Readers = [
            new Reading { Status = ReadingStatus.Reading },
            new Reading { Status = ReadingStatus.Completed },
            new Reading { Status = ReadingStatus.OnHold }
        ];
        volume.Likes = [
            new Likes { Status = LikeStatus.Liked },
            new Likes { Status = LikeStatus.Disliked },
            new Likes { Status = LikeStatus.Liked, IsDeleted = true }
        ];

        await using (var context = factory.CreateDbContext())
        {
            context.Volumes.Add(volume);
            await context.SaveChangesAsync();
        }

        var service = new VolumeService(Mock.Of<ILogger<VolumeService>>(), factory, Mock.Of<IImageManager>());

        var stats = await service.GetVolumeStats(volume.Id);

        Assert.Equal(1, stats.OwnersCount);
        Assert.Equal(1, stats.PreordersCount);
        Assert.Equal(1, stats.WishlistsCount);
        Assert.Equal(1, stats.ReadersCount);
        Assert.Equal(1, stats.CompletedCount);
        Assert.Equal(1, stats.LikesCount);
        Assert.Equal(4.5, stats.AvgRating);
    }

    [Fact]
    public async Task GetVolumeStats_WhenVolumeDoesNotExist_Throws()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var service = new VolumeService(
            Mock.Of<ILogger<VolumeService>>(), new TestDbContextFactory(options), Mock.Of<IImageManager>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetVolumeStats(Guid.NewGuid()));
    }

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
        Assert.False(await verifyContext.VolumeGroups.AnyAsync(group => group.Id == sourceGroup.Id));
    }

    [Fact]
    public async Task RelinkVolumeVariantAsync_KeepsSourceGroupWhenOtherVariantsRemain()
    {
        var options = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var factory = new TestDbContextFactory(options);
        var series = new Series { Id = Guid.NewGuid(), Title = "Relink Series" };
        var sourceGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 1, SeriesId = series.Id, Series = series };
        var targetGroup = new VolumeGroup { Id = Guid.NewGuid(), Number = 2, SeriesId = series.Id, Series = series };
        var volume = CreateVolume(sourceGroup, "Variant", true);
        var remainingVariant = CreateVolume(sourceGroup, "Remaining Variant", true);

        await using (var context = factory.CreateDbContext())
        {
            context.Volumes.AddRange(volume, remainingVariant);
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
        Assert.True(await verifyContext.VolumeGroups.AnyAsync(group => group.Id == sourceGroup.Id));
        var unchangedVariant = await verifyContext.Volumes.SingleAsync(item => item.Id == remainingVariant.Id);
        Assert.Equal(sourceGroup.Id, unchangedVariant.VolumeGroupId);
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
        Assert.False(await verifyContext.VolumeGroups.AnyAsync(group => group.Id == sourceGroup.Id));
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

    private sealed class QueryCapturedException : Exception;

    private sealed class SuppressConnectionInterceptor : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
            DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(InterceptionResult.Suppress());
    }

    private sealed class CaptureCommandInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override DbCommand CommandInitialized(CommandEndEventData eventData, DbCommand result)
        {
            Commands.Add(result.CommandText);
            throw new QueryCapturedException();
        }
    }
}
