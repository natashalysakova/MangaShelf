using MangaShelf.BL.Contracts;
using MangaShelf.DAL.System.Models;
using Microsoft.Extensions.DependencyInjection;

namespace MangaShelf.BL.Services;

public class JobRequester : IJobRequester
{
    private readonly IServiceProvider _serviceProvider;
    public JobRequester(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Run one parser separately
    /// </summary>
    /// <param name="parserId"></param>
    /// <param name="token"></param>
    /// <returns></returns>
    public async Task<Guid> CreateParserJob(Guid parserId, CancellationToken token = default)
    {
        using var scope = _serviceProvider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IParserFactory>();

        var parserService = scope.ServiceProvider.GetRequiredService<IParseJobManagerService>();
        var jobId = await parserService.CreateParserJob(parserId, token);

        return jobId;
    }

    public async Task CancelJob(Guid jobId, CancellationToken token = default)
    {
        var scope = _serviceProvider.CreateScope();
        var parserService = scope.ServiceProvider.GetRequiredService<IParseJobManagerService>();
        await parserService.CancelJob(jobId, token);
    }

    public async Task<Guid> CreateJob(string url, CancellationToken token = default)
    {
        using var scope = _serviceProvider.CreateScope();
        var parserService = scope.ServiceProvider.GetRequiredService<IParseJobManagerService>();

        var factory = scope.ServiceProvider.GetRequiredService<IParserFactory>();
        var parser = factory.GetParserForUrl(url);

        switch (parser)
        {
            case ICollectionParser collectionParser:
                return await parserService.CreateCollectionJob(collectionParser.ParserName, url, token);
            case IPublisherParser publisherParser:
                return await parserService.CreateSingleJob(publisherParser.ParserName, url, token);
            default:
                throw new InvalidOperationException($"Url {url} does not supported");
        }
    }

    public async Task<Guid> RetryJob(string parserName, ParserRunType runType, string url, CancellationToken token = default)
    {
        using var scope = _serviceProvider.CreateScope();
        var parserService = scope.ServiceProvider.GetRequiredService<IParseJobManagerService>();

        return runType switch
        {
            ParserRunType.SingleUrl => await parserService.CreateSingleJob(parserName, url, token),
            ParserRunType.Collection => await parserService.CreateCollectionJob(parserName, url, token),
            _ => throw new InvalidOperationException($"Parser run type {runType} cannot be retried with a URL")
        };
    }
}
