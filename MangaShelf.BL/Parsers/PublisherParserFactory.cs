using MangaShelf.BL.Contracts;

namespace MangaShelf.BL.Parsers;

public class ParserFactory : IParserFactory
{
    private readonly IEnumerable<IParser> _parsers;
    public ParserFactory(IEnumerable<IParser> parsers)
    {
        _parsers = parsers;
    }
    public IEnumerable<IParser> GetParsers()
    {
        return _parsers;
    }
    public IParser? GetParserForUrl(string url)
    {
        foreach (var parser in _parsers)
        {
            if(parser.CanParse(url))
            {
                return parser;
            }
        }
        return default;
    }
}
