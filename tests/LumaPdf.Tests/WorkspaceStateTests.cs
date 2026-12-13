using LumaPdf.Services;
using Xunit;
namespace LumaPdf.Tests;
public class WorkspaceStateTests
{
    private const string FileA=@"C:\Docs\a.pdf";
    [Fact] public void DefaultPrivate(){var s=new WorkspaceState();s.Visit(FileA);Assert.Empty(s.Recent);}
    [Fact] public void IndependentStars(){var s=new WorkspaceState{History=true};s.Visit(FileA);s.Toggle(FileA);s.History=false;s.Normalize();Assert.Empty(s.Recent);Assert.Single(s.Stars);}
    [Fact] public void Bounded(){var s=new WorkspaceState{History=true};for(int i=0;i<30;i++)s.Visit($@"D:\{i}.pdf");Assert.Equal(20,s.Recent.Count);Assert.Equal(@"D:\29.pdf",s.Recent[0]);}
    [Fact] public void CaseInsensitive(){var s=new WorkspaceState{History=true};s.Visit(FileA);s.Visit(FileA.ToUpperInvariant());Assert.Single(s.Recent);s.Toggle(FileA);s.Toggle(FileA.ToUpperInvariant());Assert.Empty(s.Stars);}
    [Fact] public void MalformedState(){var s=new WorkspaceState{Mode=99,Recent=null!,Stars=null!};s.Normalize();Assert.Equal(0,s.Mode);Assert.Empty(s.Stars);}
    [Theory]
    [InlineData(@"\\server\docs\a.pdf")]
    [InlineData(@"C:\x.exe")]
    [InlineData("https://example.org/a.pdf")]
    public void Reject(string path){var s=new WorkspaceState{History=true};s.Visit(path);Assert.False(s.Toggle(path));Assert.Empty(s.Recent);}
    [Fact] public void OldSettings(){var s=System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>("{}")!;Assert.True(s.Tips&&s.Status);Assert.Null(s.LeftOpen);Assert.Equal(1,s.Thumb);}
    [Fact] public void BadTheme(){var s=new WorkspaceState{Accent=8,Thumb=-1};s.Normalize();Assert.Equal(0,s.Accent);Assert.Equal(1,s.Thumb);}
    [Fact] public void BadWidths(){var s=new WorkspaceState{LeftSize=double.NaN,RightSize=800};s.Normalize();Assert.Equal(240d,s.LeftSize);Assert.Equal(218d,s.RightSize);}
    [Fact] public void ForgetLayout(){var s=new WorkspaceState{LeftOpen=false,RightOpen=true,KeepPanels=false};s.Normalize();Assert.Null(s.LeftOpen);Assert.Null(s.RightOpen);}
    [Fact] public void Roundtrip(){var s=new WorkspaceState{Accent=7,Thumb=2,FollowWindows=true,LeftSize=390,RightOpen=false};var r=System.Text.Json.JsonSerializer.Deserialize<WorkspaceState>(System.Text.Json.JsonSerializer.Serialize(s))!;r.Normalize();Assert.Equal(7,r.Accent);Assert.True(r.FollowWindows);Assert.Equal(390d,r.LeftSize);Assert.False(r.RightOpen);}
}
