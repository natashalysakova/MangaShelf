namespace MangaShelf.DAL.Models;

public class VolumeGroup : BaseEntity
{
    public int? Number { get; set; }

    public Guid SeriesId { get; set; }
    public virtual Series? Series { get; set; }

    public virtual ICollection<Volume> Variants { get; set; } = new List<Volume>();
}
