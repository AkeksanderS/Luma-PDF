using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumaPdf.Services;
namespace LumaPdf.Views;
public partial class MainWindow
{
    private void Print(object sender,RoutedEventArgs args)
    {
        if(_viewModel.SelectedTab is not {} tab)return;
        try
        {
            using var input=File.OpenRead(PdfInputPolicy.ValidateFile(tab.Document.FilePath));
            int count=PDFtoImage.Conversion.GetPageCount(input,leaveOpen:true);
            PdfInputPolicy.ValidatePageCount(count);
            var panel=new StackPanel { Width=242,Margin=new Thickness(18) };
            var root=new DockPanel(); DockPanel.SetDock(panel,Dock.Left);root.Children.Add(panel);
            var preview=new Image {Margin=new Thickness(12)};root.Children.Add(preview);
            var window=new Window {Title="Печать · "+tab.Document.FileName,Owner=this,Width=880,Height=690,MinWidth=620,MinHeight=535,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground,Content=root};
            void Label(string text)=>panel.Children.Add(new TextBlock{Text=text,Margin=new Thickness(0,10,0,4),TextWrapping=TextWrapping.Wrap});
            ComboBox Choose(params string[] items){var box=new ComboBox{ItemsSource=items,SelectedIndex=0,Height=28};panel.Children.Add(box);return box;}
            Label($"Страницы · всего {count}");
            var selection=Choose("Все","Текущая","Диапазон");
            var range=new TextBox{Text="1",MaxLength=1024,IsEnabled=false,ToolTip="Пример: 1-3,5,8"};panel.Children.Add(range);
            Label("Размещение на стороне листа");var layout=Choose("1 страница","2 страницы","4 страницы","Буклет · по 2 страницы");
            Label("Бумага");var paper=Choose("A4","A3","A5");
            var landscape=new CheckBox{Content="Альбомная ориентация",Foreground=Foreground,Margin=new Thickness(0,12,0,6)};
            var gray=new CheckBox{Content="Оттенки серого",Foreground=Foreground};panel.Children.Add(landscape);panel.Children.Add(gray);
            Label("Для буклета выберите в драйвере двустороннюю печать по короткому краю. Предпросмотр приблизительный.");
            var prev=new Button{Content="‹"};var next=new Button{Content="›"};var status=new TextBlock{Width=125,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            var nav=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,10,0,10)};
            nav.Children.Add(prev);nav.Children.Add(status);nav.Children.Add(next);panel.Children.Add(nav);
            var submit=new Button{Content="Выбрать принтер…"};panel.Children.Add(submit);
            int side=0;
            PrintPages Job(Size size,int dpi)=>new(input,PrintPlan.Pages(selection.SelectedIndex switch{0=>$"1-{count}",1=>tab.CurrentPage.ToString(),_=>range.Text},count,layout.SelectedIndex==3),new[]{1,2,4,2}[layout.SelectedIndex],gray.IsChecked==true,dpi,size);
            void Refresh()
            {
                try
                {
                    range.IsEnabled=selection.SelectedIndex==2;
                    landscape.IsEnabled=layout.SelectedIndex!=3;
                    if(!landscape.IsEnabled)landscape.IsChecked=true;
                    var sheet=new[]{new Size(794,1123),new Size(1123,1587),new Size(559,794)}[paper.SelectedIndex];
                    if(landscape.IsChecked==true)sheet=new Size(sheet.Height,sheet.Width);
                    var job=Job(sheet,72);side=Math.Clamp(side,0,job.PageCount-1);
                    using var page=job.GetPage(side);
                    var bitmap=new RenderTargetBitmap((int)sheet.Width,(int)sheet.Height,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(page.Visual);preview.Source=bitmap;status.Text=$"{side+1} / {job.PageCount}";
                    prev.IsEnabled=side>0;next.IsEnabled=side+1<job.PageCount;submit.IsEnabled=true;
                }
                catch(Exception ex){preview.Source=null;submit.IsEnabled=prev.IsEnabled=next.IsEnabled=false;status.Text=ex is FormatException?"Проверьте номера":"Ошибка просмотра";}
            }
            foreach(var box in new[]{selection,layout,paper})box.SelectionChanged+=(_,_)=>{side=0;Refresh();};
            range.TextChanged+=(_,_)=>{side=0;Refresh();};gray.Click+=(_,_)=>Refresh();landscape.Click+=(_,_)=>Refresh();
            prev.Click+=(_,_)=>{side--;Refresh();};next.Click+=(_,_)=>{side++;Refresh();};
            submit.Click+=(_,_)=>
            {
                try
                {
                    var dlg=new PrintDialog();var ticket=dlg.PrintTicket??new PrintTicket();
                    ticket.PageMediaSize=new PageMediaSize(new[]{PageMediaSizeName.ISOA4,PageMediaSizeName.ISOA3,PageMediaSizeName.ISOA5}[paper.SelectedIndex]);
                    ticket.PageOrientation=landscape.IsChecked==true?PageOrientation.Landscape:PageOrientation.Portrait;
                    if(layout.SelectedIndex==3)ticket.Duplexing=Duplexing.TwoSidedShortEdge;
                    ticket.PagesPerSheet=1;dlg.PrintTicket=ticket;
                    if(dlg.ShowDialog()!=true)return;
                    var size=new Size(dlg.PrintableAreaWidth,dlg.PrintableAreaHeight);
                    dlg.PrintDocument(Job(size,180),"Luma PDF");window.Close();
                }
                catch(Exception ex){MessageBox.Show(window,"Не удалось завершить печать. Проверьте очередь перед повтором.\n"+ex.Message,"Luma PDF");}
            };
            Refresh();window.ShowDialog();
        }
        catch(Exception ex){MessageBox.Show(this,"Не удалось открыть печать: "+ex.Message,"Luma PDF");}
    }
}
