using System.Linq.Expressions;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL.Models;
using Microsoft.EntityFrameworkCore;

namespace MangaShelf.DAL.DomainServices;

public static class PaginationExtention
{
    public static IQueryable<T> ApplyPagination<T>(this IQueryable<T> query, IFilterOptions? paginationOptions)
    {
        if (paginationOptions is null)
        {
            return query;
        }
        
        if (paginationOptions.Take != 0)
        {
            query = query.Skip(paginationOptions.Skip).Take(paginationOptions.Take);
        }

        return query;
    }

    public static async Task<int> GetTotalPagesAsync<T>(this IQueryable<T> query, IFilterOptions? paginationOptions)
    {
        if (paginationOptions is null || paginationOptions.Take == 0)
        {
            return 1;
        }

        var totalCount = await query.CountAsync();
        var pagesCount = (double)totalCount / paginationOptions!.Take;
        var totalPages = (int)Math.Ceiling(pagesCount);

        return totalPages;
    }

    public static IQueryable<Volume> Filter(this IQueryable<Volume> query, IFilterOptions? paginationOptions)
    {
        if (paginationOptions is null)
        {
            return query;
        }

        if (paginationOptions.SeriesType.HasValue)
        {
            query = query.Where(x => x.VolumeGroup!.Series!.Type == (SeriesType)paginationOptions.SeriesType.Value);
        }

        if (paginationOptions?.ReleaseFilter != ReleaseFilter.None)
        {
            switch (paginationOptions!.ReleaseFilter)
            {
                case ReleaseFilter.Released:
                    query = query.Where(x => x.IsPreorder == false);
                    break;
                case ReleaseFilter.Preorder:
                    query = query.Where(x => x.IsPreorder == true);
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(paginationOptions?.Search))
        {
            var searchTerms = paginationOptions.Search
                .Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

            foreach (var searchTerm in searchTerms)
            {
                var likePattern = $"%{searchTerm}%";
                var isVolumeNumber = int.TryParse(searchTerm, out var parsedNumber);

                var matchedPublisherIds = query
                    .Select(x => new { x.VolumeGroup!.Series!.PublisherId, x.VolumeGroup.Series.Publisher!.AlternativeNames })
                    .Distinct()
                    .AsEnumerable()
                    .Where(x => x.AlternativeNames.Any(n => n.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)))
                    .Select(x => x.PublisherId)
                    .ToList();

                // Chain WHERE clauses so every token must match at least one searchable field.
                query = query.Where(x =>
                    EF.Functions.Like(x.Title!, likePattern) ||
                    EF.Functions.Like(x.VolumeGroup!.Series!.Title, likePattern) ||
                    EF.Functions.Like(x.VolumeGroup.Series.OriginalTitle, likePattern) ||
                    EF.Functions.Like(x.VolumeGroup.Series.Publisher!.Name, likePattern) ||
                    matchedPublisherIds.Contains(x.VolumeGroup.Series.PublisherId) ||
                    x.VolumeGroup.Series.Authors.Any(a => EF.Functions.Like(a.Name, likePattern)) ||
                    (isVolumeNumber && x.VolumeGroup.Number == parsedNumber));
            }
        }

        Func<IQueryable<Volume>, Expression<Func<Volume, object>>, IOrderedQueryable<Volume>> orderBy =
            paginationOptions.OrderIsAsc
                ? Queryable.OrderBy
                : Queryable.OrderByDescending;

        switch (paginationOptions.OrderBy)
        {
            case OrderBy.SeriesTitle:
                query = orderBy(query, x => x.VolumeGroup!.Series!.Title).ThenBy(x => x.VolumeGroup!.Number);
                break;
            case OrderBy.ReleaseDate:
                query = orderBy(query, x => x.ReleaseDate);
                break;
            case OrderBy.Popularity:
                query = orderBy(query, x => x.Likes.Count);
                break;
            case OrderBy.Rating:
                query = orderBy(query, x => x.AvgRating);
                break;
            case OrderBy.NewAdditions:
                query = orderBy(query, x => x.CreatedAt);
                break;
        }

        return query;
    }

    public static IQueryable<Ownership> Filter(this IQueryable<Ownership> query, IUserShelfFilterOptions? filterOptions)
    {
        if (filterOptions is null)
        {
            return query;
        }

        return query;
    }
}
