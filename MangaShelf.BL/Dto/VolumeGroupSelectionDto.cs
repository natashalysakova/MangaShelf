namespace MangaShelf.BL.Dto;

public class VolumeGroupSelectionDto
{
    public Guid Id { get; set; }
    public required string SeriesTitle { get; set; }
    public int? Number { get; set; }
    public string? FirstVolumeTitle { get; set; }
    public int VariantCount { get; set; }
}
