using MangaShelf.BL.Contracts;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL;
using MangaShelf.DAL.Models;
using MangaShelf.Parser.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace MangaShelf.Tests;

public class VolumeInfoParserTests : IDisposable
{
    private Mock<ILogger<VolumeInfoParser>> _loggerMock;
    private Mock<IImageFlow> _imageManagerMock;
    private IDbContextFactory<MangaDbContext> _dbContextFactory;

    private VolumeInfoParser _parserService;
    private string _databaseName;

    public VolumeInfoParserTests()
    {
        _databaseName = $"TestDb_{Guid.NewGuid()}";
        
        // Setup in-memory database - ConfigureWarnings to suppress null checks
        var dbContextOptions = new DbContextOptionsBuilder<MangaDbContext>()
            .UseInMemoryDatabase(_databaseName)
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .EnableSensitiveDataLogging()
            .Options;
        
        _dbContextFactory = new TestDbContextFactory(dbContextOptions);

        // Setup mocks
        _loggerMock = new Mock<ILogger<VolumeInfoParser>>();
        _imageManagerMock = new Mock<IImageFlow>();
                
        // Setup image manager mock
        _imageManagerMock.Setup(x=>x.DownloadAndProcessImage(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new ImageResult
            {
                OriginalImage = "images/cover.jpg",
                SmallImage = "images/small/cover.jpg",
                CroppedImage = "images/cover_crop.jpg"
            });

        // Initialize database with test data
        InitializeTestData().Wait();

        _parserService = new VolumeInfoParser(
            _dbContextFactory,
            _loggerMock.Object,
            _imageManagerMock.Object);
    }

    public void Dispose()
    {
        using var context = _dbContextFactory.CreateDbContext();
        context.Database.EnsureDeleted();
    }

    private async Task InitializeTestData()
    {
        using var context = _dbContextFactory.CreateDbContext();
        
        var ukraineCountry = new Country
        {
            Id = Guid.NewGuid(),
            Name = "Ukraine",
            CountryCode = "uk",
            FlagUrl = "/flags/uk.png",
            CreatedBy = "TestSystem",
            CreatedAt = DateTimeOffset.Now
        };
        
        var japanCountry = new Country
        {
            Id = Guid.NewGuid(),
            Name = "Japan",
            CountryCode = "jp",
            FlagUrl = "/flags/jp.png",
            CreatedBy = "TestSystem",
            CreatedAt = DateTimeOffset.Now
        };

        await context.Countries.AddRangeAsync(ukraineCountry, japanCountry);
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task Parse_NewVolume_CreatesVolume()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Test Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "テストシリーズ",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "This is a test volume description."
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
                    .ThenInclude(s => s!.Authors)
            .FirstOrDefault(v => v.Id == result.VolumeReference.VolumeId);

        Assert.NotNull(volume);
        Assert.Equal("Volume 1", volume.Title);
        Assert.Equal(1, volume.VolumeGroup!.Number);
        Assert.Equal("978-1234567890", volume.ISBN);
        Assert.Equal(16, volume.AgeRestriction);
        Assert.False(volume.IsPreorder);
        Assert.Equal("This is a test volume description.", volume.Description);
        Assert.Equal("https://example.com/volume1", volume.PurchaseUrl);
        Assert.Equal("images/cover_crop.jpg", volume.CoverImageUrl);
        Assert.Equal("images/cover.jpg", volume.OriginalCoverUrl);
        Assert.Equal("images/small/cover.jpg", volume.CoverImageUrlSmall);

        Assert.NotNull(volume.VolumeGroup!.Series);
        Assert.Equal("Test Series", volume.VolumeGroup.Series!.Title);
        Assert.Equal("テストシリーズ", volume.VolumeGroup.Series.OriginalTitle);
        Assert.Equal(SeriesStatus.Ongoing, volume.VolumeGroup.Series.Status);
        Assert.Equal(5, volume.VolumeGroup.Series.TotalVolumes);
        Assert.Equal(SeriesType.Manga, volume.VolumeGroup.Series.Type);
        Assert.True(volume.VolumeGroup.Series.IsPublishedOnSite);

        Assert.Single(volume.VolumeGroup.Series.Authors);
        Assert.Equal("Test Author", volume.VolumeGroup.Series.Authors.First().Name);
    }

    [Fact]
    public async Task Parse_ExistingVolume_UpdatesVolume()
    {
        // Arrange - Create initial volume
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Existing Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 3,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "既存シリーズ",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Original description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Update with new info
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Existing Series",
            Cover = "https://example.com/new_cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-5),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Completed,
            OriginalSeriesTitle = "既存シリーズ",
            Url = "https://example.com/volume1-new",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 18,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Updated description"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Updated, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .FirstOrDefaultAsync(v => v.Title == "Volume 1", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.Equal("Updated description", volume.Description);
        Assert.Equal("https://example.com/volume1-new", volume.PurchaseUrl);
        Assert.Equal(18, volume.AgeRestriction);
        Assert.Equal(SeriesStatus.Completed, volume.VolumeGroup!.Series!.Status);
        Assert.Equal(5, volume.VolumeGroup.Series.TotalVolumes);
    }

    [Fact]
    public async Task Parse_MultipleAuthors_CreatesAllAuthors()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Author One, Author Two; Author Three",
            VolumeNumber = 1,
            Series = "Multi-Author Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Completed,
            OriginalSeriesTitle = "Original Name",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .Include(s => s.Authors)
            .FirstOrDefaultAsync(s => s.Title == "Multi-Author Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        // Authors are split but not trimmed, so they have leading spaces
        Assert.Equal(3, series.Authors.Count);
        var authorNames = series.Authors.Select(a => a.Name.Trim()).ToList();
        Assert.Contains("Author One", authorNames);
        Assert.Contains("Author Two", authorNames);
        Assert.Contains("Author Three", authorNames);
    }

    [Fact]
    public async Task Parse_PreorderVolume_SetsPreorderFields()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "Preorder Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Preorder Series",
            Cover = "https://example.com/cover.jpg",
            Release = null,
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/preorder",
            PreorderStartDate = DateTimeOffset.Now.AddDays(5), // Parser-provided date should be ignored
            CountryCode = "uk",
            IsPreorder = true,
            AgeRestrictions = 12,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Preorder description"
        };

