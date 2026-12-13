using Xunit;
using LumaPdf.Services;
namespace LumaPdf.Tests;
public class PrintPlanTests
{
    [Fact] public void SortAndMerge()=>Assert.Equal(new[]{1,2,3,5},PrintPlan.Pages("5,1-3,2",5,false));
    [Fact] public void Fold()=>Assert.Equal(new[]{8,1,2,7,6,3,4,5},PrintPlan.Pages("1-8",8,true));
    [Fact] public void Pad()=>Assert.Equal(new[]{0,1,2,3},PrintPlan.Pages("1-3",3,true));
    [Theory]
    [InlineData("0")]
    [InlineData("3-2")]
    [InlineData("1,9")]
    [InlineData("1,,3")]
    [InlineData("")]
    public void Invalid(string s)=>Assert.Throws<FormatException>(()=>PrintPlan.Pages(s,5,false));
}
