namespace LumaPdf.Services;

// Only resident pages participate. Changing the current page never scans the document.
public sealed class ImageBudget(long limit)
{
    private readonly Dictionary<int,(long Bytes,long Age)> _resident=new();
    private long _tick;
    public long Bytes {get;private set;}
    public void Forget(int page)
    {
        if(_resident.Remove(page,out var previous))Bytes-=previous.Bytes;
    }
    public void Store(int page,long size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        Forget(page);
        _resident[page]=(size,++_tick);
        Bytes+=size;
    }
    public int[] Trim(int current,int protectedPage=0)
    {
        if(_resident.TryGetValue(current,out var active))_resident[current]=(active.Bytes,++_tick);
        var dropped=new List<int>();
        foreach(var page in _resident.OrderBy(x=>x.Value.Age).Select(x=>x.Key).ToArray())
        {
            if(page==current || page==protectedPage)continue;
            if(Bytes<=limit && Math.Abs(page-current)<=5)continue;
            Forget(page);
            dropped.Add(page);
        }
        return dropped.ToArray();
    }
}
