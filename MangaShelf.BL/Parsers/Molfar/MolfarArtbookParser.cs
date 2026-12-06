using AngleSharp.Dom;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL.Models;
using Microsoft.Extensions.Logging;

namespace MangaShelf.BL.Parsers;

public class MolfarArtbookParser : MolfarParser
{
    public override string CatalogUrl => "/catalog/artbooks";
    public MolfarArtbookParser(ILogger<MolfarArtbookParser> logger, IHtmlDownloader htmlDownloader) : base(logger, htmlDownloader)
    {
    }

    protected override SeriesType GetSeriesType(IDocument document)
    {
        return SeriesType.Artbook;
    }
}
