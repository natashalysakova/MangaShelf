using FluentAssertions;
using FluentAssertions.Execution;
using MangaShelf.BL.Configuration;
using MangaShelf.BL.Contracts;
using MangaShelf.BL.Enums;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL.System.Models;
using MangaShelf.Infrastructure.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MangaShelf.Parser.Tests;

[TestClass]
public abstract class BaseParserTestClass<T> where T : class, IPublisherParser
{
    protected T Parser { get; set; }

    [TestInitialize]
    public void Initialize()
    {
        var services = new ServiceCollection();
        //var configuration = new ConfigurationBuilder()
        //    .AddInMemoryCollection(new Dictionary<string, string?>
        //    {
        //        ["HtmlDownloaders:MaxRetries"] = "5"
        //    })
        //    .Build();

        //services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IConfigurationService>(new TestConfigurationService());

        services.AddLogging(builder =>
            builder.AddConsole().SetMinimumLevel(LogLevel.Debug));

        services.AddScoped<IHtmlDownloader, BasicHtmlDownloader>();
        services.AddKeyedScoped<IHtmlDownloader, BasicHtmlDownloader>(HtmlDownloaderKeys.Basic);
        services.AddKeyedScoped<IHtmlDownloader, AdvancedHtmlDownloader>(HtmlDownloaderKeys.Advanced);
        services.AddKeyedScoped<IHtmlDownloader, MalopusHtmlDownloader>(HtmlDownloaderKeys.Malopus);

        services.AddScoped<T>();

        Parser = services.BuildServiceProvider().GetRequiredService<T>();
    }

    private sealed class TestConfigurationService : IConfigurationService
    {
        public BackgroundWorkerSettings BackgroundWorker => new()
        {
            StartDelay = TimeSpan.Zero,

        };

        public JobManagerSettings JobManager => new()
        {
            DelayBetweenRuns = TimeSpan.Zero,
            MaxParallelParsers = 1,
            ResetNextRun = false,
            ScheduledJobsEnabled = false
        };

        public ParserServiceSettings ParserService => new()
        {
            DelayBetweenParse = TimeSpan.Zero,
            IgnoreExistingVolumes = false
        };

        public HtmlDownloaderSettings HtmlDownloader => new()
        {
            RequestTimeout = TimeSpan.FromSeconds(30),
            MaxRetries = 1,
            DelayBetweenRetries = TimeSpan.FromMilliseconds(100),
            BrowserWSEndpoint = "ws://localhost:5300/"
        };

        // Fix for CS0535: implement CacheSettings property
        public CacheSettings CacheSettings => new();

        public CleanupSettings Cleanup => new();

        public void InvalidateSection<TSection>() where TSection : class, IConfigurationSection, new()
        {
        }

        public Task UpdateSectionValueAsync<TSection>(string key, string value, CancellationToken token = default)
            where TSection : class, IConfigurationSection, new()
        {
            return Task.CompletedTask;
        }

        // Fix for CS0535: implement UpdateSectionValueAsync(Settings, CancellationToken)
        public Task<Settings> UpdateSectionValueAsync(Settings settings, CancellationToken token = default)
        {
            return Task.FromResult(settings);
        }
    }

    protected static void AssertResult(ParsedInfo expected, ParsedInfo result)
    {
        Assert.IsNotNull(result);
        using (new AssertionScope())
        {
            result.Title.Should().Be(expected.Title, nameof(expected.Title));
            result.Authors.Should().Be(expected.Authors, nameof(expected.Authors));
            result.VolumeNumber.Should().Be(expected.VolumeNumber, nameof(expected.VolumeNumber));
            result.Series.Should().Be(expected.Series, nameof(expected.Series));
            result.Cover.Should().Be(expected.Cover, nameof(expected.Cover));
            result.Release.Should().Be(expected.Release, nameof(expected.Release));
            result.Publisher.Should().Be(expected.Publisher, nameof(expected.Publisher));
            result.Isbn.Should().Be(expected.Isbn, nameof(expected.Isbn));
            result.TotalVolumes.Should().Be(expected.TotalVolumes, nameof(expected.TotalVolumes));
            result.SeriesStatus.Should().Be(expected.SeriesStatus, nameof(expected.SeriesStatus));
            result.OriginalSeriesTitle.Should().Be(expected.OriginalSeriesTitle, nameof(expected.OriginalSeriesTitle));
            result.PreorderStartDate.Should().Be(expected.PreorderStartDate, nameof(expected.PreorderStartDate));
            result.CountryCode.Should().Be(expected.CountryCode, nameof(expected.CountryCode));
            result.IsPreorder.Should().Be(expected.IsPreorder, nameof(expected.IsPreorder));
            result.AgeRestrictions.Should().Be(expected.AgeRestrictions, nameof(expected.AgeRestrictions));
            result.CanBePublished.Should().Be(expected.CanBePublished, nameof(expected.CanBePublished));
            result.SeriesType.Should().Be(expected.SeriesType, nameof(expected.SeriesType));
            result.Url.Should().Be(expected.Url, nameof(expected.Url));
            result.VolumeType.Should().Be(expected.VolumeType, nameof(expected.VolumeType));
            result.Description.Should().NotBeNullOrWhiteSpace();
        }
    }
}