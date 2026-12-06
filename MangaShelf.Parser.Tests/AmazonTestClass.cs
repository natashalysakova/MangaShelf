using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using FluentAssertions;
using FluentAssertions.Execution;
using MangaShelf.BL.Configuration;
using MangaShelf.BL.Contracts;
using MangaShelf.BL.Enums;
using MangaShelf.BL.Parsers;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL.Models;
using MangaShelf.Infrastructure.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace MangaShelf.Parser.Tests;

[TestClass]
public class AmazonTestClass : BaseParserTestClass<AmazonParser>
{
    [TestMethod]
    public async Task AmazonPreorderTest()
    {
        var result = await Parser.Parse("https://www.amazon.com/One-Piece-Vol-114-Eiichiro/dp/1974771598/");

        Assert.IsNotNull(result);
        Assert.IsTrue(result.IsPreorder);
    }

    [TestMethod]
    public async Task AmazonOneShotTest()
    {
        var result = await Parser.Parse("https://www.amazon.com/dp/B01N0LT06V");

        Assert.IsNotNull(result);
        Assert.AreEqual("Nijigahara Holograph", result.Title);
        Assert.AreEqual("Nijigahara Holograph", result.Series);
        Assert.AreEqual("Inio Asano", result.Authors);
        Assert.AreEqual(null, result.VolumeNumber);
    }

    [TestMethod]
    public async Task AmazonNewParsePhysycalTest()
    {
        var url = "https://www.amazon.com/Chainsaw-Man-Vol-1/dp/1974709930/";
        var expected = new ParsedInfo
        {
            Title = "Volume 1",
            Authors = "Tatsuki Fujimoto",
            VolumeNumber = 1,
            Series = "Chainsaw Man",
            Cover = "https://m.media-amazon.com/images/I/81s8xJUzWGL._SL1500_.jpg",
            Release = new DateTimeOffset(2020, 10, 6, 0, 0, 0, TimeSpan.FromHours(3)),
            Publisher = "VIZ Media LLC",
            Isbn = "9781974709939",
            TotalVolumes = null,
            SeriesStatus = SeriesStatus.Unknown,
            OriginalSeriesTitle = null,
            PreorderStartDate = null,
            CountryCode = "US",
            IsPreorder = false,
            AgeRestrictions = null,
            CanBePublished = true,
            SeriesType = SeriesType.Unknown,
            Url = url,
            VolumeType = VolumeType.Physical,
        };

        var result = await Parser.Parse(url);

        AssertResult(expected, result);
    }

    

    [TestMethod]
    public async Task AmazonNewParseDigitalTest()
    {
        var url = "https://www.amazon.com/Chainsaw-Man-Vol-Dog-ebook/dp/B08JTYRXZB";
        var result = await Parser.Parse(url);

        Assert.AreEqual(VolumeType.Digital, result.VolumeType);
    }

    [TestMethod]
    public async Task AmazonSeriesApiDownloaderFetches114Books()
    {
        var configuration = new Mock<IConfigurationService>();
        configuration.SetupGet(x => x.HtmlDownloader).Returns(new HtmlDownloaderSettings
        {
            RequestTimeout = TimeSpan.FromSeconds(30),
            MaxRetries = 1,
            DelayBetweenRetries = TimeSpan.FromMilliseconds(100),
            BrowserWSEndpoint = string.Empty
        });
        var downloader = new AmazonSeriesApiDownloader(NullLogger<AmazonSeriesApiDownloader>.Instance, configuration.Object);

        var html = await downloader.GetUrlHtml("https://www.amazon.com/dp/B07JJMML1J?binding=paperback&qid=1796500068&sr=1-1&ref=dbs_dp_rwt_sb_pc_tpbk");
        var document = await new HtmlParser().ParseDocumentAsync(html);
        var bookCount = document.QuerySelectorAll("#series-childAsin-list .itemBookTitle")
            .Select(element => element.TextContent)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        Assert.AreEqual(114, bookCount);
    }

    [TestMethod]
    public async Task AmazonSeriesParserFetches114Books()
    {
        var configuration = new Mock<IConfigurationService>();
        configuration.SetupGet(x => x.HtmlDownloader).Returns(new HtmlDownloaderSettings
        {
            RequestTimeout = TimeSpan.FromSeconds(30),
            MaxRetries = 1,
            DelayBetweenRetries = TimeSpan.FromMilliseconds(100),
            BrowserWSEndpoint = string.Empty
        });
        var apiDownloader = new AmazonSeriesApiDownloader(
            NullLogger<AmazonSeriesApiDownloader>.Instance,
            configuration.Object);
        var advancedDownloader = new Mock<IHtmlDownloader>().Object;
        var collectionParser = new AmazonCollectionParser(
            NullLogger<AmazonCollectionParser>.Instance,
            apiDownloader,
            advancedDownloader);

        var result = await collectionParser.Parse("https://www.amazon.com/dp/B07JJMML1J?binding=paperback&qid=1796500068&sr=1-1&ref=dbs_dp_rwt_sb_pc_tpbk");

        Assert.AreEqual(114, result.Count());
        Assert.AreAllDistinct(result);
    }
}
