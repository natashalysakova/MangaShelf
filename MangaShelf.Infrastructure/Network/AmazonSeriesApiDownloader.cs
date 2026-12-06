using System.Globalization;
using AngleSharp.Html.Parser;
using MangaShelf.BL.Configuration;
using MangaShelf.BL.Contracts;
using MangaShelf.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace MangaShelf.Infrastructure.Network;

public class AmazonSeriesApiDownloader : IHtmlDownloader
{
    private const string SeriesApiPath = "/kindle-dbs/productPage/ajax/seriesAsinList";
    private readonly ILogger<AmazonSeriesApiDownloader> _logger;
    private readonly HtmlDownloaderSettings _settings;
    private readonly HttpClient _httpClient;

    public AmazonSeriesApiDownloader(ILogger<AmazonSeriesApiDownloader> logger, IConfigurationService configurationService)
    {
        _logger = logger;
        _settings = configurationService.HtmlDownloader;
        _httpClient = new HttpClient
        {
            Timeout = _settings.RequestTimeout
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/138.0.0.0 Safari/537.36");
        _httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
    }

    public async Task<string> GetUrlHtml(string url, CancellationToken token = default)
    {
        var productUri = new Uri(url);
        var productHtml = await GetStringAsync(productUri, referer: null, token);
        var parser = new HtmlParser();
        var document = await parser.ParseDocumentAsync(productHtml);
        var pagination = document.QuerySelector("#seriesAsinListPagination");
        var seriesList = document.QuerySelector("#series-childAsin-list");

        if (pagination is null || seriesList is null ||
            !int.TryParse(pagination.GetAttribute("data-number_of_items"), out var totalCount) ||
            !int.TryParse(pagination.GetAttribute("data-page_size"), out var pageSize) ||
            pageSize <= 0)
        {
            return productHtml;
        }

        var asin = pagination.GetAttribute("data-asin");
        if (string.IsNullOrWhiteSpace(asin))
        {
            return productHtml;
        }

        var loadedCount = GetBookCount(seriesList);
        var pageCount = (int)Math.Ceiling(totalCount / (double)pageSize);
        for (var pageNumber = 2; pageNumber <= pageCount && loadedCount < totalCount; pageNumber++)
        {
            token.ThrowIfCancellationRequested();
            var apiUri = CreateApiUri(productUri, pagination, asin, pageNumber, pageSize);
            var batchHtml = await GetStringAsync(apiUri, productUri, token);
            var batchDocument = await parser.ParseDocumentAsync(batchHtml);

            if (batchDocument.QuerySelectorAll(".itemBookTitle").Length == 0)
            {
                throw new InvalidDataException($"Amazon returned no book entries for series page {pageNumber}.");
            }

            seriesList.InnerHtml += batchHtml;
            loadedCount = GetBookCount(seriesList);
        }

        if (loadedCount < totalCount)
        {
            throw new InvalidDataException($"Loaded {loadedCount} of {totalCount} Amazon series books.");
        }

        return document.DocumentElement.OuterHtml;
    }

    private async Task<string> GetStringAsync(Uri uri, Uri? referer, CancellationToken token)
    {
        var maxAttempts = Math.Max(1, _settings.MaxRetries);
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                if (referer is not null)
                {
                    request.Headers.Referrer = referer;
                }

                using var response = await _httpClient.SendAsync(request, token);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync(token);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                throw;
            }
            catch (Exception ex) when (attempt < maxAttempts && ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Retrying Amazon request to {Url}, attempt {Attempt}", uri, attempt + 1);
                await Task.Delay(_settings.DelayBetweenRetries, token);
            }
        }

        throw new HttpRequestException($"Cannot access Amazon URL {uri} after {maxAttempts} attempts.");
    }

    private static Uri CreateApiUri(Uri productUri, AngleSharp.Dom.IElement pagination, string asin, int pageNumber, int pageSize)
    {
        var query = new List<KeyValuePair<string, string>>
        {
            new("asin", asin),
            new("pageNumber", pageNumber.ToString(CultureInfo.InvariantCulture)),
            new("pageSize", pageSize.ToString(CultureInfo.InvariantCulture))
        };

        AddQueryValue(query, "binding", pagination.GetAttribute("data-binding"));
        AddQueryValue(query, "qid", pagination.GetAttribute("data-qid"));
        AddQueryValue(query, "sr", pagination.GetAttribute("data-sr"));

        var queryString = string.Join("&", query.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
        var builder = new UriBuilder(new Uri(productUri, SeriesApiPath))
        {
            Query = queryString
        };
        return builder.Uri;
    }

    private static void AddQueryValue(List<KeyValuePair<string, string>> query, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            query.Add(new KeyValuePair<string, string>(key, value));
        }
    }

    private static int GetBookCount(AngleSharp.Dom.IElement seriesList) =>
        seriesList.QuerySelectorAll(".itemBookTitle")
            .Select(element => element.TextContent.Trim())
            .Where(title => !string.IsNullOrWhiteSpace(title))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
}
