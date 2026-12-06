using AngleSharp.Dom;
using MangaShelf.BL.Enums;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Xml.Linq;

namespace MangaShelf.BL.Parsers.Malopus;

public class MalopusArtbookParser : MalopusParser
{
    public override string CatalogUrl => "/artbooks/";
    public MalopusArtbookParser(ILogger<MalopusArtbookParser> logger, [FromKeyedServices(HtmlDownloaderKeys.Advanced)] IHtmlDownloader htmlDownloader) : base(logger, htmlDownloader)
    {
    }

    protected override SeriesType GetSeriesType(IDocument document)
    {
        return SeriesType.Artbook;
    }
    protected override SeriesStatus GetSeriesStatus(IDocument document)
    {
        return SeriesStatus.OneShot;
    }

    protected override string GetSeries(IDocument document)
    {
        var node = document.QuerySelector(".product-title");
        if (node == null)
        {
            throw new Exception("Series title node not found");
        }

        var name = node.TextContent.ToString().Trim();
        if (name.StartsWith("Артбук"))
        {
            name = name.Replace("Артбук", string.Empty).Trim();
        }

        return name;
    }

    protected override string GetVolumeTitle(IDocument document)
    {
        return GetSeries(document);
    }
}