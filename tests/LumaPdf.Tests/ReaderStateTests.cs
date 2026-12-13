using LumaPdf.Services;
using Xunit;
using System.IO;
namespace LumaPdf.Tests;
public class ReaderStateTests
{
    [Theory]
    [InlineData(@"C:\Книги\Введение.PDF",true)]
    [InlineData(@"\\server\share\file.pdf",false)]
    [InlineData("book.pdf",false)]
    [InlineData(@"D:\book.txt",false)]
    [InlineData(null,false)]
    public void Filter(string? value,bool expected)=>Assert.Equal(expected,ReaderState.LocalPdf(value));
    [Fact]
    public void RoundtripAndClear()
    {
        var file=Path.GetTempFileName();
        try
        {
            Assert.False(ReaderState.Load(file).Resume);
            var state=new ReaderState {Resume=true,Night=true,Speed=1.5};
            state.Files.Add(new(@"C:\one.pdf",7,1.2,45));
            state.Marks[@"C:\two.pdf"]=[3,8];
            Assert.True(state.Save(file));
            var copy=ReaderState.Load(file);
            Assert.Equal(state.Files[0],Assert.Single(copy.Files));
            Assert.True(copy.Night); Assert.Equal(1.5,copy.Speed);
            copy.Resume=false; Assert.True(copy.Save(file));
            Assert.DoesNotContain("one.pdf",File.ReadAllText(file));
            Assert.Contains(8,ReaderState.Load(file).Marks[@"C:\two.pdf"]);
        }
        finally{File.Delete(file);}
    }
}
