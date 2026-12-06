namespace MangaShelf.BL.Contracts;

using MangaShelf.DAL.System.Models;

public interface IJobRequester
{
    Task<Guid> CreateJob(string url, CancellationToken token = default);
    Task<Guid> RetryJob(string parserName, ParserRunType runType, string url, CancellationToken token = default);
    Task<Guid> CreateParserJob(Guid parserId, CancellationToken token = default);

    Task CancelJob(Guid jobId, CancellationToken token = default);
}
