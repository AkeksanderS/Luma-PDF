using LumaPdf.Services;
using Xunit;
namespace LumaPdf.Tests;
public class ReleaseCheckTests
{
    [Fact] public void NumericComparison()
    {
        var actual = ReleaseCheck.Parse("""{"draft":false,"prerelease":false,"tag_name":"v1.10.0","html_url":"https://example.org"}""");
        Assert.Equal(new Version(1,10,0),actual);
        Assert.True(actual > new Version(1,9,99));
    }
    [Theory]
    [InlineData("true","false","v1.5.0")]
    [InlineData("false","true","v1.5.0")]
    [InlineData("false","false","v1.5.0-beta")]
    [InlineData("false","false","v1.5.0/other")]
    [InlineData("false","false","v1.5")]
    [InlineData("false","false","v99999999999.0.0")]
    public void Reject(string draft,string pre,string tag) => Assert.Null(ReleaseCheck.Parse(
        $$"""{"draft":{{draft}},"prerelease":{{pre}},"tag_name":"{{tag}}"}"""));
    [Fact] public void Incomplete() => Assert.Null(ReleaseCheck.Parse("{}"));
}
