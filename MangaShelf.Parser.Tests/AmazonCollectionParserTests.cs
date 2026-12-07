using AngleSharp.Html.Parser;
using MangaShelf.BL.Configuration;
using MangaShelf.BL.Contracts;
using MangaShelf.BL.Parsers;
using MangaShelf.Infrastructure.Network;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace MangaShelf.Parser.Tests;

[TestClass]
public class AmazonCollectionParserTests : BaseCollectionParserTestClass<AmazonCollectionParser>
{
    [TestMethod]
    [DataRow("https://www.amazon.com/dp/B09Z9N16G6?binding=paperback&searchxofy=true&ref_=dbs_s_aps_series_rwt_tpbk&qid=1796595910&sr=8-2", 10)]
    public async Task AmazonSeriesParserFetchesCorrectSeriesTitle(string url, int expectedBookCount)
    {

        var result = await Parser.Parse(url);

        Assert.AreEqual(expectedBookCount, result.Count());
        Assert.AreAllDistinct(result);
    }

    [TestMethod]
    [DataRow("https://www.amazon.com/dp/B09Z9N16G6?binding=paperback&searchxofy=true&ref_=dbs_s_aps_series_rwt_tpbk&qid=1796595910&sr=8-2")]
    public void AmazonSeriesParserCanParseCorrectly(string url)
    {
        var result = Parser.CanParse(url);
        Assert.IsTrue(result);
    }

    [TestMethod]
    public async Task AmazonSeriesParserFetches114Books()
    {
        var result = await Parser.Parse("https://www.amazon.com/dp/B07JJMML1J?binding=paperback&qid=1796500068&sr=1-1&ref=dbs_dp_rwt_sb_pc_tpbk");

        Assert.AreEqual(114, result.Count());
        Assert.AreAllDistinct(result);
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
}
