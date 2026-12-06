using MangaShelf.BL.Configuration;
using MangaShelf.BL.Contracts;
using MangaShelf.BL.Enums;
using MangaShelf.BL.Parsers;
using MangaShelf.BL.Parsers.NashaIdea;
using MangaShelf.BL.Parsers.Vovkulaka;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL;
using MangaShelf.DAL.Interceptors;
using MangaShelf.Infrastructure.Network;
using MangaShelf.Parser.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace MangaShelf.Tests
{
    public class VolumeInfoParserTestsBase
    {
        private readonly IVolumeInfoParser _parserService;
        private readonly IDbContextFactory<MangaDbContext> _dbContextFactory;
        private readonly IParserFactory _parserFactory;

        public VolumeInfoParserTestsBase()
        {
            var configuration = new Mock<IConfigurationService>();
            configuration.SetupGet(x => x.HtmlDownloader).Returns(new HtmlDownloaderSettings
            {
                RequestTimeout = TimeSpan.FromSeconds(30),
                MaxRetries = 1,
                DelayBetweenRetries = TimeSpan.Zero,
                BrowserWSEndpoint = "ws://localhost:5300/"
            });

            var serviceProvider = new ServiceCollection()
                .AddLogging()
                .AddSingleton<IConfigurationService>(configuration.Object)
                .AddScoped<IHtmlDownloader, BasicHtmlDownloader>()
                .AddKeyedScoped<IHtmlDownloader, BasicHtmlDownloader>(HtmlDownloaderKeys.Basic)
                .AddKeyedScoped<IHtmlDownloader, AdvancedHtmlDownloader>(HtmlDownloaderKeys.Advanced)
                .AddScoped<IParser, NashaIdeaParser>()
                .AddScoped<IParser, VovkulakaParser>()
                .AddScoped<IParserFactory, ParserFactory>()
                .AddDbContextFactory<MangaDbContext>(options => options
                    .UseInMemoryDatabase(Guid.NewGuid().ToString())
                    .AddInterceptors(new AuditInterceptor()))
                .BuildServiceProvider();

            using var parserScope = serviceProvider.CreateAsyncScope();
            _parserFactory = parserScope.ServiceProvider.GetRequiredService<IParserFactory>();

            _dbContextFactory = serviceProvider.GetRequiredService<IDbContextFactory<MangaDbContext>>();
            _parserService = new VolumeInfoParser(
                _dbContextFactory,
                new Mock<ILogger<VolumeInfoParser>>().Object,
                new Mock<IImageFlow>().Object);
        }

        [Theory]
        [InlineData("https://nashaidea.com/product/provodzhalnyczya-friren-tom-8/", "https://nashaidea.com/product/provodzhalnyczya-friren-tom-8-special/")]
        [InlineData("https://vovkulaka.net/vidmak-menshe-zlo/", "https://vovkulaka.net/vidmak-menshe-zlo-limitovane-vydannia/")]
        public async Task Parse_TwoUrls_CreatesTwoVolumesInOneGroup(string regularUrl, string specialUrl)
        {
            var token = TestContext.Current.CancellationToken;


            var regularParser = _parserFactory.GetParserForUrl(regularUrl) as IPublisherParser;
            var specialParser = _parserFactory.GetParserForUrl(specialUrl) as IPublisherParser;

            var regularVolumeInfo = await regularParser.Parse(regularUrl, token);
            var regularResult = await _parserService.Parse(regularVolumeInfo, token);
            var specialVolumeInfo = await specialParser.Parse(specialUrl, token);
            var specialResult = await _parserService.Parse(specialVolumeInfo, token);

            Assert.Equal(regularVolumeInfo.Series, specialVolumeInfo.Series);
            Assert.Equal(regularVolumeInfo.VolumeNumber, specialVolumeInfo.VolumeNumber);
            Assert.Equal(State.Added, regularResult.State);
            Assert.Equal(State.Added, specialResult.State);

            using var context = _dbContextFactory.CreateDbContext();
            var group = await context.VolumeGroups
                .Include(volumeGroup => volumeGroup.Variants)
                .SingleAsync(volumeGroup =>
                    volumeGroup.Series!.Title == regularVolumeInfo.Series &&
                    volumeGroup.Number == regularVolumeInfo.VolumeNumber, token);

            Assert.Equal(2, group.Variants.Count);
            Assert.Contains(group.Variants, volume => volume.PurchaseUrl == regularUrl);
            Assert.Contains(group.Variants, volume => volume.PurchaseUrl == specialUrl);
        }

        [Theory]
        [InlineData("https://nashaidea.com/product/provodzhalnyczya-friren-tom-8/")]
        public async Task Parse_TwoUrls_CreatesOneVolume_ThenUpdate(string regularUrl)
        {
            var token = TestContext.Current.CancellationToken;


            var regularParser = _parserFactory.GetParserForUrl(regularUrl) as IPublisherParser;

            var firstTimeParse = await regularParser.Parse(regularUrl, token);
            var firstTimeResult = await _parserService.Parse(firstTimeParse, token);

            var secondTimeParse = await regularParser.Parse(regularUrl, token);
            var secondTimeResult = await _parserService.Parse(secondTimeParse, token);

            Assert.Equal(firstTimeParse.Series, secondTimeParse.Series);
            Assert.Equal(firstTimeParse.VolumeNumber, secondTimeParse.VolumeNumber);
            Assert.Equal(State.Added, firstTimeResult.State);
            Assert.Equal(State.Updated, secondTimeResult.State);

            using var context = _dbContextFactory.CreateDbContext();
            var group = await context.VolumeGroups
                .Include(volumeGroup => volumeGroup.Variants)
                .SingleAsync(volumeGroup =>
                    volumeGroup.Series!.Title == firstTimeParse.Series &&
                    volumeGroup.Number == firstTimeParse.VolumeNumber, token);

            Assert.Single(group.Variants);
            Assert.Contains(group.Variants, volume => volume.PurchaseUrl == regularUrl);
        }
    }
}