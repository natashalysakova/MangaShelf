using MangaShelf.BL.Contracts;
using MangaShelf.BL.Dto;
using MangaShelf.DAL.Models;
using Riok.Mapperly.Abstractions;

namespace MangaShelf.BL.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
[UseStaticMapper(typeof(SeriesMapper))]
[UseStaticMapper(typeof(AuthorMapper))]
public static partial class VolumeMapper
{
    [MapPropertyFromSource(nameof(CardVolumeDto.SeriesName), Use = nameof(MapSeriesName))]
    [MapPropertyFromSource(nameof(CardVolumeDto.VolumeGroupId), Use = nameof(MapVolumeGroupId))]
    [MapPropertyFromSource(nameof(CardVolumeDto.Number), Use = nameof(MapVolumeNumber))]
    [MapProperty(nameof(Volume.ReleaseDate), nameof(CardVolumeDto.ReleaseDate), Use = nameof(MapDateTimeOffsetToString))]
    public static partial CardVolumeDto ToDto(this Volume volume);


    private static string? MapDateTimeOffsetToString(DateTimeOffset source) => source.ToLocalTime().ToString("dd.MM.yyyy");
    private static string? MapSeriesName(Volume volume) => volume.VolumeGroup?.Series?.Title;
    private static Guid MapVolumeGroupId(Volume volume) => volume.VolumeGroupId;
    private static int MapVolumeNumber(Volume volume) => volume.VolumeGroup?.Number ?? 0;
    private static int? MapNullableVolumeNumber(Volume volume) => volume.VolumeGroup?.Number;
    private static DateTime? MapNullableDateTimeOffsetToLocalDateTime(DateTimeOffset? source) => source?.LocalDateTime ?? null;
    private static DateTime? MapDateTimeOffsetToLocalDateTime(DateTimeOffset source) => source.LocalDateTime;
    private static Guid MapSeriesId(Volume volume) => volume.VolumeGroup?.SeriesId ?? Guid.Empty;
    private static string MapSeriesTitle(Volume volume) => volume.VolumeGroup?.Series?.Title ?? string.Empty;
    private static string? MapSeriesOriginalTitle(Volume volume) => volume.VolumeGroup?.Series?.OriginalTitle;
    private static string MapSeriesPublicId(Volume volume) => volume.VolumeGroup?.Series?.PublicId ?? string.Empty;
    private static SeriesStatus MapSeriesStatus(Volume volume) => volume.VolumeGroup?.Series?.Status ?? SeriesStatus.Unknown;
    private static SeriesType MapSeriesType(Volume volume) => volume.VolumeGroup?.Series?.Type ?? SeriesType.Unknown;
    private static int? MapSeriesTotalVolumes(Volume volume) => volume.VolumeGroup?.Series?.TotalVolumes;
    private static List<AuthorDto> MapSeriesAuthors(Volume volume) =>
        volume.VolumeGroup?.Series?.Authors.Select(AuthorMapper.ToDto).ToList() ?? new();


    [MapPropertyFromSource(nameof(VolumeDto.FullTitle), Use = nameof(MapFullTitle))]
    [MapPropertyFromSource(nameof(VolumeDto.Series), Use = nameof(MapSeriesToSimpleDto))]
    [MapPropertyFromSource(nameof(VolumeDto.Number), Use = nameof(MapVolumeNumber))]
    public static partial VolumeDto ToFullDto(this Volume volume);

    private static SeriesSimpleDto? MapSeriesToSimpleDto(Volume volume)
    {
        return volume.VolumeGroup?.Series?.ToDto();
    }

    private static string MapFullTitle(Volume volume)
    {
        return volume.GetFullVolumeName();
    }

    [MapProperty(nameof(VolumeEditDto.PreorderStart), nameof(Volume.PreorderStart), Use = nameof(MapNullableDateTimeOffsetToLocalDateTime))]
    [MapProperty(nameof(VolumeEditDto.ReleaseDate), nameof(Volume.ReleaseDate), Use = nameof(MapDateTimeOffsetToLocalDateTime))]
    [MapPropertyFromSource(nameof(VolumeEditDto.Cover), Use = nameof(ToCoverDto))]
    [MapPropertyFromSource(nameof(VolumeEditDto.Number), Use = nameof(MapNullableVolumeNumber))]
    [MapPropertyFromSource(nameof(VolumeEditDto.SeriesId), Use = nameof(MapSeriesId))]
    [MapPropertyFromSource(nameof(VolumeEditDto.SeriesTitle), Use = nameof(MapSeriesTitle))]
    [MapPropertyFromSource(nameof(VolumeEditDto.SeriesOriginalTitle), Use = nameof(MapSeriesOriginalTitle))]
    [MapPropertyFromSource(nameof(VolumeEditDto.SeriesPublicId), Use = nameof(MapSeriesPublicId))]
    [MapPropertyFromSource(nameof(VolumeEditDto.SeriesStatus), Use = nameof(MapSeriesStatus))]
    [MapPropertyFromSource(nameof(VolumeEditDto.SeriesType), Use = nameof(MapSeriesType))]
    [MapPropertyFromSource(nameof(VolumeEditDto.SeriesTotalVolumes), Use = nameof(MapSeriesTotalVolumes))]
    [MapPropertyFromSource(nameof(VolumeEditDto.SeriesAuthors), Use = nameof(MapSeriesAuthors))]
    public static partial VolumeEditDto ToEditDto(this Volume volume);

    public static VolumeCoverDto ToCoverDto(this Volume volume)
    {
        return new VolumeCoverDto
        {
            Id = volume.Id,
            PublicId = volume.PublicId,
            OriginalCover = volume.OriginalCoverUrl,
            SmallCover = volume.CoverImageUrlSmall,
            CroppedCover = volume.CoverImageUrl
        };
    }
}


