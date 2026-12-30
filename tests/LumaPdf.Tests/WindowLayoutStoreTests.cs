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
    public void ConstrainToDesktop_MovesEntireWindowInsideWorkArea()
    {
        var layout = new WindowLayout(1_000, 700, 3_000, -1_000, false);

        var constrained = layout.ConstrainToDesktop(0, 0, 1_920, 1_080);

        Assert.Equal(1_000, constrained.Width);
        Assert.Equal(700, constrained.Height);
        Assert.Equal(920, constrained.Left);
        Assert.Equal(0, constrained.Top);
    }

    [Fact]
    public void ConstrainToDesktop_PreservesPositionInsideWorkArea()
    {
        var layout = new WindowLayout(1_000, 700, -900, 120, false);

        var constrained = layout.ConstrainToDesktop(-1_280, 0, 1_920, 1_080);

        Assert.Equal(-900, constrained.Left);
        Assert.Equal(120, constrained.Top);
    }

    [Fact]
    public void ConstrainToDesktop_ShrinksWindowLargerThanWorkArea()
    {
        var layout = new WindowLayout(1_200, 800, -400, -200, false);

        var constrained = layout.ConstrainToDesktop(0, 0, 900, 600);

        Assert.Equal(900, constrained.Width);
        Assert.Equal(600, constrained.Height);
        Assert.Equal(0, constrained.Left);
        Assert.Equal(0, constrained.Top);
    }
}
