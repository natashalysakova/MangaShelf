namespace MangaShelf.BL.Dto;

public class LibraryTimelineDto
{
    public List<DateTimeOffset> OwnedVolumeDates { get; set; } = [];
    public List<DateTimeOffset> CompletedVolumeDates { get; set; } = [];
}
