using MangaShelf.BL.Contracts;
using MangaShelf.BL.Enums;
using MangaShelf.Common.Interfaces;
using MangaShelf.Infrastructure.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MangaShelf.Parser.Tests;

public class BaseCollectionParserTestClass<T> where T : class, ICollectionParser
{
    protected T Parser { get; set; }

    [TestInitialize]
    public void Initialize()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfigurationService>(new TestConfigurationService());

        services.AddLogging(builder =>
            builder.AddConsole().SetMinimumLevel(LogLevel.Debug));

        services.AddScoped<IHtmlDownloader, BasicHtmlDownloader>();
        services.AddKeyedScoped<IHtmlDownloader, BasicHtmlDownloader>(HtmlDownloaderKeys.Basic);
        services.AddKeyedScoped<IHtmlDownloader, AdvancedHtmlDownloader>(HtmlDownloaderKeys.Advanced);
        services.AddKeyedScoped<IHtmlDownloader, AmazonSeriesApiDownloader>(HtmlDownloaderKeys.AmazonApi);

        services.AddScoped<T>();

        Parser = services.BuildServiceProvider().GetRequiredService<T>();
    }
}