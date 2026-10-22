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
}
