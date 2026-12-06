using MangaShelf.Common.Interfaces;
using MangaShelf.Common.Models;
using MangaShelf.DAL.Interfaces;
using MangaShelf.DAL.Models;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace MangaShelf.DAL.DomainServices;

public class VolumeDomainService : BaseDomainService<Volume>, IVolumeDomainService
{
    internal VolumeDomainService(MangaDbContext context) : base(context)
    {

    }

    public async Task<Volume?> FindVolumeFromParsedInfo(Guid seriesId, VolumeInfoRequest volumeInfo)
    {
        var query = _context.Volumes
            .Include(x => x.VolumeGroup)
                .ThenInclude(x => x!.Series)
            .Where(x => x.VolumeGroup!.SeriesId == seriesId)
            .IgnoreQueryFilters();

        if (!string.IsNullOrWhiteSpace(volumeInfo.ISBN))
        {
            var volumeByISBN = await FindSingleMatchOrDefault(query, x => x.ISBN == volumeInfo.ISBN);
            if(volumeByISBN != null)
            {
                return volumeByISBN;
            }
        }

        if (!string.IsNullOrWhiteSpace(volumeInfo.Url))
        {
            var volumeByUrl = await FindSingleMatchOrDefault(query, x => x.PurchaseUrl == volumeInfo.Url);
            if (volumeByUrl != null)
            {
                return volumeByUrl;
            }
        }
        
        if (volumeInfo.VolumeNumber != null)
            return null;

        return await FindSingleMatchOrDefault(query, x =>
            x.VolumeGroup!.SeriesId == seriesId &&
            x.Title == volumeInfo.Title);
    }

    public Task<VolumeGroup?> FindVolumeGroupFromParsedInfo(Guid seriesId, int number, CancellationToken token = default)
    {
        return _context.VolumeGroups
            .Include(group => group.Series)
            .Where(group => group.SeriesId == seriesId && group.Number == number)
            .OrderBy(group => group.CreatedAt)
            .ThenBy(group => group.Id)
            .FirstOrDefaultAsync(token);
    }

    public async Task<VolumeGroup?> FindVolumeGroupFromParsedInfo(Guid seriesId, string title, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(title))
            return null;

        var existingTitles = await _context.Volumes
            .IgnoreQueryFilters()
            .Where(volume => volume.VolumeGroup!.SeriesId == seriesId && volume.Title != null)
            .Select(volume => new { volume.VolumeGroupId, volume.Title })
            .ToListAsync(token);

        var matchingGroupIds = existingTitles
            .Where(volume => !string.IsNullOrWhiteSpace(volume.Title)
                && (volume.Title.Contains(title, StringComparison.OrdinalIgnoreCase)
                    || title.Contains(volume.Title, StringComparison.OrdinalIgnoreCase)))
            .Select(volume => volume.VolumeGroupId)
            .Distinct()
            .Take(2)
            .ToList();

        if (matchingGroupIds.Count != 1)
            return null;

        return await _context.VolumeGroups
            .IgnoreQueryFilters()
            .Include(group => group.Series)
            .FirstOrDefaultAsync(group => group.Id == matchingGroupIds[0], token);
    }

    private static async Task<Volume?> FindSingleMatchOrDefault(IQueryable<Volume> query, Expression<Func<Volume, bool>> predicate)
    {
        var matches = await query
            .Where(predicate)
            .Take(2)
            .ToListAsync();

        return matches.Count == 1 ? matches[0] : null;
    }

    public IQueryable<Volume> GetAllFullPaginated(IFilterOptions? paginationOptions = default)
    {
        return GetAllFull()
            .Filter(paginationOptions)
            .ApplyPagination(paginationOptions);
    }

    public IQueryable<Volume> GetAllFull()
    {
        var query = _context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
                    .ThenInclude(s => s!.Publisher)
                        .ThenInclude(p => p.Country)
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
                    .ThenInclude(s => s!.Authors);


        return query;
    }

    public IQueryable<Volume> GetAllWithSeries(IFilterOptions? paginationOptions = default)
    {
        return _context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .Filter(paginationOptions)
            .ApplyPagination(paginationOptions);
    }


    public Volume? GetFullVolume(Guid id)
    {
        return GetAllFull()
            .FirstOrDefault(v => v.Id == id);
    }

    public IQueryable<Volume> GetLatestPreorders(int count)
    {
        return _context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .Where(v => v.IsPreorder && v.IsPublishedOnSite)
            .OrderByDescending(v => v.PreorderStart)
            .Take(count);
    }

    public IQueryable<Volume> GetNewestReleases(int count)
    {
        return _context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
            .Where(v => !v.IsPreorder && v.IsPublishedOnSite)
            .OrderByDescending(v => v.ReleaseDate)
            .Take(count);
    }
}
