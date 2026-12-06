using MangaShelf.BL.Contracts;
using MangaShelf.BL.Dto;
using MangaShelf.BL.Mappers;
using MangaShelf.Common.Helpers;
using MangaShelf.Common.Interfaces;
using MangaShelf.DAL;
using MangaShelf.DAL.DomainServices;
using MangaShelf.DAL.Exceptions;
using MangaShelf.DAL.Interfaces;
using MangaShelf.DAL.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MangaShelf.BL.Services;

public class VolumeService(
    ILogger<VolumeService> logger, 
    IDbContextFactory<MangaDbContext> dbContextFactory, 
    IImageManager imageManager) : IVolumeService
{
    public async Task<(IEnumerable<CardVolumeDto>, int)> GetAllVolumesAsync(IFilterOptions? paginationOptions = default, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var result = context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(g => g.Series)
                    .ThenInclude(s => s!.Authors)
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
                    .ThenInclude(s => s!.Publisher)
            .Include(v => v.Likes)
            .Where(x => x.IsPublishedOnSite)
            .Filter(paginationOptions);

        var resultList = await result
            .ApplyPagination(paginationOptions)
            .AsSplitQuery()
            .ToListAsync(token);

        var totalPages = await result.GetTotalPagesAsync(paginationOptions);

        return (resultList.Select(v => v.ToDto()), totalPages);
    }

    public async Task<IEnumerable<string>> FilterExistingVolumes(IEnumerable<string> volumesToParse, CancellationToken token = default)
    {
        if (volumesToParse == null || !volumesToParse.Any())
        {
            return Enumerable.Empty<string>();
        }

        using var context = dbContextFactory.CreateDbContext();

        var existingUrls = context.Volumes
            .Where(v => v.PurchaseUrl != null && volumesToParse.Contains(v.PurchaseUrl))
            .Where(v => !v.IsPreorder)
            .Select(v => v.PurchaseUrl!);

        // Return URLs that are in volumesToParse but not in existingUrls
        return volumesToParse.Except(await existingUrls.ToListAsync(token));
    }

    public async Task<IEnumerable<CardVolumeDto>> GetLatestPreorders(int count = 6, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volumeDomainService = new DomainServiceFactory(context).GetDomainService<IVolumeDomainService>();

        var volumes = volumeDomainService.GetLatestPreorders(count);

        return await volumes.Select(v => v.ToDto()).ToListAsync(token);
    }

    public async Task<IEnumerable<CardVolumeDto>> GetNewestReleases(int count = 6, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volumeDomainService = new DomainServiceFactory(context).GetDomainService<IVolumeDomainService>();

        var volumes = volumeDomainService.GetNewestReleases(count);

        return await volumes.Select(v => v.ToDto()).ToListAsync(token);
    }

    public async Task<VolumeDto?> GetFullVolumeByPublicIdAsync(string volumePublicId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volumeDomainService = new DomainServiceFactory(context).GetDomainService<IVolumeDomainService>();

        var volume = await volumeDomainService.GetAllFull().FirstOrDefaultAsync(x => x.PublicId == volumePublicId);
        if(volume == null)
        {
            
        }


        return volume!.ToFullDto();
    }

    public async Task<(IEnumerable<Volume>, int)> GetAllFullVolumesAsync(IFilterOptions paginationOptions, IEnumerable<Func<Volume, bool>>? filterFunctions, IEnumerable<SortDefinitions<Volume>> sortDefinitions, bool showDeleted = false, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volumeDomainService = new DomainServiceFactory(context).GetDomainService<IVolumeDomainService>();


        var result = volumeDomainService.GetAllFull();
        if(showDeleted)
        {
            result = result.IgnoreQueryFilters().Where(x => x.IsDeleted);
        }

        if (!sortDefinitions.Any())
        {
            result = result
                .OrderBy(x => x.VolumeGroup!.Series!.Title)
                    .ThenBy(x => x.VolumeGroup!.Number);
        }

        var resultList = await result.ToListAsync();

        if (sortDefinitions.Any())
        {
            var firstSort = sortDefinitions.First();

            if (firstSort.Descending)
            {
                resultList = resultList.OrderByDescending(firstSort.SortFunction).ToList();
            }
            else
            {
                resultList = resultList.OrderBy(firstSort.SortFunction).ToList();
            }
        }

        if (filterFunctions != null && filterFunctions.Any())
        {
            resultList = resultList
                .Where(x => filterFunctions.All(f => f(x))).ToList();
        }

        var totalVolumes = resultList.Count();


        resultList = resultList
            .Skip(paginationOptions.Skip)
            .Take(paginationOptions.Take).ToList();


        return (resultList, totalVolumes);
    }

    public async Task<IEnumerable<string>> GetAllTitlesAsync(CancellationToken stoppingToken)
    {
        using var context = dbContextFactory.CreateDbContext();

        var titles = await context.Volumes
            .AsNoTracking()
            .OrderBy(v => v.Title)
            .ToListAsync(stoppingToken);

        return titles.Select(v => v.Title).Distinct().ToList();
    }

    public async Task<UserVolumeStatusDto> GetVolumeStatusInfo(Guid volumeId, string? userId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        User? user = default;

        user = await context.Users
                    .Include(x => x.OwnedVolumes.Where(x => x.VolumeId == volumeId).OrderBy(v => v.Date))
                    .Include(x => x.Readings.Where(x => x.VolumeId == volumeId).OrderBy(x => x.StartedAt))
                    .Include(x => x.Likes.Where(x => x.VolumeId == volumeId))
                .FirstOrDefaultAsync(u => u.IdentityUserId == userId);

        if (user == null)
        {
            throw new Exception("User not found");
        }

        return user.ToUserVolumeStatusDto(volumeId);
    }



    public async Task<IEnumerable<CardVolumeDto>> GetVolumesBySeriesId(Guid seriesId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var volumes = context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(g => g.Series)
            .Where(v => v.VolumeGroup!.Series.Id == seriesId && v.IsPublishedOnSite)
            .OrderBy(v => v.VolumeGroup.Number);

        return await volumes.Select(v => v.ToDto()).ToListAsync(token);
    }

    public async Task<IEnumerable<CardVolumeDto>> GetVolumeVariants(Guid volumeId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var groupId = context.Volumes
            .Where(volume => volume.Id == volumeId)
            .Select(volume => (Guid?)volume.VolumeGroupId);

        var variants = context.Volumes
            .Include(volume => volume.VolumeGroup)
                .ThenInclude(group => group!.Series)
            .Where(volume => (Guid?)volume.VolumeGroupId == groupId.FirstOrDefault()
                && volume.Id != volumeId
                && volume.IsPublishedOnSite)
            .OrderBy(volume => volume.Title);

        return await variants.Select(volume => volume.ToDto()).ToListAsync(token);
    }

    public async Task<IReadOnlyList<VolumeGroupSelectionDto>> SearchVolumeGroupsAsync(Guid volumeId, string? searchTerm, CancellationToken token = default)
    {
        var normalizedSearchTerm = searchTerm?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedSearchTerm))
        {
            return [];
        }

        await using var context = await dbContextFactory.CreateDbContextAsync(token);
        var currentGroupId = await context.Volumes
            .Where(volume => volume.Id == volumeId)
            .Select(volume => (Guid?)volume.VolumeGroupId)
            .FirstOrDefaultAsync(token);

        if (currentGroupId is null)
        {
            return [];
        }

        var pattern = $"%{normalizedSearchTerm}%";
        var groups = context.VolumeGroups
            .AsNoTracking()
            .Where(group => group.Id != currentGroupId.Value && group.Series != null &&
                (EF.Functions.Like(group.Series.Title, pattern) ||
                 (group.Series.OriginalTitle != null && EF.Functions.Like(group.Series.OriginalTitle, pattern))));

        if (int.TryParse(normalizedSearchTerm, out var number))
        {
            groups = context.VolumeGroups
                .AsNoTracking()
                .Where(group => group.Id != currentGroupId.Value && group.Series != null &&
                    (group.Series.Title.Contains(normalizedSearchTerm) ||
                     (group.Series.OriginalTitle != null && group.Series.OriginalTitle.Contains(normalizedSearchTerm)) ||
                     group.Number == number));
        }

        return await groups
            .OrderBy(group => group.Series!.Title)
            .ThenBy(group => group.Number)
            .Take(20)
            .Select(group => new VolumeGroupSelectionDto
            {
                Id = group.Id,
                SeriesTitle = group.Series!.Title,
                SeriesType = group.Series.Type,
                Number = group.Number,
                FirstVolumeTitle = group.Variants
                    .OrderBy(volume => volume.CreatedAt)
                    .ThenBy(volume => volume.Id)
                    .Select(volume => volume.Title)
                    .FirstOrDefault(),
                VariantCount = group.Variants.Count
            })
            .ToListAsync(token);
    }

    public async Task<bool> RelinkVolumeVariantAsync(Guid volumeId, Guid targetVolumeGroupId, CancellationToken token = default)
    {
        await using var context = await dbContextFactory.CreateDbContextAsync(token);
        var volume = await context.Volumes.FirstOrDefaultAsync(item => item.Id == volumeId, token);
        var targetGroup = await context.VolumeGroups.FirstOrDefaultAsync(group => group.Id == targetVolumeGroupId, token);

        if (volume is null || targetGroup is null || volume.VolumeGroupId == targetVolumeGroupId)
        {
            logger.LogWarning("Unable to relink volume {VolumeId} to volume group {VolumeGroupId}", volumeId, targetVolumeGroupId);
            return false;
        }

        var sourceGroupId = volume.VolumeGroupId;
        volume.VolumeGroup = targetGroup;
        await RemoveVolumeGroupIfEmptyAsync(context, sourceGroupId, volumeId, token);
        await context.SaveChangesAsync(token);
        logger.LogInformation("Relinked volume {VolumeId} to volume group {VolumeGroupId}", volumeId, targetVolumeGroupId);
        return true;
    }

    public async Task<bool> CreateVolumeGroupAndRelinkAsync(Guid volumeId, VolumeGroupMoveRequestDto request, string createdBy, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Number < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request.Number), "Volume number cannot be negative.");
        }

        if (string.IsNullOrWhiteSpace(createdBy))
        {
            throw new ArgumentException("Creator is required.", nameof(createdBy));
        }

        var creatingNewSeries = !string.IsNullOrWhiteSpace(request.NewSeriesTitle);
        if (request.SeriesId.HasValue == creatingNewSeries ||
            (creatingNewSeries != request.PublisherId.HasValue) ||
            request.TargetGroupId.HasValue)
        {
            throw new InvalidOperationException("Select an existing series or provide a new series title and publisher.");
        }

        await using var context = await dbContextFactory.CreateDbContextAsync(token);
        var volume = await context.Volumes.FirstOrDefaultAsync(item => item.Id == volumeId, token);
        if (volume is null)
        {
            logger.LogWarning("Unable to create a volume group for missing volume {VolumeId}", volumeId);
            return false;
        }

        Series series;
        if (request.SeriesId.HasValue)
        {
            var existingSeries = await context.Series.FirstOrDefaultAsync(item => item.Id == request.SeriesId.Value, token);
            if (existingSeries is null)
            {
                logger.LogWarning("Unable to create a volume group for missing series {SeriesId}", request.SeriesId);
                return false;
            }

            series = existingSeries;
        }
        else
        {
            var publisher = await context.Publishers.FirstOrDefaultAsync(item => item.Id == request.PublisherId!.Value, token);
            if (publisher is null)
            {
                logger.LogWarning("Unable to create a series with missing publisher {PublisherId}", request.PublisherId);
                return false;
            }

            series = new Series
            {
                Title = request.NewSeriesTitle!.Trim(),
                Publisher = publisher,
                CreatedBy = createdBy
            };
            context.Series.Add(series);
        }

        var group = new VolumeGroup
        {
            Number = request.Number,
            Series = series,
            CreatedBy = createdBy
        };

        var sourceGroupId = volume.VolumeGroupId;
        context.VolumeGroups.Add(group);
        volume.VolumeGroup = group;

        await RemoveVolumeGroupIfEmptyAsync(context, sourceGroupId, volumeId, token);
        await context.SaveChangesAsync(token);
        logger.LogInformation("Created volume group {VolumeGroupId} and relinked volume {VolumeId}", group.Id, volumeId);
        return true;
    }

    private async Task RemoveVolumeGroupIfEmptyAsync(
        MangaDbContext context,
        Guid sourceGroupId,
        Guid movedVolumeId,
        CancellationToken token)
    {
        var hasOtherVariants = await context.Volumes.AnyAsync(
            volume => volume.VolumeGroupId == sourceGroupId && volume.Id != movedVolumeId,
            token);
        if (hasOtherVariants)
        {
            return;
        }

        var sourceGroup = await context.VolumeGroups.FirstOrDefaultAsync(group => group.Id == sourceGroupId, token);
        if (sourceGroup is not null)
        {
            context.VolumeGroups.Remove(sourceGroup);
        }
    }

    public async Task<bool> ChangePublishedStatus(Guid volumeId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var volume = context.Volumes.FirstOrDefault(v => v.Id == volumeId);

        volume.IsPublishedOnSite = !volume.IsPublishedOnSite;

        await context.SaveChangesAsync(token);

        return volume.IsPublishedOnSite;
    }

    public async Task<IEnumerable<ReviewDto>> GetReviews(Guid volumeId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var readings = await context.Readings
            .Include(r => r.User)
            .Where(r => r.VolumeId == volumeId && (r.Status != ReadingStatus.None || r.Status != ReadingStatus.PlanToRead) && (!string.IsNullOrEmpty(r.Review) || (r.Rating != null && r.Rating != 0)))
            .OrderByDescending(x=>x.CreatedAt)
            .ToListAsync(token);

        return readings.Select(r => r.ToReviewDto());
    }

    public async Task<Volume?> GetFullVolumeByIdAsync(Guid id, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volumeDomainService = new DomainServiceFactory(context).GetDomainService<IVolumeDomainService>();

        var volume = await volumeDomainService.GetAllFull().FirstOrDefaultAsync(x => x.Id == id);

        return volume;

    }

    public async Task<(UserVolumeStatusDto?, VolumeStatsDto)> ToggleWishlist(Guid volumeId, string userIdentityId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var user = await context.Users
            .Include(u => u.OwnedVolumes)
                .ThenInclude(ov => ov.Volume)
            .FirstOrDefaultAsync(u => u.IdentityUserId == userIdentityId, token);

        if (user == null)
        {
            throw new Exception("User not found");
        }

        var wishlistRecord = user.OwnedVolumes.FirstOrDefault(ov => ov.VolumeId == volumeId && ov.Status == VolumeStatus.Wishlist);
        if (wishlistRecord != null)
        {
            wishlistRecord.IsDeleted = true;
        }
        else
        {
            var volume = await context.Volumes.FirstOrDefaultAsync(v => v.Id == volumeId, token);
            if (volume == null)
            {
                throw new Exception("Volume not found");
            }
            wishlistRecord = new Ownership
            {
                User = user,
                Volume = volume,
                Date = DateTime.Now,
                Status = VolumeStatus.Wishlist,
                Type = VolumeType.Physical
            };
            user.OwnedVolumes.Add(wishlistRecord);
        }

        await context.SaveChangesAsync(token);

        return (await GetVolumeStatusInfo(volumeId, userIdentityId, token), await GetVolumeStats(volumeId, token));
    }

    public async Task<(UserVolumeStatusDto?, VolumeStatsDto)> ToggleLike(Guid volumeId, string userIdentityId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var user = await context.Users
            .Include(u => u.Likes)
                .ThenInclude(ov => ov.Volume)
            .FirstOrDefaultAsync(u => u.IdentityUserId == userIdentityId, token);

        if (user == null)
        {
            throw new Exception("User not found");
        }

        var likeRecord = user.Likes.FirstOrDefault(ov => ov.VolumeId == volumeId);
        if (likeRecord != null)
        {
            likeRecord.Status = likeRecord.Status switch
            {
                LikeStatus.Liked => LikeStatus.None,
                LikeStatus.None => LikeStatus.Liked,
                _ => LikeStatus.Liked,
            };
        }
        else
        {
            var volume = await context.Volumes.FirstOrDefaultAsync(v => v.Id == volumeId, token);
            if (volume == null)
            {
                throw new Exception("Volume not found");
            }

            likeRecord = new Likes
            {
                User = user,
                Volume = volume,
                Status = LikeStatus.Liked
            };
            user.Likes.Add(likeRecord);
        }

        await context.SaveChangesAsync(token);


        return (await GetVolumeStatusInfo(volumeId, userIdentityId, token), await GetVolumeStats(volumeId, token));
    }

    public async Task<(UserVolumeStatusDto?, VolumeStatsDto)> AddEditOwnershipAsync(Ownership ownership, string userIdentityId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .Include(x => x.Owners)
            .FirstOrDefaultAsync(v => v.Id == ownership.VolumeId);
        var user = await context.Users.FirstOrDefaultAsync(u => u.IdentityUserId == userIdentityId, token);
        if (user == null) {
            throw new Exception("User not found");
        }

        DetachExisting(ownership, context);
        
        ownership.UserId = user.Id;

        context.Ownerships.Update(ownership);
        await context.SaveChangesAsync(token);

        return (await GetVolumeStatusInfo(volume.Id, user.IdentityUserId, token), await GetVolumeStats(volume.Id, token));
    }

    public async Task<VolumeStatsDto> GetVolumeStats(Guid volumeId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var stats = await context.Volumes
            .Where(v => v.Id == volumeId)
            .Select(v => new VolumeStatsDto
            {
                OwnersCount = v.Owners.Count(x => x.Status == VolumeStatus.Own) - v.Owners.Count(x => x.Status == VolumeStatus.Gone),
                PreordersCount = v.Owners.Count(o => o.Status == VolumeStatus.Preorder),
                WishlistsCount = v.Owners.Count(o => o.Status == VolumeStatus.Wishlist),
                ReadersCount = v.Readers.Count(x => x.Status == ReadingStatus.Reading),
                CompletedCount = v.Readers.Count(r => r.Status == ReadingStatus.Completed),
                LikesCount = v.Likes.Count(r => r.Status == LikeStatus.Liked),
                AvgRating = v.AvgRating
            })
            .FirstOrDefaultAsync(token);

        return stats ?? throw new InvalidOperationException($"Volume {volumeId} not found.");
    }

    public async Task<(UserVolumeStatusDto, VolumeStatsDto)> RemoveOwnershipAsync(Guid ownershipId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var ownership = await context.Ownerships
            .Include(o => o.User)
            .Include(o => o.Volume)
            .FirstOrDefaultAsync(o => o.Id == ownershipId, token);
        if (ownership == null)
        {
            throw new Exception("Ownership not found");
        }

        context.Ownerships.Remove(ownership);
        await context.SaveChangesAsync();

        return (
            await GetVolumeStatusInfo(ownership.VolumeId, ownership.User.IdentityUserId, token),
            await GetVolumeStats(ownership.VolumeId, token));
    }

    public async Task<bool> DeleteVolume(Guid volumeId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(v => v.Id == volumeId, token);
        if (volume == null)
        {
            throw new Exception("Volume not found");
        }

        if (volume.IsDeleted)
        {
            volume.IsDeleted = false;
        }
        else
        {
            context.Volumes.Remove(volume);
        }

        await context.SaveChangesAsync(token);
        return volume.IsDeleted;
    }

    public async Task<(UserVolumeStatusDto, VolumeStatsDto)> AddEditReadingAsync(Reading reading, string userIdentityId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .Include(x => x.Readers)
            .FirstOrDefaultAsync(v => v.Id == reading.VolumeId);
        var user = await context.Users.FirstOrDefaultAsync(u => u.IdentityUserId == userIdentityId, token);
        if(reading.UserId == default)
        {
            reading.UserId = user.Id;
        }

        DetachExisting(reading, context);

        context.Readings.Update(reading);

        var avgRating = volume.Readers.Where(x => x.Rating != null && x.Rating.Value != 0);
        if (avgRating.Any())
        {
            volume.AvgRating = avgRating.Average(x => x.Rating!.Value);
        }

        await context.SaveChangesAsync(token);

        return (await GetVolumeStatusInfo(volume.Id, user.IdentityUserId), await GetVolumeStats(volume.Id));
    }

    private static void DetachExisting<T>(T entity, MangaDbContext context) where T : BaseEntity
    {
        var existingEntry = context.ChangeTracker.Entries<T>()
            .FirstOrDefault(e => e.Entity.Id == entity.Id);

        if (existingEntry != null)
        {
            existingEntry.State = EntityState.Detached;
        }
    }

    public async Task<(UserVolumeStatusDto, VolumeStatsDto)> RemoveReadingAsync(Guid readingId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var reading = await context.Readings
            .Include(o => o.User)
            .Include(o => o.Volume)
            .FirstOrDefaultAsync(o => o.Id == readingId);
        if (reading == null)
        {
            throw new Exception("Reading not found");
        }

        context.Readings.Remove(reading);
        await context.SaveChangesAsync();

        return (
            await GetVolumeStatusInfo(reading.VolumeId, reading.User.IdentityUserId),
            await GetVolumeStats(reading.VolumeId));
    }

    public async Task<(IEnumerable<CardVolumeDto>, int, IEnumerable<UserVolumeStatusDto>)> GetAllVolumesAsyncWithUserInfo(string? userId, IFilterOptions? paginationOptions = null, CancellationToken token = default)
    {
        var volumes = await GetAllVolumesAsync(paginationOptions, token);

        var userVolumeStatuses = new List<UserVolumeStatusDto>();

        if (!string.IsNullOrEmpty(userId))
        {
            foreach (var volume in volumes.Item1)
            {
                var status = await GetVolumeStatusInfo(volume.Id, userId, token);
                userVolumeStatuses.Add(status);
            }
        }

        return (volumes.Item1, volumes.Item2, userVolumeStatuses);
    }

    public async Task<Reading?> GetReading(Guid id, CancellationToken token = default)
    {
        var context = dbContextFactory.CreateDbContext();
        return  await context.Readings.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, token);
    }

    public Task<Ownership?> GetOwnership(Guid id, CancellationToken token = default)
    {
        var context = dbContextFactory.CreateDbContext();
        return context.Ownerships.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, token);
    }

    public async Task<CardVolumeDto> GetVolumeCardById(Guid volumeId, CancellationToken token = default)
    {
        var context = dbContextFactory.CreateDbContext();
        var volume = await context.Volumes
            .Include(x => x.VolumeGroup)
                .ThenInclude(x => x!.Series)
            .FirstAsync(x => x.Id == volumeId);
        return volume.ToDto();
    }

    public Task<VolumeEditDto> GetFullVolumeForEdit(Guid volumeId, CancellationToken token = default)
    {
        var context = dbContextFactory.CreateDbContext();
        var volume = context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
                    .ThenInclude(s => s!.Authors)
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
                    .ThenInclude(s => s!.Publisher)
            .FirstOrDefault(v => v.Id == volumeId);

        if (volume == null)
        {
            throw new Exception("Volume not found");
        }

        return Task.FromResult(volume.ToEditDto());
    }

    public async Task<VolumeEditDto> Update(VolumeEditDto volumeDto, CancellationToken token = default)
    {
        if (volumeDto == null)
        {
            throw new ArgumentNullException(nameof(volumeDto));
        }

        using var context = dbContextFactory.CreateDbContext();

        var volume = context.Volumes
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
                    .ThenInclude(s => s!.Authors)
            .Include(v => v.VolumeGroup)
                .ThenInclude(vg => vg!.Series)
                    .ThenInclude(s => s!.Publisher)
            .FirstOrDefault(v => v.Id == volumeDto.Id);
        if (volume == null)
        {
            throw new Exception("Volume not found");
        }

        if (volume.VolumeGroup!.SeriesId != volumeDto.SeriesId)
        {
            var reassignedSeries = context.Series
                .Include(s => s.Authors)
                .Include(s => s.Publisher)
                .FirstOrDefault(s => s.Id == volumeDto.SeriesId);

            if (reassignedSeries == null)
            {
                throw new Exception("Series not found");
            }

            volume.VolumeGroup.Series = reassignedSeries;
            volume.VolumeGroup.SeriesId = reassignedSeries.Id;
        }

        var date = volumeDto.ReleaseDate!.Value;
        var offset = TimeZoneInfo.Local.GetUtcOffset(date);

        volume.ReleaseDate = new DateTimeOffset(date, offset);
        volume.PreorderStart = volumeDto.PreorderStart;
        volume.Title = volumeDto.Title;
        volume.VolumeGroup.Number = volumeDto.Number;
        volume.ISBN = VolumeHelper.NormalizedIsbn(volumeDto.ISBN);
        volume.AgeRestriction = volumeDto.AgeRestriction;
        volume.Description = volumeDto.Description;

        volume.VolumeGroup.Series!.Title = volumeDto.SeriesTitle;
        volume.VolumeGroup.Series.OriginalTitle = volumeDto.SeriesOriginalTitle;
        volume.VolumeGroup.Series.TotalVolumes = volumeDto.SeriesTotalVolumes;
        volume.VolumeGroup.Series.Status = volumeDto.SeriesStatus;
        volume.VolumeGroup.Series.Type = volumeDto.SeriesType;

        volume.Type = volumeDto.Type;

        UpdateAuthors(volumeDto, volume);

        volume.VolumeGroup.SeriesId = volume.VolumeGroup.Series.Id;

        if (!string.IsNullOrWhiteSpace(volume.VolumeGroup.Series.PublicId))
        {
            volumeDto.SeriesPublicId = volume.VolumeGroup.Series.PublicId;
        }

        volumeDto.SeriesId = volume.VolumeGroup.Series.Id;

        await context.SaveChangesAsync(token);

        return volume.ToEditDto();
    }

    private static void UpdateAuthors(VolumeEditDto volumeDto, Volume volume)
    {
        var series = volume.VolumeGroup!.Series!;
        var existingAuthors = series.Authors.ToList();
        var updatedAuthors = volumeDto.SeriesAuthors.Select(a => new Author { Name = a.Name }).ToList();

        // Remove authors that are no longer associated
        foreach (var existingAuthor in existingAuthors)
        {
            if (!updatedAuthors.Any(a => a.Name == existingAuthor.Name))
            {
                series.Authors.Remove(existingAuthor);
            }
        }

        // Add new authors that are not already associated
        foreach (var updatedAuthor in updatedAuthors)
        {
            if (!existingAuthors.Any(a => a.Name == updatedAuthor.Name))
            {
                series.Authors.Add(updatedAuthor);
            }
        }
    }

    public async Task<IEnumerable<UserVolumeCard>> GetUserVolumes(string userIdentityId, IUserShelfFilterOptions filterOptions, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var user = await context.Users
            .Include(x => x.Likes)
            .FirstOrDefaultAsync(u => u.IdentityUserId == userIdentityId, token);

        if (user == null)
        {
            throw new Exception("User not found");
        }

        var ownerships = await context.Ownerships
            .Where(o => o.UserId == user.Id)
            .Include(o => o.Volume)
                .ThenInclude(v => v.VolumeGroup)
                    .ThenInclude(g => g.Series)
            .OrderByDescending(o => o.Date)
            .ToListAsync(token);

        var query = ownerships
            .GroupBy(o => o.VolumeId)
            .Select(g => g.First())
            .ToList();

        var hasLibraryHistoryByVolume = ownerships
            .GroupBy(o => o.VolumeId)
            .ToDictionary(
                g => g.Key,
                g => g.Any(o => o.Status is VolumeStatus.Own or VolumeStatus.Preorder or VolumeStatus.Gone));

        var volumeIds = query.Select(o => o.VolumeId).ToList();

        var readings = await context.Readings
            .Where(r => r.UserId == user.Id && volumeIds.Contains(r.VolumeId))
            .ToListAsync(token);

        var likedVolumeIds = user.Likes
            .Where(x => x.Status == LikeStatus.Liked)
            .Select(x => x.VolumeId)
            .ToHashSet();

        return query
            .Where(o => MatchesShelfFilter(o, readings, likedVolumeIds, hasLibraryHistoryByVolume, filterOptions))
            .Select(o => o.ToUserVolumeCard(readings));
    }

    public async Task<IEnumerable<UserVolumeProgressDto>> GetUserVolumeProgress(string userIdentityId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var userId = await context.Users
            .AsNoTracking()
            .Where(user => user.IdentityUserId == userIdentityId)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(token);

        if (userId is null)
        {
            throw new InvalidOperationException("User not found");
        }

        return await context.Volumes
            .AsNoTracking()
            .Where(volume => volume.Owners.Any(ownership => ownership.UserId == userId.Value)
                || volume.Readers.Any(reading => reading.UserId == userId.Value))
            .Select(volume => new UserVolumeProgressDto
            {
                SeriesId = volume.VolumeGroup!.SeriesId,
                VolumeId = volume.Id,
                Number = volume.VolumeGroup.Number,
                IsOwned = volume.Owners
                    .Where(ownership => ownership.UserId == userId.Value)
                    .OrderByDescending(ownership => ownership.Date)
                    .Select(ownership => (VolumeStatus?)ownership.Status)
                    .FirstOrDefault() == VolumeStatus.Own,
                IsGone = volume.Owners
                    .Where(ownership => ownership.UserId == userId.Value)
                    .OrderByDescending(ownership => ownership.Date)
                    .Select(ownership => (VolumeStatus?)ownership.Status)
                    .FirstOrDefault() == VolumeStatus.Gone,
                IsPreorder = volume.Owners
                    .Where(ownership => ownership.UserId == userId.Value)
                    .OrderByDescending(ownership => ownership.Date)
                    .Select(ownership => (VolumeStatus?)ownership.Status)
                    .FirstOrDefault() == VolumeStatus.Preorder,
                HasStartedReading = volume.Readers.Any(reading => reading.UserId == userId.Value
                    && reading.Status != ReadingStatus.PlanToRead),
                IsPlanned = volume.Readers
                    .Where(reading => reading.UserId == userId.Value)
                    .OrderByDescending(reading => reading.StartedAt)
                    .Select(reading => (ReadingStatus?)reading.Status)
                    .FirstOrDefault() == ReadingStatus.PlanToRead,
                IsCurrentlyReading = volume.Readers
                    .Where(reading => reading.UserId == userId.Value)
                    .OrderByDescending(reading => reading.StartedAt)
                    .Select(reading => (ReadingStatus?)reading.Status)
                    .FirstOrDefault() == ReadingStatus.Reading,
                IsCompleted = volume.Readers
                    .Where(reading => reading.UserId == userId.Value)
                    .OrderByDescending(reading => reading.StartedAt)
                    .Select(reading => (ReadingStatus?)reading.Status)
                    .FirstOrDefault() == ReadingStatus.Completed
            })
            .ToListAsync(token);
    }

    public async Task<IEnumerable<CardVolumeDto>> GetWishlistedVolumes(string userIdentityId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volumeIds = await context.Users
            .AsNoTracking()
            .Where(user => user.IdentityUserId == userIdentityId)
            .SelectMany(user => user.OwnedVolumes
                .Where(ownership => ownership.Status == VolumeStatus.Wishlist)
                .Select(ownership => ownership.VolumeId))
            .Distinct()
            .ToListAsync(token);

        var volumes = await context.Volumes
            .AsNoTracking()
            .Where(volume => volumeIds.Contains(volume.Id))
            .Include(volume => volume.VolumeGroup)
                .ThenInclude(group => group!.Series)
            .ToListAsync(token);

        return volumes.Select(v => v.ToDto());
    }

    public async Task<LibraryTimelineDto> GetUserLibraryTimeline(string userIdentityId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var userId = await context.Users
            .AsNoTracking()
            .Where(user => user.IdentityUserId == userIdentityId)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(token);

        if (userId is null)
        {
            throw new InvalidOperationException("User not found");
        }

        var ownedVolumeDates = await context.Ownerships
            .AsNoTracking()
            .Where(ownership => ownership.UserId == userId.Value && ownership.Status == VolumeStatus.Own)
            .GroupBy(ownership => ownership.VolumeId)
            .Select(group => group.Min(ownership => ownership.Date))
            .ToListAsync(token);

        var completedVolumeDates = await context.Readings
            .AsNoTracking()
            .Where(reading => reading.UserId == userId.Value
                && reading.Status == ReadingStatus.Completed)
            .GroupBy(reading => reading.VolumeId)
            .Select(group => group.Min(reading => reading.FinishedAt ?? reading.StartedAt))
            .ToListAsync(token);

        return new LibraryTimelineDto
        {
            OwnedVolumeDates = ownedVolumeDates,
            CompletedVolumeDates = completedVolumeDates
        };
    }

    private static bool MatchesShelfFilter(
        Ownership ownership,
        IEnumerable<Reading> readings,
        ISet<Guid> likedVolumeIds,
        IReadOnlyDictionary<Guid, bool> hasLibraryHistoryByVolume,
        IUserShelfFilterOptions filterOptions)
    {
        if (filterOptions.CurrentOwnershipStatuses?.Any() == true && !filterOptions.CurrentOwnershipStatuses.Contains(ownership.Status))
        {
            return false;
        }

        var volumeReadings = readings
            .Where(r => r.VolumeId == ownership.VolumeId)
            .ToList();

        var currentReadingStatus = volumeReadings
            .OrderByDescending(r => r.StartedAt)
            .FirstOrDefault()?.Status ?? ReadingStatus.None;

        if (filterOptions.CurrentReadingStatuses?.Any() == true && !filterOptions.CurrentReadingStatuses.Contains(currentReadingStatus))
        {
            return false;
        }

        if (filterOptions.IsLiked.HasValue && filterOptions.IsLiked.Value != likedVolumeIds.Contains(ownership.VolumeId))
        {
            return false;
        }

        if (filterOptions.MinRating.HasValue || filterOptions.MaxRating.HasValue)
        {
            var ratings = volumeReadings
                .Where(r => r.Rating.HasValue)
                .Select(r => r.Rating!.Value)
                .ToList();

            if (!ratings.Any())
            {
                return false;
            }

            var averageRating = ratings.Average();

            if (filterOptions.MinRating.HasValue && averageRating < filterOptions.MinRating.Value)
            {
                return false;
            }

            if (filterOptions.MaxRating.HasValue && averageRating > filterOptions.MaxRating.Value)
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(filterOptions.SearchTerm))
        {
            var searchTerm = filterOptions.SearchTerm.Trim();
            var fullTitle = ownership.Volume?.GetFullVolumeName() ?? string.Empty;
            var number = ownership.Volume?.VolumeGroup?.Number?.ToString() ?? string.Empty;

            if (!fullTitle.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) &&
                !number.Contains(searchTerm, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    public async Task<VolumeCoverDto> UpdateImages(VolumeCoverDto volumeCover, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();
        var volume = await context.Volumes.FindAsync(volumeCover.Id, token);

        if (volume == null)
        {
            throw new EntityNotFoundException();
        }

        volume.OriginalCoverUrl = volumeCover.OriginalCover;
        volume.CoverImageUrlSmall = volumeCover.SmallCover;
        volume.CoverImageUrl = volumeCover.CroppedCover;

        await context.SaveChangesAsync(token);

        return volume.ToCoverDto();
    }

    public async Task<VolumeTitle> GetVolumeTitle(string publicId, CancellationToken token = default)
    {
        using var context = dbContextFactory.CreateDbContext();

        var volume = await context.Volumes
            .Include(x => x.VolumeGroup)
                .ThenInclude(group => group!.Series)
            .SingleOrDefaultAsync(x => x.PublicId == publicId);
        
        if(volume == null)
        {
            throw new EntityNotFoundException();
        }

        return new VolumeTitle()
        {
            FullTitle = volume.GetFullVolumeName(),
            OriginalTitle = volume.VolumeGroup!.Series!.OriginalTitle
        };
    }

    public async Task<Reading?> GetActiveReading(Guid volumeId, string userId)
    {
        using var context = dbContextFactory.CreateDbContext();

        var user = await context.Users
            .AsNoTracking()
            .Include(x=>x.Readings)
            .Where(x => x.IdentityUserId == userId)
            .SingleAsync();

        var readings = user.Readings.Where(x => 
            x.VolumeId == volumeId && 
            (x.Status == ReadingStatus.Reading || x.Status == ReadingStatus.OnHold || x.Status == ReadingStatus.PlanToRead))
            .OrderBy(x=>x.StartedAt).LastOrDefault();

        readings?.User = null;
        readings?.Volume = null;

        return readings;
    }
}