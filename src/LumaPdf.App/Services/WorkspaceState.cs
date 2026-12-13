namespace LumaPdf.Services;

public sealed class WorkspaceState
{
    public int Accent {get;set;}
    public bool FollowWindows {get;set;}
    public bool Status {get;set;}=true;
    public bool Tips {get;set;}=true;
    public bool KeepPanels {get;set;}=true;
    public bool? LeftOpen {get;set;}
    public bool? RightOpen {get;set;}
    public double LeftSize {get;set;}=240;
    public double RightSize {get;set;}=218;
    public int Thumb {get;set;}=1;
    public int Mode {get;set;}
    public bool Light {get;set;} = true;
    public bool History {get;set;}
    public List<string> Recent {get;set;} = [];
    public List<string> Stars {get;set;} = [];
    public static bool Accept(string? path) => ReaderState.LocalPdf(path) && path!.Length<=1024 && !path.Any(char.IsControl);
    public void Normalize()
    {
        if(Accent is <0 or >7)Accent=0;
        if(Thumb is <0 or >2)Thumb=1;
        if(!double.IsFinite(LeftSize)||LeftSize is <196 or >420)LeftSize=240;
        if(!double.IsFinite(RightSize)||RightSize is <205 or >360)RightSize=218;
        if(!KeepPanels){LeftOpen=RightOpen=null;LeftSize=240;RightSize=218;}
        Mode = Mode is >=0 and <=2 ? Mode : 0;
        Recent = History ? (Recent??[]).Where(Accept).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList() : [];
        Stars = (Stars??[]).Where(Accept).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();
    }
    public void Visit(string path)
    {
        if(!History || !Accept(path)) return;
        Recent.RemoveAll(p=>StringComparer.OrdinalIgnoreCase.Equals(path,p));
        Recent.Insert(0,path);
        if(Recent.Count>20)Recent.RemoveRange(20,Recent.Count-20);
    }
    public bool Toggle(string path)
    {
        if(!Accept(path))return false;
        if(Stars.RemoveAll(p=>StringComparer.OrdinalIgnoreCase.Equals(path,p))>0)return true;
        if(Stars.Count>=100)return false;
        Stars.Insert(0,path);return true;
    }
}
