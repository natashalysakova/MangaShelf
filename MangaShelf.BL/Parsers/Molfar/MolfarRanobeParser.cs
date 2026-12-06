using AngleSharp.Dom;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL.Models;
using Microsoft.Extensions.Logging;

namespace MangaShelf.BL.Parsers;

public class MolfarRanobeParser : MolfarParser
{
    public override string CatalogUrl => "/catalog/light-novels";
    public MolfarRanobeParser(ILogger<MolfarRanobeParser> logger, IHtmlDownloader htmlDownloader) : base(logger, htmlDownloader)
    {
    }

    protected override SeriesType GetSeriesType(IDocument document)
    {
        return SeriesType.LightNovel;
    }
}
