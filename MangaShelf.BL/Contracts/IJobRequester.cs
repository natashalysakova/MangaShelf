namespace MangaShelf.BL.Contracts;

public interface IJobRequester
{
    Task<Guid> CreateJob(string url, CancellationToken token = default);
    Task<Guid> CreateParserJob(Guid parserId, CancellationToken token = default);

    Task CancelJob(Guid jobId, CancellationToken token = default);
}
