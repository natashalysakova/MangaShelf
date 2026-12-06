namespace MangaShelf.BL.Contracts;

public interface IParser
{
    string ParserName { get; }
    bool CanParse(string url);

    bool SupportsCrawling { get; }
}

public interface IParserFactory
{
    IEnumerable<IParser> GetParsers();
    IParser? GetParserForUrl(string url);
}
