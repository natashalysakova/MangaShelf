namespace MangaShelf.BL.Dto;

public class VolumeGroupMoveRequestDto
{
    public Guid? TargetGroupId { get; set; }
    public Guid? SeriesId { get; set; }
    public string? NewSeriesTitle { get; set; }
    public Guid? PublisherId { get; set; }
    public int? Number { get; set; }
}
