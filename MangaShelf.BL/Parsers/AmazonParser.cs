using AngleSharp.Dom;
using MangaShelf.BL.Enums;
using MangaShelf.BL.Exceptions;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MangaShelf.BL.Parsers;

public class AmazonParser : BaseParser
{
    public AmazonParser(
        ILogger<AmazonParser> logger, 
        [FromKeyedServices(HtmlDownloaderKeys.Advanced)] IHtmlDownloader htmlDownloader)
        : base(logger, htmlDownloader)
    {
    }


    public override bool SupportsCrawling => false;

    public override string SiteUrl => "https://www.amazon.com/";

    public override string CatalogUrl => string.Empty;

    public override string Pagination => string.Empty;

    public override string VolumeTitleSelector => "#productTitle";

    protected override int? GetAgeRestriction(IDocument document)
    {
        return null;
    }

    protected override string? GetAuthors(IDocument document)
    {
        var node = document.QuerySelector("#bylineInfo");
        var authors = node.QuerySelectorAll("span.author");

        var selected = new List<string>();

        foreach (var auth in authors)
        {
            var text = auth.TextContent;
            if (text.Contains("(Translator)"))
            {
                continue;
            }
            var chars = new[] { "\t", "\n" };
            foreach (var item in chars)
            {
                text = text.Replace(item, string.Empty);
            }

            var desc = text.IndexOf('(');
            if (desc == -1)
            {
                selected.Add(text);
            }
            else
            {
                selected.Add(text.Substring(0, desc));
            }
        }

        return string.Join(',', selected.Select(x => x.Trim()));
    }

    protected override VolumeType GetVolumeType(IDocument document)
    {
        var node = document.QuerySelector("#bylineInfo");
        if (node is null)
        {
            throw new DocumentParseException("#bylineInfo", document);
        }

        var text = node.TextContent;
        if (text.Contains("Kindle Edition"))
        {
            return VolumeType.Digital;
        }

        return VolumeType.Physical;
    }

    protected override string GetCountryCode(IDocument document)
    {
        return "US";
    }

    protected override string GetCover(IDocument document)
    {
        var node = document.QuerySelector("#landingImage");
        if (node is null)
            return string.Empty;

        return node.GetAttribute("data-old-hires");
    }

    protected override string GetISBN(IDocument document)
    {
        var nodes = document.QuerySelectorAll("#detailBullets_feature_div > ul > li");

        foreach (var node in nodes)
        {
            var data = node.QuerySelectorAll("span > span");
            if (data[0].TextContent.Contains("ISBN-13"))
            {
                return data[1].TextContent.Trim();
            }
        }

        return string.Empty;
    }

    protected override bool GetIsPreorder(IDocument document)
    {
        var releaseDate = GetReleaseDate(document);

        if(releaseDate != null && releaseDate > DateTimeOffset.Now)
        {
            return true;
        }

        return false;
    }

    protected override string? GetOriginalSeriesName(IDocument document)
    {
        return null;
    }

    protected override DateTimeOffset? GetSaleStartDate(IDocument document)
    {
        return null;
    }

    protected override string GetPublisher(IDocument document)
    {
        var node = document.QuerySelector("#rpi-attribute-book_details-publisher > .rpi-attribute-value");
        return node.TextContent.Trim();
    }

    protected override DateTimeOffset? GetReleaseDate(IDocument document)
    {
        var node = document.QuerySelector("#rpi-attribute-book_details-publication_date > .rpi-attribute-value");
        return DateTime.Parse(node.TextContent.Trim());
    }

    protected override string GetSeries(IDocument document)
    {
        var node = document.QuerySelector("#seriesBulletWidget_feature_div > a");
        return node.TextContent.Replace("Part of:", "").Trim();
    }

    protected override SeriesStatus GetSeriesStatus(IDocument document)
    {
        return SeriesStatus.Unknown;
    }

    protected override string GetVolumeTitle(IDocument document)
    {
        var node = document.QuerySelector(VolumeTitleSelector) ?? throw new DocumentParseException(VolumeTitleSelector, document);


        var title = node.TextContent;

        var words = title.Split([' '], StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i < words.Length; i++)
        {
            if (words[i] == "Vol." && i < words.Length - 1)
            {
                return "Volume " + words[i + 1];
            }
        }

        return title.Trim();
    }

    protected override int? GetVolumeNumber(IDocument document)
    {
        var node = document.QuerySelector(VolumeTitleSelector);
        var title = node.TextContent;

        var words = title.Split([' '], StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i < words.Length; i++)
        {
            if (words[i] == "Vol." && i < words.Length - 1)
            {
                return int.Parse(words[i + 1]);
            }
        }

        return null;
    }

    protected override string GetVolumeUrlBlockClass()
    {
        return string.Empty;
    }

    protected override string? GetDescription(IDocument document)
    {
        var node = document.QuerySelector("#bookDescription_feature_div");
        return node?.TextContent.Trim();
    }

    protected override SeriesType GetSeriesType(IDocument document)
    {
        return SeriesType.Unknown;
    }
}
