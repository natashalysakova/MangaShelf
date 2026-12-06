namespace MangaShelf.BL.Contracts;

public interface ICollectionParser : IParser
{
    Task<IEnumerable<string>> Parse(string url, CancellationToken token = default);
}
