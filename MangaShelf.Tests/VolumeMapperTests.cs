using MangaShelf.BL.Mappers;
using MangaShelf.DAL.Models;
using Xunit;

namespace MangaShelf.Tests;

public class VolumeMapperTests
{
    [Fact]
    public void ToDto_MapsNumberFromVolumeGroup()
    {
        var series = new Series { Id = Guid.NewGuid(), Title = "Test Series" };
        var group = new VolumeGroup
        {
            Id = Guid.NewGuid(),
            Number = 2,
            SeriesId = series.Id,
            Series = series
        };
        var volume = new Volume
        {
            Id = Guid.NewGuid(),
            Title = "Volume 2",
            CoverImageUrlSmall = "cover.jpg",
            PurchaseUrl = "https://example.com/volume-2",
            VolumeGroupId = group.Id,
            VolumeGroup = group,
            ReleaseDate = DateTimeOffset.UtcNow,
            CreatedBy = "TestSystem"
        };

        var dto = volume.ToDto();

        Assert.Equal(2, dto.Number);
    }
}
