using LumaPdf.Services;
using Xunit;
namespace LumaPdf.Tests;
public class ImageBudgetTests
{
    [Fact] public void ReplacementAndForget()
    {
        var cache=new ImageBudget(20);
        cache.Store(1,10); cache.Store(1,12);
        Assert.Equal(12,cache.Bytes);
        cache.Forget(1); cache.Forget(1); Assert.Equal(0,cache.Bytes);
    }
    [Fact] public void CurrentIsProtected()
    {
        var cache=new ImageBudget(10);
        cache.Store(1,12); cache.Store(2,6);
        Assert.Equal(new[]{2},cache.Trim(1));
    }
    [Fact] public void DistantPageEvicted()
    {
        var cache=new ImageBudget(1000);cache.Store(1,4);cache.Store(9999,4);
        Assert.Equal(new[]{1},cache.Trim(9999));
    }
    [Fact] public void Recency()
    {
        var cache=new ImageBudget(20);cache.Store(1,10);cache.Store(2,10);cache.Trim(1);cache.Store(3,10);
        Assert.Equal(new[]{2},cache.Trim(3));
    }
    [Fact] public void PreserveIncoming()
    {
        var cache=new ImageBudget(10);cache.Store(1,10);cache.Store(7,10);
        Assert.Empty(cache.Trim(1,7)); Assert.Equal(new[]{1},cache.Trim(7));
    }
}
