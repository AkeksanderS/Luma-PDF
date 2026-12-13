namespace LumaPdf.Services;

public static class PrintPlan
{
    public static int[] Pages(string selection,int count,bool booklet)
    {
        if(count is <1 or >10000 || string.IsNullOrWhiteSpace(selection) || selection.Length>1024) throw new FormatException();
        var pages=new SortedSet<int>();
        foreach(var token in selection.Split(','))
        {
            var parts=token.Split('-');
            if(parts.Length>2 || !int.TryParse(parts[0],out int first) || !int.TryParse(parts[^1],out int last)
                || first<1 || last>count || first>last) throw new FormatException();
            for(int i=first;i<=last;i++)pages.Add(i);
        }
        if(!booklet)return pages.ToArray();
        var padded=pages.ToList();
        while(padded.Count%4!=0)padded.Add(0);
        var result=new List<int>();
        for(int i=0,j=padded.Count-1;i<j;i+=2,j-=2)result.AddRange([padded[j],padded[i],padded[i+1],padded[j-1]]);
        return result.ToArray();
    }
}
