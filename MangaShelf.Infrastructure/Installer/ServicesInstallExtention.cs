using MangaShelf.BL.Configuration;
using MangaShelf.BL.Contracts;
using MangaShelf.BL.Enums;
using MangaShelf.BL.Parsers;
using MangaShelf.BL.Services;
using MangaShelf.BL.Services.Parsing;
using MangaShelf.BL.Services.Parsing.Handlers;
using MangaShelf.Common.Interfaces;
using MangaShelf.Common.Localization.Interfaces;
using MangaShelf.Common.Localization.Services;
using MangaShelf.Infrastructure.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MangaShelf.Infrastructure.Installer;

public static class ServicesInstallExtention
{
    public static IHostApplicationBuilder AddBusinessServices(this IHostApplicationBuilder builder)
    {
        // Data services
        builder.Services.AddScoped<ICountryService, CountryService>();
        builder.Services.AddScoped<IVolumeService, VolumeService>();
        builder.Services.AddScoped<IVolumeSubmissionService, VolumeSubmissionService>();
        builder.Services.AddScoped<ISeriesService, SeriesService>();
        builder.Services.AddScoped<IAuthorService, AuthorService>();
        builder.Services.AddScoped<IPublisherService, PublisherService>();
        builder.Services.AddScoped<IUserService, UserService>();
        builder.Services.AddScoped<IParserReadService, ParserReadService>();
        builder.Services.AddScoped<ISettingReadService, SettingReadService>();
        builder.Services.AddScoped<IUserLibraryService, UserLibraryService>();
        builder.Services.AddScoped<IVolumeHistoryService, VolumeHistoryService>();

        // Parsing services
        builder.Services.AddScoped<IHtmlDownloader, BasicHtmlDownloader>();
        builder.Services.AddKeyedScoped<IHtmlDownloader, BasicHtmlDownloader>(HtmlDownloaderKeys.Basic);
        builder.Services.AddKeyedScoped<IHtmlDownloader, AdvancedHtmlDownloader>(HtmlDownloaderKeys.Advanced);
        builder.Services.AddKeyedScoped<IHtmlDownloader, AmazonSeriesApiDownloader>(HtmlDownloaderKeys.AmazonApi);
        builder.Services.AddScoped<IParserFactory, ParserFactory>();
        builder.Services.AddScoped<IJobRequester, JobRequester>();
        builder.Services.AddScoped<IJobUpdateService, JobUpdateService>();
        RegisterInterfaceWithimplementations<IPublisherParser>(builder);
        RegisterInterfaceWithimplementations<ICollectionParser>(builder);
        RegisterInterfaceWithimplementations<IParser>(builder);
        builder.Services.AddScoped<IParseJobManagerService, ParseJobManagerService>();

        // state-machine services
        builder.Services.AddScoped<IJobStateTransitionPublisher, JobStateTransitionPublisher>();
        builder.Services.AddScoped<IJobStateTransitionHandler, HandleJobErrorHandler>();
        builder.Services.AddScoped<IJobStateTransitionHandler, NotifyJobStatusChangedHandler>();
        builder.Services.AddScoped<IJobStateTransitionHandler, ProgressChangeHandler>();
        builder.Services.AddScoped<IJobStateTransitionHandler, SaveJobStateHistoryHandler>();
        builder.Services.AddScoped<IJobStateTransitionHandler, ParserStateHandler>();

        // Image services
        builder.Services.AddScoped<IImageManager, ImageManager>();
        builder.Services.AddScoped<IImageFlow, ImageFlow>();

        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<IConfigurationService, ConfigurationService>();

        return builder;
    }

   

    private static void RegisterInterfaceWithimplementations<T>(IHostApplicationBuilder builder)
    {
        var assembly = typeof(T).Assembly;
        var baseType = typeof(T);
    
        // Find all non-abstract types that inherit from BaseParser
        var serviceTypes = assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && baseType.IsAssignableFrom(t))
            .ToList();
        
        // Register each parser type with its own type as the service key
        foreach (var serviceType in serviceTypes)
        {
            builder.Services.AddScoped(typeof(T), serviceType);
            builder.Services.AddKeyedScoped(typeof(T), serviceType.Name, serviceType);
        }
    }

    public static void AddLocalizationServices(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSingleton<ICountryLocalizationService, CountryLocalizationService>();
    }
}
