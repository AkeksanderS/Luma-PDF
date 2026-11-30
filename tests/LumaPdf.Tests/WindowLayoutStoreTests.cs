using System;
using System.IO;
using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public sealed class WindowLayoutStoreTests
{
    [Fact]
    public void SaveThenLoad_ReturnsValidLayout()
    {
        var path = Path.Combine(Path.GetTempPath(), $"LumaPdfTests-{Guid.NewGuid():N}.json");
        try
        {
            var expected = new WindowLayout(1200, 800, 50, 75, true);
            var store = new WindowLayoutStore(path);

            store.Save(expected);

            Assert.Equal(expected, store.Load());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_InvalidLayout_ReturnsNull()
    {
        var path = Path.Combine(Path.GetTempPath(), $"LumaPdfTests-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{\"Width\":0,\"Height\":0,\"Left\":0,\"Top\":0,\"IsMaximized\":false}");

            Assert.Null(new WindowLayoutStore(path).Load());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ConstrainToDesktop_MovesOffScreenWindowUntilPartOfItIsVisible()
    {
        var layout = new WindowLayout(1_000, 700, 3_000, -1_000, false);

        var constrained = layout.ConstrainToDesktop(0, 0, 1_920, 1_080);

        Assert.Equal(1_800, constrained.Left);
        Assert.Equal(-580, constrained.Top);
    }

    [Fact]
    public void ConstrainToDesktop_PreservesPositionInsideVirtualDesktop()
    {
        var layout = new WindowLayout(1_000, 700, -900, 120, false);

        var constrained = layout.ConstrainToDesktop(-1_280, 0, 3_200, 1_080);

        Assert.Equal(layout, constrained);
    }
}
