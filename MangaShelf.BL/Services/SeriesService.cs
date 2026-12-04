using MangaShelf.DAL.Interfaces;
using Microsoft.Extensions.Logging;
using MangaShelf.BL.Mappers;
using MangaShelf.BL.Dto;
using Microsoft.EntityFrameworkCore;
using MangaShelf.DAL;
using MangaShelf.BL.Contracts;
using MangaShelf.DAL.Models;

namespace MangaShelf.BL.Services;

public class SeriesService : ISeriesService
{
    private readonly ILogger<SeriesService> _logger;
    private readonly IDbContextFactory<MangaDbContext> _contextFactory;

    public SeriesService(ILogger<SeriesService> logger, IDbContextFactory<MangaDbContext> contextFactory)
    {
        _logger = logger;
        _contextFactory = contextFactory;
    }


    public async Task<SeriesSimpleDto?> FindByName(string seriesTitle)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var serviceFactory = new DomainServiceFactory(context);
        var seriesService = serviceFactory.GetDomainService<ISeriesDomainService>();

        var series = await seriesService.GetByTitleAsync(seriesTitle, SeriesType.Unknown, CancellationToken.None);
        return series?.ToDto();
    }

    public async Task<IReadOnlyList<SeriesWithVolumesDto>> SearchAsync(string? searchTerm, CancellationToken token = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(token);

        var normalizedSearchTerm = searchTerm?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedSearchTerm))
        {
            return [];
        }

        var series = await context.Series
            .AsNoTracking()
            .Include(s => s.Authors)
            .Include(s => s.Publisher)
            .Include(s => s.VolumeGroups)
                .ThenInclude(g => g.Series)
            .Include(s => s.VolumeGroups)
                .ThenInclude(g => g.Variants)
            .Where(s =>
                EF.Functions.Like(s.Title, $"%{normalizedSearchTerm}%") ||
                (s.OriginalTitle != null && EF.Functions.Like(s.OriginalTitle, $"%{normalizedSearchTerm}%")))
            .OrderBy(s => s.Title)
            .Take(20)
            .ToListAsync(token);

        return series.Select(s => new SeriesWithVolumesDto
        {
            Id = s.Id,
            PublicId = s.PublicId,
            Title = s.Title,
            OriginalTitle = s.OriginalTitle,
            Aliases = s.Aliases,
            MalId = s.MalId,
            Type = s.Type,
            Status = s.Status,
            TotalVolumes = s.TotalVolumes,
            IsPublishedOnSite = s.IsPublishedOnSite,
            PublisherId = s.PublisherId,
            Publisher = s.Publisher?.ToDto() ?? new PublisherSimpleDto { Name = string.Empty },
            Authors = s.Authors.Select(a => a.Name).ToList(),
            Volumes = s.VolumeGroups.SelectMany(g => g.Variants)
                .OrderBy(v => v.VolumeGroup!.Number)
                .Select(v => v.ToDto()).ToList()
        }).ToList();
    }

    public async Task<IEnumerable<string>> GetAllTitlesAsync(CancellationToken stoppingToken)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        var serviceFactory = new DomainServiceFactory(context);
        var seriesService = serviceFactory.GetDomainService<ISeriesDomainService>();

        var titles = await seriesService.GetAllTitlesAsync(stoppingToken);
        return titles;
    }

    public async Task<IEnumerable<SeriesWithVolumesDto>> GetAllWithVolumesAsync(CancellationToken token = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        var series = await context.Series
            .Include(s => s.Authors)
            .Include(s => s.Publisher)
            .Include(s => s.VolumeGroups)
                .ThenInclude(g => g.Series)
            .Include(s => s.VolumeGroups)
                .ThenInclude(g => g.Variants)
            .OrderBy(s => s.Title)
            .ToListAsync(token);

        return series.Select(s => new SeriesWithVolumesDto
        {
            Id = s.Id,
            PublicId = s.PublicId,
            Title = s.Title,
            OriginalTitle = s.OriginalTitle,
            Aliases = s.Aliases,
            MalId = s.MalId,
            Type = s.Type,
            Status = s.Status,
            TotalVolumes = s.TotalVolumes,
            IsPublishedOnSite = s.IsPublishedOnSite,
            PublisherId = s.PublisherId,
            Publisher = s.Publisher?.ToDto() ?? new PublisherSimpleDto { Name = string.Empty },
            Authors = s.Authors.Select(a => a.Name).ToList(),
            Volumes = s.VolumeGroups.SelectMany(g => g.Variants)
                .OrderBy(v => v.VolumeGroup!.Number)
                .Select(v => v.ToDto()).ToList()
        });
    }

    public async Task UpdateSeriesAsync(SeriesUpdateDto dto, CancellationToken token = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        var series = await context.Series
            .Include(s => s.Authors)
            .FirstOrDefaultAsync(s => s.Id == dto.Id, token);

        if (series is null)
        {
            _logger.LogWarning("Series {Id} not found for update", dto.Id);
            return;
        }

        series.Title = dto.Title;
        series.OriginalTitle = dto.OriginalTitle;
        series.Status = dto.Status;
        series.TotalVolumes = dto.TotalVolumes;

        var serviceFactory = new DomainServiceFactory(context);
        var authorService = serviceFactory.GetDomainService<IAuthorDomainService>();
        var resolvedAuthors = await authorService.GetOrCreateByNames(dto.Authors, token);

        series.Authors.Clear();
        foreach (var author in resolvedAuthors)
            series.Authors.Add(author);

        await context.SaveChangesAsync(token);
        _logger.LogInformation("Updated series {Id} ({Title})", series.Id, series.Title);
    }

    public async Task DeleteSeriesAsync(Guid seriesId, CancellationToken token = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(token);

        var series = await context.Series
            .Include(s => s.VolumeGroups)
                .ThenInclude(g => g.Variants)
            .FirstOrDefaultAsync(s => s.Id == seriesId, token);

        if (series is null)
        {
            _logger.LogWarning("Series {Id} not found for deletion", seriesId);
            return;
        }

        context.RemoveRange(series.VolumeGroups.SelectMany(g => g.Variants));
        context.RemoveRange(series.VolumeGroups);
        context.Remove(series);

        await context.SaveChangesAsync(token);
        _logger.LogInformation("Deleted series {Id} ({Title})", series.Id, series.Title);
    }
}
