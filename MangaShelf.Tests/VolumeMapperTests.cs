using MangaShelf.BL.Mappers;
using MangaShelf.DAL.Models;
using Xunit;

namespace MangaShelf.Tests;

public class VolumeMapperTests
{
    [Fact]
    public void ToEditDto_MapsVolumeGroupId()
    {
        var groupId = Guid.NewGuid();
        var volume = new Volume
        {
            VolumeGroupId = groupId,
            ReleaseDate = DateTimeOffset.UtcNow
        };

        var dto = volume.ToEditDto();

        Assert.Equal(groupId, dto.VolumeGroupId);
    }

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

    [Theory]
    [InlineData(2, 2)]
    [InlineData(0, 0)]
    [InlineData(null, 0)]
    public void DetailAndEditDtos_MapNumberFromVolumeGroup(int? groupNumber, int expectedDetailNumber)
    {
        var series = new Series { Id = Guid.NewGuid(), Title = "Test Series" };
        var group = new VolumeGroup
        {
            Id = Guid.NewGuid(),
            Number = groupNumber,
            SeriesId = series.Id,
            Series = series
        };
        var volume = new Volume
        {
            VolumeGroupId = group.Id,
            VolumeGroup = group,
            ReleaseDate = DateTimeOffset.UtcNow
        };

        var detail = volume.ToFullDto();
        Assert.Equal(expectedDetailNumber, detail.Number);
        Assert.Equal(group.Id, detail.VolumeGroupId);
        Assert.Equal(groupNumber, volume.ToEditDto().Number);
    }
}
