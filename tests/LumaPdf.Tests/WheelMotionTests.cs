using LumaPdf.Services;
using Xunit;
namespace LumaPdf.Tests;
public class WheelMotionTests
{
    [Theory]
    [InlineData(0,1,350,true,1)]
    [InlineData(0,1,349,true,-1)]
    [InlineData(1,1,1000,true,-1)]
    [InlineData(1,-1,500,true,0)]
    [InlineData(0,-1,500,true,-1)]
    [InlineData(0,1,500,false,-1)]
    public void Adjacent(int index,int direction,int ms,bool enabled,int expected) =>
        Assert.Equal(expected,WheelMotion.Neighbor(index,2,direction,ms,enabled));
    [Theory]
    [InlineData(0,78)]
    [InlineData(800,100)]
    public void Smooth(double from,double to)
    {
        double x = WheelMotion.Advance(from,to,.016);
        Assert.True(x > Math.Min(from,to) && x < Math.Max(from,to));
        for(int i=0;i<60;i++) x=WheelMotion.Advance(x,to,.016);
        Assert.Equal(to,x);
    }
}
