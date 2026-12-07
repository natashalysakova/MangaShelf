using MangaShelf.BL.Configuration;
using MangaShelf.BL.Contracts;
using MangaShelf.DAL.System.Models;

namespace MangaShelf.Parser.Tests;


internal sealed class TestConfigurationService : IConfigurationService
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