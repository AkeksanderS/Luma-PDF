using LumaPdf.Services;
using Xunit;
namespace LumaPdf.Tests;
public class SheetMetricsTests
{
    [Theory]
    [InlineData(595,842,"A4")]
    [InlineData(842,595,"A4")]
    [InlineData(1191,842,"A3")]
    [InlineData(2384,3370,"A0")]
    [InlineData(612,792,"Letter")]
    [InlineData(792,612,"Letter")]
    [InlineData(612,1008,"Legal")]
    [InlineData(792,1224,"Tabloid")]
    [InlineData(1224,792,"Ledger")]
    [InlineData(396,612,"Statement")]
    public void Paper(int w,int h,string name)=>Assert.StartsWith(name,new SheetMetrics(w,h).Label);
    [Fact] public void Custom()=>Assert.DoesNotContain("A",new SheetMetrics(500,500).Label);
    [Fact] public void NoOverflow(){var s=new SheetMetrics(595,842);Assert.True(s.Fit(680,600,false)*110*595/72<=680);}
    [Fact] public void FitHeight(){var s=new SheetMetrics(595,842);Assert.True(s.Fit(680,600,true)<s.Fit(680,600,false));}
    [Fact] public void Cap()=>Assert.Equal(3d,new SheetMetrics(100,120).Fit(2000,1000,true));
}
