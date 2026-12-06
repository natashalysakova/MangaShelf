namespace MangaShelf.BL.Contracts;

public interface IPublisherParser : IParser
{
    Task<ParsedInfo> Parse(string url, CancellationToken token = default);
    string GetPageUrl(int page);
    Task<IEnumerable<string>> GetVolumesUrls(string url, CancellationToken token = default);
    string BaseUrl { get; }

    string CatalogUrl { get; }
    string Pagination { get; }

    public string SiteUrl { get; }

    bool IsRunning { get; }

    public bool SupportsCrawling { get; }
}
