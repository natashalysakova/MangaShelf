using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using MangaShelf.BL.Contracts;
using MangaShelf.BL.Exceptions;
using MangaShelf.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace MangaShelf.BL.Parsers;

public abstract class CollectionParser : ICollectionParser
{
    public abstract string VolumeSelector { get; }
    public string ParserName { get => this.GetType().Name; }

    public bool SupportsCrawling => false;

    public abstract string SiteUrl { get; }

    private readonly ILogger<CollectionParser> _logger;
    protected readonly IHtmlDownloader _htmlDownloader;

    public CollectionParser(
        ILogger<CollectionParser> logger,
        IHtmlDownloader htmlDownloader)
    {
        _logger = logger;
        _htmlDownloader = htmlDownloader;
    }

    public async Task<IEnumerable<string>> Parse(string url, CancellationToken token = default)
    {
        var html = await _htmlDownloader.GetUrlHtml(url, token);

        var htmlParser = new HtmlParser();
        var document = await htmlParser.ParseDocumentAsync(html, token);
        var volumesToParse = GetVolumeUrls(document);
        return volumesToParse;
    }

    private IEnumerable<string> GetVolumeUrls(IHtmlDocument document)
    {
        var node = document.QuerySelectorAll(VolumeSelector);
        if (node is null)
        {
            throw new DocumentParseException(VolumeSelector, document);
        }

        var resule = new List<string>();
        foreach (var link in node)
        {
            var href = link.GetAttribute("href");
            if (!string.IsNullOrEmpty(href))
            {
                if (!href.StartsWith(SiteUrl))
                {
                    href = SiteUrl + href;
                }
                resule.Add(href);
            }
        }
        return resule;
    }

    public abstract bool CanParse(string url);
}
