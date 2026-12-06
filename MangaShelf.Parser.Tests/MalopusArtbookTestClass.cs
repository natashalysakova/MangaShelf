using MangaShelf.BL.Parsers.Malopus;

namespace MangaShelf.Parser.Tests;

[TestClass]
public class MalopusArtbookTestClass : BaseParserTestClass<MalopusArtbookParser>
{
    [TestMethod]
    [DataRow("https://malopus.com.ua/artbooks/the-art-of-the-blood-of-dawnwalker/")]
    public async Task MalopusArtbookTest(string url)
    {
        var result = await Parser.Parse(url);
        Assert.IsNotNull(result);
    }
}