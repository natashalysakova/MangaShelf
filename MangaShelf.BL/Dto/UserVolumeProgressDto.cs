namespace MangaShelf.BL.Dto;

public sealed class UserVolumeProgressDto
{
    public Guid SeriesId { get; init; }
    public Guid VolumeId { get; init; }
    public int? Number { get; init; }
    public bool IsOwned { get; init; }
    public bool IsGone { get; init; }
    public bool IsPreorder { get; init; }
    public bool HasStartedReading { get; init; }
    public bool IsPlanned { get; init; }
    public bool IsCurrentlyReading { get; init; }
    public bool IsCompleted { get; init; }
}
