using AngleSharp.Html.Parser;
using MangaShelf.BL.Enums;
using MangaShelf.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MangaShelf.BL.Parsers;

public class AmazonCollectionParser : CollectionParser
{
    private readonly IHtmlDownloader _advancedHtmlDownloader;

    public AmazonCollectionParser(
        ILogger<AmazonCollectionParser> logger,
        [FromKeyedServices(HtmlDownloaderKeys.AmazonApi)] IHtmlDownloader htmlDownloader,
        [FromKeyedServices(HtmlDownloaderKeys.Advanced)] IHtmlDownloader advancedHtmlDownloader) : base(logger, htmlDownloader)
    {
        _advancedHtmlDownloader = advancedHtmlDownloader;
    }

    public override string VolumeSelector => ".itemBookTitle";
    public override string SiteUrl => "https://www.amazon.com/";

    public override bool CanParse(string url)
    {
        var task = Task.Run(async () =>
        {
            if (url.StartsWith(SiteUrl) && url.Contains("/dp/"))
            {
                var html = await _htmlDownloader.GetUrlHtml(url);
                var htmlParser = new HtmlParser();
                var document = await htmlParser.ParseDocumentAsync(html);

                var collectionTitleNode = document.QuerySelector("#collection-title") ?? 
                    document.QuerySelector("#collectionTitle") ??
                    document.QuerySelector("#title");
                var collectionSizeNode = document.QuerySelector("#collection-size") ?? 
                    document.QuerySelector("#collectionSize") ??
                    document.QuerySelector("#size");

                return collectionTitleNode != null && collectionSizeNode != null;
            }
            return false;
        });
        
        return task.GetAwaiter().GetResult();
    }
}
