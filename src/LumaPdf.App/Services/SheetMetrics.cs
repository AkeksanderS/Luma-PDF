namespace LumaPdf.Services;
public sealed record SheetMetrics(double Width, double Height)
{
    private static readonly int[] Sizes=[841,594,420,297,210,148,105,74];
    public string Label
    {
        get
        {
            var w=Width*25.4/72;var h=Height*25.4/72;
            for(int i=0;i<7;i++)
                if(Math.Abs(Math.Min(w,h)-Sizes[i])<=1.5 && Math.Abs(Math.Max(w,h)-(i==0?1189:Sizes[i-1]))<=1.5)
                    return $"A{i}  ·  {w:0} × {h:0} мм";
            foreach(var (name,x,y) in new (string,double,double)[]{("Letter",215.9,279.4),("Legal",215.9,355.6),(w>h?"Ledger":"Tabloid",279.4,431.8),("Statement",139.7,215.9),("Executive",184.15,266.7),("A7",74,105),("A8",52,74),("A9",37,52),("A10",26,37),("SRA3",320,450),("SRA4",225,320)})
                if(Math.Abs(Math.Min(w,h)-x)<=1.2 && Math.Abs(Math.Max(w,h)-y)<=1.2)return $"{name}  ·  {w:0.#} × {h:0.#} мм";
            return $"{w:0.#} × {h:0.#} мм";
        }
    }
    public double Fit(double width,double height,bool full)
    {
        var dpi=72*width/Width;
        if(full)dpi=Math.Min(dpi,72*height/Height);
        return Math.Clamp(Math.Floor(dpi),28,330)/110;
    }
}
