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
        
        if(volumeInfo.VolumeNumber != null)
        {
            return await FindSingleMatchOrDefault(query, x =>
                x.VolumeGroup!.SeriesId == seriesId &&
                x.VolumeGroup.Number == volumeInfo.VolumeNumber);
        }


        return await FindSingleMatchOrDefault(query, x =>
            x.VolumeGroup!.SeriesId == seriesId &&
            x.Title == volumeInfo.Title);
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