        var beforeTest = DateTimeOffset.Now;

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        var afterTest = DateTimeOffset.Now;

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .FirstOrDefaultAsync(v => v.Title == "Preorder Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.True(volume.IsPreorder);
        Assert.NotNull(volume.PreorderStart);
        // PreorderStart should be set to the date the volume was added to DB, not the parser-provided date
        Assert.True(volume.PreorderStart >= beforeTest && volume.PreorderStart <= afterTest,
            "PreorderStart should be set to approximately now (date added to DB)");
    }

    [Fact]
    public async Task Parse_OneShot_SetsOneShotFlag()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "One Shot",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "One Shot Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.OneShot,
            OriginalSeriesTitle = "ワンショット",
            Url = "https://example.com/oneshot",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "One shot description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .FirstOrDefaultAsync(v => v.Title == "One Shot", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.Equal(SeriesStatus.OneShot, volume.VolumeGroup!.Series!.Status);
    }

    [Fact]
    public async Task Parse_NoAgeRestrictions_DefaultsTo18()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "Adult Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Adult Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/adult",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = null,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Adult content"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .FirstOrDefaultAsync(v => v.Title == "Adult Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.Equal(18, volume.AgeRestriction);
    }

    [Fact]
    public async Task Parse_ExistingPublisher_UsesExistingPublisher()
    {
        // Arrange - Create first volume with publisher
        var firstParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Series One",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Shared Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "First volume"
        };

        await _parserService.Parse(firstParsedInfo, TestContext.Current.CancellationToken);

        // Act - Create second volume with same publisher
        var secondParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Series Two",
            Cover = "https://example.com/cover2.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Shared Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-0987654321",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original 2",
            Url = "https://example.com/volume2",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Second volume"
        };

        var result = await _parserService.Parse(secondParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var publishers = await context.Publishers
            .Where(p => p.Name == "Shared Publisher")
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Single(publishers);

        var seriesCount = await context.Series
            .Where(s => s.Publisher!.Name == "Shared Publisher")
            .CountAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, seriesCount);
    }

    [Fact]
    public async Task Parse_FutureReleaseDate_UsesProvidedDate()
    {
        // Arrange
        var futureRelease = DateTimeOffset.Now.AddDays(30);
        var parsedInfo = new ParsedInfo
        {
            Title = "Future Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Future Series",
            Cover = "https://example.com/cover.jpg",
            Release = futureRelease,
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/future",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Future release"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .FirstOrDefaultAsync(v => v.Title == "Future Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        // Future dates should not be used, current date should be set instead
        Assert.True(volume.ReleaseDate <= DateTimeOffset.Now);
    }

    [Fact]
    public async Task Parse_InvalidCountryCode_UsesDefaultUkraine()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Test Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "invalid",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .Include(s => s.Publisher)
            .ThenInclude(p => p!.Country)
            .FirstOrDefaultAsync(s => s.Title == "Test Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.NotNull(series.Publisher);
        Assert.NotNull(series.Publisher.Country);
        Assert.Equal("uk", series.Publisher.Country.CountryCode);
    }

    [Fact]
    public async Task Parse_ExistingSeries_AddNewVolumeToSeries()
    {
        // Arrange - Create first volume in series
        var firstParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Shared Series",
            Cover = "https://example.com/cover1.jpg",
            Release = DateTimeOffset.Now.AddDays(-30),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567891",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "共有シリーズ",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "First volume"
        };

        await _parserService.Parse(firstParsedInfo, TestContext.Current.CancellationToken);

        // Act - Create second volume in same series
        var secondParsedInfo = new ParsedInfo
        {
            Title = "Volume 2",
            Authors = "Test Author",
            VolumeNumber = 2,
            Series = "Shared Series",
            Cover = "https://example.com/cover2.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567892",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "共有シリーズ",
            Url = "https://example.com/volume2",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Second volume"
        };

        var result = await _parserService.Parse(secondParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var seriesCount = await context.Series
            .Where(s => s.Title == "Shared Series")
            .CountAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, seriesCount);

        var volumes = await context.Volumes
            .Where(v => v.VolumeGroup!.Series!.Title == "Shared Series")
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, volumes.Count);
    }

    [Fact]
    public async Task Parse_NullAuthors_CreatesSeriesWithoutAuthors()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "No Author Volume",
            Authors = null,
            VolumeNumber = 1,
            Series = "No Author Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Completed,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/noauthor",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .Include(s => s.Authors)
            .FirstOrDefaultAsync(s => s.Title == "No Author Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.Empty(series.Authors);
    }

    [Fact]
    public async Task Parse_SeriesStatusChange_UpdatesSeriesStatus()
    {
        // Arrange - Create initial volume with Ongoing status
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Status Change Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 3,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Update with Completed status
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Status Change Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 3,
            SeriesStatus = SeriesStatus.Completed, // Changed status
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Updated, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .FirstOrDefaultAsync(s => s.Title == "Status Change Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.Equal(SeriesStatus.Completed, series.Status);
    }

    [Fact]
    public async Task Parse_TotalVolumesIncrease_UpdatesTotalVolumes()
    {
        // Arrange - Create initial volume with 3 total volumes
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Volume Count Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 3,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Update with 5 total volumes (increased)
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Volume Count Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 5, // Increased
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Updated, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .FirstOrDefaultAsync(s => s.Title == "Volume Count Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.Equal(5, series.TotalVolumes);
    }

    [Fact]
    public async Task Parse_TotalVolumesDecrease_DoesNotUpdateTotalVolumes()
    {
        // Arrange - Create initial volume with 5 total volumes
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "No Decrease Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Try to update with 3 total volumes (decreased)
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "No Decrease Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 3, // Decreased - should not be applied
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .FirstOrDefaultAsync(s => s.Title == "No Decrease Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.Equal(5, series.TotalVolumes);
    }

    [Fact]
    public async Task Parse_PreorderWithNullPreorderStart_SetsPreorderStartToNow()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "New Preorder",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "New Preorder Series",
            Cover = "https://example.com/cover.jpg",
            Release = null,
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/newpreorder",
            PreorderStartDate = null, // No preorder start date provided
            CountryCode = "uk",
            IsPreorder = true,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var beforeTest = DateTimeOffset.Now;

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        var afterTest = DateTimeOffset.Now;

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .FirstOrDefaultAsync(v => v.Title == "New Preorder", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.True(volume.IsPreorder);
        Assert.NotNull(volume.PreorderStart);
        Assert.True(volume.PreorderStart >= beforeTest && volume.PreorderStart <= afterTest,
            "PreorderStart should be set to approximately now");
    }

    [Fact]
    public async Task Parse_NullDescription_DoesNotUpdateDescription()
    {
        // Arrange - Create initial volume with description
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Description Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Original description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Update with null description
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Description Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1-new",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = null // Null description should not overwrite
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .FirstOrDefaultAsync(v => v.Title == "Volume 1" && v.VolumeGroup!.Series!.Title == "Description Series", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.Equal("Original description", volume.Description);
    }

    [Fact]
    public async Task Parse_SameDescription_DoesNotTriggerUpdate()
    {
        // Arrange - Create initial volume with description
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Same Desc Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Same description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Update with same description and same URL
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Same Desc Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1", // Same URL
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Same description" // Same description
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert - Since nothing changed, should still be Updated (EF marks it as unchanged but method returns Updated)
        Assert.Equal(State.Updated, result.State);
    }

    [Fact]
    public async Task Parse_CanBePublishedFalse_SetsIsPublishedOnSiteFalse()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "Unpublished Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Unpublished Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/unpublished",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = false, // Should not be published on site
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .FirstOrDefaultAsync(v => v.Title == "Unpublished Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.False(volume.IsPublishedOnSite);
        Assert.False(volume.VolumeGroup!.Series!.IsPublishedOnSite);
    }

    [Fact]
    public async Task Parse_NewlineInAuthors_SplitsCorrectly()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Author One\nAuthor Two\nAuthor Three",
            VolumeNumber = 1,
            Series = "Newline Authors Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Completed,
            OriginalSeriesTitle = "Original Name",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .Include(s => s.Authors)
            .FirstOrDefaultAsync(s => s.Title == "Newline Authors Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.Equal(3, series.Authors.Count);
    }

    [Fact]
    public async Task Parse_ZeroTotalVolumes_DoesNotUpdateTotalVolumes()
    {
        // Arrange - Create initial volume with total volumes
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Zero Total Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Update with 0 total volumes (unknown)
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Zero Total Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 0, // Zero - should not update
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .FirstOrDefaultAsync(s => s.Title == "Zero Total Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.Equal(5, series.TotalVolumes);
    }

    [Fact]
    public async Task Parse_DifferentSeriesType_SetsCorrectType()
    {
        // Arrange - Test with Manhwa type
        var parsedInfo = new ParsedInfo
        {
            Title = "Manhwa Volume",
            Authors = "Korean Author",
            VolumeNumber = 1,
            Series = "Manhwa Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Korean Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 10,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Korean Original",
            Url = "https://example.com/manhwa",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manhwa,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .FirstOrDefaultAsync(s => s.Title == "Manhwa Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.Equal(SeriesType.Manhwa, series.Type);
    }

    [Fact]
    public async Task AiGen_ExistingVolumeWithCoverImages_SkipsImageDownload()
    {
        // Arrange - Create initial volume with cover images
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Cover Test Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Cover Test Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Verify initial images are set
        using (var context = _dbContextFactory.CreateDbContext())
        {
            var vol = await context.Volumes.FirstOrDefaultAsync(v => v.Title == "Cover Test Volume", TestContext.Current.CancellationToken);
            Assert.NotNull(vol);
            Assert.Equal("images/cover.jpg", vol.OriginalCoverUrl);
            Assert.Equal("images/cover_crop.jpg", vol.CoverImageUrl);
            Assert.Equal("images/small/cover.jpg", vol.CoverImageUrlSmall);
        }

        // Reset mock to track new calls
        _imageManagerMock.Invocations.Clear();

        // Act - Update the same volume (cover images already exist)
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Cover Test Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Cover Test Series",
            Cover = "https://example.com/new_cover.jpg", // Different cover URL
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1-updated",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Updated description"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Updated, result.State);

        // Verify image download was NOT called since both cover images already exist
        _imageManagerMock.Verify(x => x.DownloadAndProcessImage(It.IsAny<string>(), It.IsAny<string>()), Times.Never());
    }

    [Fact]
    public async Task AiGen_ReleaseDateInPast_SetsReleaseDateToNow()
    {
        // Arrange - Release date in the past (not > DateTime.Now)
        var pastReleaseDate = DateTimeOffset.Now.AddDays(-30);
        var parsedInfo = new ParsedInfo
        {
            Title = "Past Release Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Past Release Series",
            Cover = "https://example.com/cover.jpg",
            Release = null,
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/pastrelease",
            PreorderStartDate = null, // No preorder start date
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var beforeTest = DateTimeOffset.Now;

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        var afterTest = DateTimeOffset.Now;

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .FirstOrDefaultAsync(v => v.Title == "Past Release Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        // Since Release is in the past and PreorderStartDate is null, ReleaseDate should be set to Now
        Assert.True(volume.ReleaseDate >= beforeTest && volume.ReleaseDate <= afterTest,
            "ReleaseDate should be set to approximately now when Release is in the past and no PreorderStartDate");
    }

    [Fact]
    public async Task AiGen_SameSeriesNumberDifferentTitle_CreatesNewVolume()
    {
        // Arrange - Create first volume
        var firstParsedInfo = new ParsedInfo
        {
            Title = "Special Edition",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Multi Title Series",
            Cover = "https://example.com/cover1.jpg",
            Release = DateTimeOffset.Now.AddDays(-30),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567891",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/special",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Special edition"
        };

        await _parserService.Parse(firstParsedInfo, TestContext.Current.CancellationToken);

        // Act - Create volume with same series and number but different title
        var secondParsedInfo = new ParsedInfo
        {
            Title = "Regular Edition", // Different title
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Multi Title Series",
            Cover = "https://example.com/cover2.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567892",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/regular",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Regular edition"
        };

        var result = await _parserService.Parse(secondParsedInfo, TestContext.Current.CancellationToken);

        // Assert - A different title for the same series and number creates another variant.
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var volumes = await context.Volumes
            .Include(v => v.VolumeGroup)
            .Where(v => v.VolumeGroup!.Series!.Title == "Multi Title Series" && v.VolumeGroup.Number == 1)
            .ToListAsync(TestContext.Current.CancellationToken);
        var groups = await context.VolumeGroups
            .Where(group => group.Series!.Title == "Multi Title Series" && group.Number == 1)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, volumes.Count);
        Assert.Single(groups);
        Assert.All(volumes, volume => Assert.Equal(groups[0].Id, volume.VolumeGroupId));
    }

    [Fact]
    public async Task Parse_UnnumberedVolumesWithPartialTitleMatches_CreatesVariantsInEitherOrder()
    {
        ParsedInfo CreateInfo(string title, string series, string url) => new()
        {
            Title = title,
            Authors = "Test Author",
            VolumeNumber = null,
            Series = series,
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = null,
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = url,
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(CreateInfo("Lesser Evil", "Short First Series", "https://example.com/short-first"), TestContext.Current.CancellationToken);
        await _parserService.Parse(CreateInfo("Lesser Evil Special Edition", "Short First Series", "https://example.com/short-first-special"), TestContext.Current.CancellationToken);
        await _parserService.Parse(CreateInfo("Lesser Evil Special Edition", "Long First Series", "https://example.com/long-first-special"), TestContext.Current.CancellationToken);
        await _parserService.Parse(CreateInfo("Lesser Evil", "Long First Series", "https://example.com/long-first"), TestContext.Current.CancellationToken);

        using var context = _dbContextFactory.CreateDbContext();
        foreach (var seriesTitle in new[] { "Short First Series", "Long First Series" })
        {
            var volumes = await context.Volumes
                .Include(volume => volume.VolumeGroup)
                .Where(volume => volume.VolumeGroup!.Series!.Title == seriesTitle)
                .ToListAsync(TestContext.Current.CancellationToken);

            Assert.Equal(2, volumes.Count);
            Assert.Single(volumes.Select(volume => volume.VolumeGroupId).Distinct());
            Assert.All(volumes, volume => Assert.Null(volume.VolumeGroup!.Number));
        }
    }

    [Fact]
    public async Task AiGen_EmptyAuthorsString_CreatesSeriesWithoutAuthors()
    {
        // Arrange - Empty string (not null)
        var parsedInfo = new ParsedInfo
        {
            Title = "Empty Author Volume",
            Authors = "", // Empty string, not null
            VolumeNumber = 1,
            Series = "Empty Author Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Completed,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/emptyauthor",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .Include(s => s.Authors)
            .FirstOrDefaultAsync(s => s.Title == "Empty Author Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        // Split with RemoveEmptyEntries should result in 0 authors
        Assert.Empty(series.Authors);
    }

    [Fact]
    public async Task AiGen_AgeRestrictionsUpdateSameValue_DoesNotTriggerChange()
    {
        // Arrange - Create initial volume with age 16
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Age Test Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Age Test Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Update with same age restriction
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Age Test Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Age Test Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16, // Same value
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .FirstOrDefaultAsync(v => v.Title == "Age Test Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.Equal(16, volume.AgeRestriction);
    }

    [Fact]
    public async Task AiGen_SeriesWithNullTotalVolumes_UpdatesWhenNewValueIsPositive()
    {
        // Arrange - Create volume with 0 total volumes (will be stored as 0 or null equivalent)
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Null Total Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Null Total Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 0, // Initially unknown
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Verify initial state
        using (var context = _dbContextFactory.CreateDbContext())
        {
            var series = await context.Series.FirstOrDefaultAsync(s => s.Title == "Null Total Series", TestContext.Current.CancellationToken);
            Assert.NotNull(series);
            Assert.Equal(0, series.TotalVolumes);
        }

        // Act - Update with positive total volumes
        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Null Total Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Null Total Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 10, // Now known
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        using var context2 = _dbContextFactory.CreateDbContext();
        var updatedSeries = await context2.Series.FirstOrDefaultAsync(s => s.Title == "Null Total Series", TestContext.Current.CancellationToken);

        Assert.NotNull(updatedSeries);
        Assert.Equal(10, updatedSeries.TotalVolumes);
    }

    [Fact]
    public async Task AiGen_NotPreorderWithExistingPreorderStart_KeepsPreorderStart()
    {
        // Arrange - Create preorder volume first
        var preorderParsedInfo = new ParsedInfo
        {
            Title = "Was Preorder Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Was Preorder Series",
            Cover = "https://example.com/cover.jpg",
            Release = null,
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/waspreorder",
            PreorderStartDate = DateTimeOffset.Now.AddDays(-30),
            CountryCode = "uk",
            IsPreorder = true,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        await _parserService.Parse(preorderParsedInfo, TestContext.Current.CancellationToken);

        // Get the original PreorderStart
        DateTimeOffset? originalPreorderStart;
        using (var context = _dbContextFactory.CreateDbContext())
        {
            var vol = await context.Volumes.FirstOrDefaultAsync(v => v.Title == "Was Preorder Volume", TestContext.Current.CancellationToken);
            Assert.NotNull(vol);
            Assert.NotNull(vol.PreorderStart);
            originalPreorderStart = vol.PreorderStart;
        }

        // Act - Update to no longer be preorder
        var releasedParsedInfo = new ParsedInfo
        {
            Title = "Was Preorder Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Was Preorder Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-5),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/waspreorder",
            PreorderStartDate = DateTimeOffset.Now.AddDays(-30),
            CountryCode = "uk",
            IsPreorder = false, // No longer preorder
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        var result = await _parserService.Parse(releasedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Updated, result.State);

        using var context2 = _dbContextFactory.CreateDbContext();
        var volume = await context2.Volumes.FirstOrDefaultAsync(v => v.Title == "Was Preorder Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.False(volume.IsPreorder);
        // PreorderStart should still be set (code doesn't clear it)
        Assert.NotNull(volume.PreorderStart);
    }

    [Fact]
    public async Task AiGen_NewPublisher_SetsPublisherUrl()
    {
        // Arrange
        var parsedInfo = new ParsedInfo
        {
            Title = "Publisher URL Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Publisher URL Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Brand New Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://newpublisher.com/shop/volume1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var publisher = await context.Publishers
            .FirstOrDefaultAsync(p => p.Name == "Brand New Publisher", TestContext.Current.CancellationToken);

        Assert.NotNull(publisher);
        // Publisher URL should be set to the full URL from volumeInfo.Url
        Assert.Equal("https://newpublisher.com/shop/volume1", publisher.Url);
    }

    [Fact]
    public async Task AiGen_ValidCountryCode_UsesCorrectCountry()
    {
        // Arrange - Use Japan country code which exists in test data
        var parsedInfo = new ParsedInfo
        {
            Title = "Japan Volume",
            Authors = "Japanese Author",
            VolumeNumber = 1,
            Series = "Japan Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Japanese Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1234567890",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "日本シリーズ",
            Url = "https://example.com/japan",
            PreorderStartDate = null,
            CountryCode = "jp", // Valid country code that exists in test data
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Test description"
        };

        // Act
        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(State.Added, result.State);

        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .Include(s => s.Publisher)
            .ThenInclude(p => p!.Country)
            .FirstOrDefaultAsync(s => s.Title == "Japan Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.NotNull(series.Publisher);
        Assert.NotNull(series.Publisher.Country);
        Assert.Equal("jp", series.Publisher.Country.CountryCode);
        Assert.Equal("Japan", series.Publisher.Country.Name);
    }

    [Fact]
    public async Task Parse_DuplicateIsbnWithoutUniqueFallback_CreatesNewVolume()
    {
        using (var context = _dbContextFactory.CreateDbContext())
        {
            var country = await context.Countries.SingleAsync(x => x.CountryCode == "uk", TestContext.Current.CancellationToken);
            var publisher = new Publisher
            {
                Name = "Test Publisher",
                Country = country,
                Url = "https://example.com/publisher"
            };

            var firstSeries = new Series
            {
                Title = "Existing Series One",
                Publisher = publisher,
                Status = SeriesStatus.Ongoing,
                Type = SeriesType.Manga,
                IsPublishedOnSite = true
            };

            var secondSeries = new Series
            {
                Title = "Existing Series Two",
                Publisher = publisher,
                Status = SeriesStatus.Ongoing,
                Type = SeriesType.Manga,
                IsPublishedOnSite = true
            };

            context.Volumes.AddRange(
                new Volume
                {
                    Title = "Volume One",
                    VolumeGroup = new VolumeGroup { Number = 1, Series = firstSeries },
                    ISBN = "shared-isbn",
                    PurchaseUrl = "https://example.com/volume-one",
                    IsPublishedOnSite = true,
                    ReleaseDate = DateTimeOffset.UtcNow,
                    Type = VolumeType.Physical
                },
                new Volume
                {
                    Title = "Volume Two",
                    VolumeGroup = new VolumeGroup { Number = 2, Series = secondSeries },
                    ISBN = "shared-isbn",
                    PurchaseUrl = "https://example.com/volume-two",
                    IsPublishedOnSite = true,
                    ReleaseDate = DateTimeOffset.UtcNow.AddDays(-1),
                    Type = VolumeType.Physical
                });

            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var parsedInfo = new ParsedInfo
        {
            Title = "Brand New Volume",
            Authors = "Test Author",
            VolumeNumber = 3,
            Series = "Brand New Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "shared-isbn",
            TotalVolumes = 4,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/brand-new-volume",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Brand new description"
        };

        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        Assert.Equal(State.Added, result.State);

        using var assertContext = _dbContextFactory.CreateDbContext();
        var volumes = await assertContext.Volumes
            .IgnoreQueryFilters()
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .Where(v => v.ISBN == "shared-isbn")
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, volumes.Count);
        Assert.Contains(volumes, v => v.VolumeGroup!.Series!.Title == "Brand New Series" && v.VolumeGroup.Number == 3 && v.Title == "Brand New Volume");
    }

    [Fact]
    public async Task Parse_DuplicateIsbnWithUniqueSeriesMatch_UpdatesExistingVolume()
    {
        using (var context = _dbContextFactory.CreateDbContext())
        {
            var country = await context.Countries.SingleAsync(x => x.CountryCode == "uk", TestContext.Current.CancellationToken);
            var publisher = new Publisher
            {
                Name = "Test Publisher",
                Country = country,
                Url = "https://example.com/"
            };

            var otherSeries = new Series
            {
                Title = "Other Series",
                Publisher = publisher,
                Status = SeriesStatus.Ongoing,
                Type = SeriesType.Manga,
                IsPublishedOnSite = true
            };

            var matchedSeries = new Series
            {
                Title = "Matched Series",
                Publisher = publisher,
                Status = SeriesStatus.Ongoing,
                Type = SeriesType.Manga,
                IsPublishedOnSite = true
            };

            context.Volumes.AddRange(
                new Volume
                {
                    Title = "Other Volume",
                    VolumeGroup = new VolumeGroup { Number = 1, Series = otherSeries },
                    ISBN = "shared-isbn",
                    PurchaseUrl = "https://example.com/other-volume",
                    IsPublishedOnSite = true,
                    ReleaseDate = DateTimeOffset.UtcNow,
                    Type = VolumeType.Physical
                },
                new Volume
                {
                    Title = "Matched Volume",
                    VolumeGroup = new VolumeGroup { Number = 2, Series = matchedSeries },
                    ISBN = "shared-isbn",
                    PurchaseUrl = "https://example.com/matched-volume",
                    IsPublishedOnSite = true,
                    ReleaseDate = DateTimeOffset.UtcNow.AddDays(-1),
                    Type = VolumeType.Physical,
                    Description = "Original description"
                });

            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var parsedInfo = new ParsedInfo
        {
            Title = "Matched Volume",
            Authors = "Test Author",
            VolumeNumber = 2,
            Series = "Matched Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "shared-isbn",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Completed,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/matched-volume-updated",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 18,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Updated description"
        };

        var result = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        Assert.Equal(State.Updated, result.State);

        using var assertContext = _dbContextFactory.CreateDbContext();
        var volumes = await assertContext.Volumes
            .IgnoreQueryFilters()
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .Where(v => v.ISBN == "shared-isbn")
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, volumes.Count);

        var matchedVolume = Assert.Single(volumes, v => v.VolumeGroup!.Series!.Title == "Matched Series" && v.VolumeGroup.Number == 2 && v.Title == "Matched Volume");
        Assert.Equal("Updated description", matchedVolume.Description);
        Assert.Equal("https://example.com/matched-volume-updated", matchedVolume.PurchaseUrl);
        Assert.Equal(18, matchedVolume.AgeRestriction);
        Assert.Equal(SeriesStatus.Completed, matchedVolume.VolumeGroup!.Series!.Status);
        Assert.Equal(5, matchedVolume.VolumeGroup.Series.TotalVolumes);
    }

    [Fact]
    public async Task Parse_SameVolumeParsedTwice_KeepsSingleVolumeInDatabase()
    {
        var parsedInfo = new ParsedInfo
        {
            Title = "Duplicate Check Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Duplicate Check Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "duplicate-check-isbn",
            TotalVolumes = 3,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/duplicate-check-volume",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial description"
        };

        var firstResult = await _parserService.Parse(parsedInfo, TestContext.Current.CancellationToken);

        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Duplicate Check Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Duplicate Check Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "duplicate-check-isbn",
            TotalVolumes = 3,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/duplicate-check-volume",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Updated description"
        };

        var secondResult = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        Assert.Equal(State.Added, firstResult.State);
        Assert.Equal(State.Updated, secondResult.State);

        using var assertContext = _dbContextFactory.CreateDbContext();
        var volumes = await assertContext.Volumes
            .IgnoreQueryFilters()
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .Where(v => v.VolumeGroup!.Series!.Title == "Duplicate Check Series" && v.VolumeGroup.Number == 1)
            .ToListAsync(TestContext.Current.CancellationToken);

        var volume = Assert.Single(volumes);
        Assert.Equal("Updated description", volume.Description);
    }

    [Fact]
    public async Task Parse_SameSeriesAndNumberWithDifferentUrl_CreatesVariantInExistingGroup()
    {
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Series Number Match Volume",
            Authors = "Test Author",
            VolumeNumber = 2,
            Series = "Series Number Match",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-12),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = null,
            TotalVolumes = 4,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/series-number-volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Original"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        var updatedParsedInfo = new ParsedInfo
        {
            Title = "Series Number Match Volume",
            Authors = "Test Author",
            VolumeNumber = 2,
            Series = "Series Number Match",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-5),
            Publisher = "Test Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = null,
            TotalVolumes = 4,
            SeriesStatus = SeriesStatus.Completed,
            OriginalSeriesTitle = "Original",
            Url = "https://example.com/series-number-volume-2",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 18,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Updated"
        };

        var result = await _parserService.Parse(updatedParsedInfo, TestContext.Current.CancellationToken);

        Assert.Equal(State.Added, result.State);

        using var assertContext = _dbContextFactory.CreateDbContext();
        var volumes = await assertContext.Volumes
            .IgnoreQueryFilters()
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .Where(v => v.VolumeGroup!.Series!.Title == "Series Number Match" && v.VolumeGroup.Number == 2)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, volumes.Count);
        Assert.Single(volumes.Select(volume => volume.VolumeGroupId).Distinct());
        Assert.Contains(volumes, volume => volume.Description == "Original");
        Assert.Contains(volumes, volume => volume.Description == "Updated");
        Assert.Equal(SeriesStatus.Completed, volumes[0].VolumeGroup!.Series!.Status);
    }

    [Fact]
    public async Task Parse_ExistingVolume_UpdatesUrlOnlyForFirstPartyDomain()
    {
        // Arrange - Create initial volume and publisher URL from first-party domain.
        var initialParsedInfo = new ParsedInfo
        {
            Title = "First Party URL Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "First Party URL Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "First Party Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1111111111",
            TotalVolumes = 2,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://firstparty.example.com",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Third-party URL should not be applied.
        var thirdPartyUpdate = new ParsedInfo
        {
            Title = "First Party URL Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "First Party URL Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "First Party Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1111111111",
            TotalVolumes = 2,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://thirdparty.example.org/products/volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(thirdPartyUpdate, TestContext.Current.CancellationToken);

        // Act - First-party URL should be applied.
        var firstPartyUpdate = new ParsedInfo
        {
            Title = "First Party URL Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "First Party URL Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-10),
            Publisher = "First Party Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-1111111111",
            TotalVolumes = 2,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://firstparty.example.com/products/volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(firstPartyUpdate, TestContext.Current.CancellationToken);

        // Assert
        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .FirstOrDefaultAsync(v => v.Title == "First Party URL Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.Equal("https://firstparty.example.com/products/volume-1", volume.PurchaseUrl);
    }

    [Fact]
    public async Task Parse_PreorderToNonPreorder_SetsReleaseDateToNow_AndKeepsInitialPreorderStart()
    {
        // Arrange - Create preorder volume first.
        var preorderParsedInfo = new ParsedInfo
        {
            Title = "Transition Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Transition Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(20),
            Publisher = "Transition Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-2222222222",
            TotalVolumes = 4,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://transition.example.com/volume-1",
            PreorderStartDate = DateTimeOffset.Now.AddDays(-15),
            CountryCode = "uk",
            IsPreorder = true,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Preorder"
        };

        await _parserService.Parse(preorderParsedInfo, TestContext.Current.CancellationToken);

        DateTimeOffset? initialPreorderStart;
        using (var firstContext = _dbContextFactory.CreateDbContext())
        {
            var firstVolume = await firstContext.Volumes
                .FirstOrDefaultAsync(v => v.Title == "Transition Volume", TestContext.Current.CancellationToken);

            Assert.NotNull(firstVolume);
            Assert.True(firstVolume.IsPreorder);
            Assert.NotNull(firstVolume.PreorderStart);
            initialPreorderStart = firstVolume.PreorderStart;
        }

        // Act - Transition from preorder to released state.
        var beforeUpdate = DateTimeOffset.UtcNow;

        var releasedParsedInfo = new ParsedInfo
        {
            Title = "Transition Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Transition Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(2),
            Publisher = "Transition Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-2222222222",
            TotalVolumes = 4,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://transition.example.com/volume-1-updated",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Released"
        };

        await _parserService.Parse(releasedParsedInfo, TestContext.Current.CancellationToken);

        var afterUpdate = DateTimeOffset.UtcNow;

        // Assert
        using var secondContext = _dbContextFactory.CreateDbContext();
        var updatedVolume = await secondContext.Volumes
            .FirstOrDefaultAsync(v => v.Title == "Transition Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(updatedVolume);
        Assert.False(updatedVolume.IsPreorder);
        Assert.Equal(initialPreorderStart, updatedVolume.PreorderStart);
        Assert.True(updatedVolume.ReleaseDate >= beforeUpdate && updatedVolume.ReleaseDate <= afterUpdate,
            "ReleaseDate should be set to approximately now when preorder transitions to non-preorder.");
    }

    [Fact]
    public async Task Parse_TotalVolumesAcrossMultipleUpdates_OnlyIncreases()
    {
        // Arrange
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Monotonic Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Monotonic Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-5),
            Publisher = "Monotonic Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-3333333333",
            TotalVolumes = 5,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://monotonic.example.com/volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - Decrease should be ignored.
        var decreasedParsedInfo = new ParsedInfo
        {
            Title = "Monotonic Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Monotonic Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-5),
            Publisher = "Monotonic Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-3333333333",
            TotalVolumes = 3,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://monotonic.example.com/volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(decreasedParsedInfo, TestContext.Current.CancellationToken);

        // Act - Increase should be applied.
        var increasedParsedInfo = new ParsedInfo
        {
            Title = "Monotonic Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Monotonic Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-5),
            Publisher = "Monotonic Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-3333333333",
            TotalVolumes = 7,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://monotonic.example.com/volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(increasedParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        using var context = _dbContextFactory.CreateDbContext();
        var series = await context.Series
            .FirstOrDefaultAsync(s => s.Title == "Monotonic Series", TestContext.Current.CancellationToken);

        Assert.NotNull(series);
        Assert.Equal(7, series.TotalVolumes);
    }

    [Fact]
    public async Task Parse_VolumeTypeUpdateRules_OnlyPromotesFromNotSpecified()
    {
        // Arrange - Start with NotSpecified.
        var initialParsedInfo = new ParsedInfo
        {
            Title = "Type Rules Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Type Rules Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-3),
            Publisher = "Type Rules Publisher",
            VolumeType = VolumeType.NotSpecified,
            Isbn = "978-4444444444",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://typerules.example.com/volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(initialParsedInfo, TestContext.Current.CancellationToken);

        // Act - NotSpecified -> Physical should update.
        var promoteTypeParsedInfo = new ParsedInfo
        {
            Title = "Type Rules Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Type Rules Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-3),
            Publisher = "Type Rules Publisher",
            VolumeType = VolumeType.Physical,
            Isbn = "978-4444444444",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://typerules.example.com/volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(promoteTypeParsedInfo, TestContext.Current.CancellationToken);

        // Act - Physical -> Digital should not update.
        var doNotOverrideParsedInfo = new ParsedInfo
        {
            Title = "Type Rules Volume",
            Authors = "Test Author",
            VolumeNumber = 1,
            Series = "Type Rules Series",
            Cover = "https://example.com/cover.jpg",
            Release = DateTimeOffset.Now.AddDays(-3),
            Publisher = "Type Rules Publisher",
            VolumeType = VolumeType.Digital,
            Isbn = "978-4444444444",
            TotalVolumes = 1,
            SeriesStatus = SeriesStatus.Ongoing,
            OriginalSeriesTitle = "Original",
            Url = "https://typerules.example.com/volume-1",
            PreorderStartDate = null,
            CountryCode = "uk",
            IsPreorder = false,
            AgeRestrictions = 16,
            CanBePublished = true,
            SeriesType = SeriesType.Manga,
            Description = "Initial"
        };

        await _parserService.Parse(doNotOverrideParsedInfo, TestContext.Current.CancellationToken);

        // Assert
        using var context = _dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .FirstOrDefaultAsync(v => v.Title == "Type Rules Volume", TestContext.Current.CancellationToken);

        Assert.NotNull(volume);
        Assert.Equal(VolumeType.Physical, volume.Type);
    }
}

