using System.IO;
using System.Text.Json;
namespace LumaPdf.Services;

public record ReadingPlace(string Path, int Page, double Zoom, double Offset);
public class ReaderState
{
    public WorkspaceState Workspace {get;set;} = new();
    public bool Resume {get;set;}
    public bool Night {get;set;}
    public bool Cross {get;set;} = true;
    public double Speed {get;set;} = 1;
    public int Index {get;set;}
    public List<ReadingPlace> Files {get;set;} = [];
    public Dictionary<string,SortedSet<int>> Marks {get;set;} = new();
    private static string FileName => Path.Combine(AppFolders.Root,"reader.json");
    public static ReaderState Load()=>Load(FileName);
    internal static ReaderState Load(string file)
    {
        try
        {
            if(new FileInfo(file).Length <= 2_000_000)
            {
                var state = JsonSerializer.Deserialize<ReaderState>(File.ReadAllText(file));
                if(state is {Files:not null, Marks:not null} && state.Marks.Values.All(x=>x!=null))
                {
                    state.Workspace ??= new(); state.Workspace.Normalize();
                    state.Speed=Math.Clamp(state.Speed,.4,2);
                    return state;
                }
            }
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }
    public bool Save()=>Save(FileName);
    internal bool Save(string file)
    {
        if(!Resume) Files.Clear();
        Workspace.Normalize();
        var temp=file+"."+Guid.NewGuid().ToString("N");
        try
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(this);
            if(bytes.Length>2_000_000) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(temp,bytes);
            File.Move(temp,file,true);
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) { return false; }
        finally { try { File.Delete(temp); } catch { } }
    }
    public static bool LocalPdf(string? path) => path is { Length: > 3 } && char.IsAsciiLetter(path[0]) && path[1]==':' && path[2]=='\\' && !path.AsSpan(2).Contains(':') && path.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase);
}
