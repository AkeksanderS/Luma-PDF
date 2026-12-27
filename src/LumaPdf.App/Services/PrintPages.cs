using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PDFtoImage;
namespace LumaPdf.Services;

internal sealed class PrintPages(Stream input,int[] pages,int slots,bool gray,int dpi,Size size) : DocumentPaginator
{
    public override int PageCount=>(pages.Length+slots-1)/slots;
    public override Size PageSize {get;set;}=size;
    public override bool IsPageCountValid=>true;
    public override IDocumentPaginatorSource Source=>null!;
    public override DocumentPage GetPage(int index)
    {
        if(index<0 || index>=PageCount)return DocumentPage.Missing;
        var visual=new DrawingVisual();
        var bounds=new Rect(PageSize);
        using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White,null,bounds);
            foreach(var (image,rect) in Layers(index,default)) dc.DrawImage(image,rect);
        }
        return new DocumentPage(visual,PageSize,bounds,bounds);
    }

    public IEnumerable<(BitmapSource Image,Rect Bounds)> Layers(int index,CancellationToken token)
    {
            int cols=slots==1?1:2;
            double w=(PageSize.Width-80)/cols,h=(PageSize.Height-80)/(slots/cols);
            if(w<12||h<12)throw new InvalidOperationException("Слишком маленькая область печати.");
            for(int slot=0;slot<slots;slot++)
            {
                token.ThrowIfCancellationRequested();
                int page=pages.ElementAtOrDefault(index*slots+slot);
                if(page==0)continue;
                var layer = PdfRenderQueue.Shared.EnqueueAsync(PdfRenderPriority.CurrentPage, ct => Task.Run(() =>
                {
                    ct.ThrowIfCancellationRequested();
                    input.Position=0;
                    var points=Conversion.GetPageSize(input,page-1,leaveOpen:true);
                    double scale=Math.Min((w-8)/points.Width,(h-8)/points.Height);
                    double width=points.Width*scale,height=points.Height*scale;
                    var pixels=RenderBudget.Measure(width*.75,height*.75,dpi);
                    input.Position=0;
                    using var png=new MemoryStream();
                    Conversion.SavePng(png,input,page-1,leaveOpen:true,options:new PDFtoImage.RenderOptions(Dpi:dpi,Width:pixels.Width,Height:pixels.Height,WithAspectRatio:false,WithAnnotations:true));
                    png.Position=0;
                    BitmapSource image=BitmapFrame.Create(png,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                    if(gray)image=new FormatConvertedBitmap(image,PixelFormats.Gray8,null,0);
                    image.Freeze();
                    return (image,new Rect(40+slot%cols*w+(w-width)/2,40+slot/cols*h+(h-height)/2,width,height));
                }, ct), token).GetAwaiter().GetResult();
                yield return layer;
            }
    }
}
