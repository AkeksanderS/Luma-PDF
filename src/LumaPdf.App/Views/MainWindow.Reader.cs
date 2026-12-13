using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using UglyToad.PdfPig.Outline;
namespace LumaPdf.Views;

public partial class MainWindow
{
    private static readonly ReaderState Preferences = ReaderState.Load();
    private readonly Dictionary<string,double> _offsets = new(StringComparer.OrdinalIgnoreCase);
    private ScrollViewer? Reader => FindVisualChildren<ScrollViewer>(DocumentPagesList).FirstOrDefault();
    private double _beforeFull;
    private bool _full, _pan;
    private WindowState _oldState;
    private Point _origin;
    private double _left, _top;
    private record Entry(string Label,int Page);
    private void SetupReader()
    {
        Night.IsChecked=Preferences.Night;
        CrossFiles.IsChecked=Preferences.Cross;
        DocumentPagesList.PreviewMouseDown += (_,e)=>
        {
            if(e.ChangedButton!=MouseButton.Middle && !(Hand.IsChecked && e.ChangedButton==MouseButton.Left)) return;
            if(Reader is not {} v || FindVisualParent<System.Windows.Controls.Primitives.ScrollBar>(e.OriginalSource as DependencyObject ?? v)!=null) return;
            StopMotion(); _origin=e.GetPosition(v); _left=v.HorizontalOffset; _top=v.VerticalOffset;
            _pan=DocumentPagesList.CaptureMouse(); e.Handled=true;
        };
        DocumentPagesList.PreviewMouseMove += (_,e)=>
        {
            if(!_pan || Reader is not {} v) return;
            var d=e.GetPosition(v)-_origin;
            v.ScrollToHorizontalOffset(_left-d.X); v.ScrollToVerticalOffset(_top-d.Y); e.Handled=true;
        };
        DocumentPagesList.PreviewMouseUp += (_,e)=> { if(_pan){ DocumentPagesList.ReleaseMouseCapture(); e.Handled=true; } };
        DocumentPagesList.LostMouseCapture += (_,_)=> _pan=false;
        Closing += (_,_)=>
        {
            Preferences.Cross=CrossFiles.IsChecked==true;
            if(WindowManager.Instance.Windows.Count==1 && Preferences.Resume)
            {
                Preferences.Files=_viewModel.Documents.Where(t=>ReaderState.LocalPdf(t.Document.FilePath)).Take(12)
                    .Select(t=>new ReadingPlace(t.Document.FilePath,t.CurrentPage,t.Zoom,_offsets.GetValueOrDefault(t.Document.FilePath))).ToList();
                Preferences.Index=Preferences.Files.FindIndex(p=>p.Path==_viewModel.SelectedTab?.Document.FilePath);
            }
            SaveOptions();
        };
    }
    private void SaveOptions(){ if(!Preferences.Save()) MessageBox.Show(this,"Не удалось сохранить настройки чтения.","Luma PDF"); }
    public async Task ResumeAsync()
    {
        if(!Preferences.Resume) return;
        var files=Preferences.Files.Take(12).ToArray();
        var selected=files.ElementAtOrDefault(Preferences.Index);
        foreach(var p in files)
        {
            if(!IsVisible || !Preferences.Resume) break;
            if(!ReaderState.LocalPdf(p?.Path)) continue;
            try
            {
                if(new DriveInfo(p!.Path[..1]).DriveType!=DriveType.Fixed || !File.Exists(p.Path)) continue;
                await _viewModel.OpenAsync(p.Path);
                var t=_viewModel.Documents.FirstOrDefault(x=>x.Document.FilePath==p.Path);
                if(t==null) continue;
                await t.ChangeZoomAsync(Math.Clamp(p.Zoom,.25,3));
                await t.NavigateAsync(Math.Clamp(p.Page,1,t.Pages.Count));
                _offsets[p.Path]=Math.Max(0,p.Offset);
                RestorePosition(t);
            }
            catch(Exception ex){System.Diagnostics.Trace.TraceWarning("Resume skipped: {0}",ex.GetType().Name);}
        }
        if(_viewModel.Documents.FirstOrDefault(t=>t.Document.FilePath==selected?.Path) is {} active) _viewModel.SelectedTab=active;
    }
    private async void RestorePosition(PdfTabViewModel t)
    {
        var n=t.CurrentPage;
        if(_switching || n<1 || n>t.Pages.Count)return;
        var offset=_offsets.GetValueOrDefault(t.Document.FilePath);
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        if(t!=_viewModel.SelectedTab || _switching || _moving!=null || Pair.IsChecked || n>t.Pages.Count) return;
        DocumentPagesList.ScrollIntoView(t.Pages[n-1]);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        if(t!=_viewModel.SelectedTab || _switching || _moving!=null || Reader is not {} v) return;
        if(DocumentPagesList.ItemContainerGenerator.ContainerFromIndex(n-1) is FrameworkElement item)
            v.ScrollToVerticalOffset(v.VerticalOffset+item.TranslatePoint(new Point(),v).Y+Math.Min(offset,item.ActualHeight));
    }
    private void Full(object sender,RoutedEventArgs e)
    {
        if(!_full)_beforeFull=Sidebar.ActualWidth;
        _full=!_full;
        if(_full) _oldState=WindowState;
        WindowState=WindowState.Normal;
        WindowStyle=_full?WindowStyle.None:WindowStyle.SingleBorderWindow;
        WindowState=_full?WindowState.Maximized:_oldState;
        foreach(int i in new[]{0,1,2,4}) Shell.RowDefinitions[i].Height=new GridLength(_full?0:new[]{48,36,42,0,30}[i]);
        NoteBadge.Opacity=FileBadge.Opacity=_full?0:1;
        Sidebar.Width=new GridLength(_full?0:_beforeFull);
    }
    private void ToggleNight(object sender,RoutedEventArgs e)
    {
        Preferences.Night=Night.IsChecked;
        foreach(var w in WindowManager.Instance.Windows)
        {
            w.Night.IsChecked=Night.IsChecked;
            foreach(var t in w.ViewModel.Documents) foreach(var p in t.Pages) if(p.IsLoaded || p.IsBusy) p.Invalidate();
            w.ReaderZoomChanged(w._readingTab,new(nameof(PdfTabViewModel.Zoom)));
            if(w.Pair.IsChecked)w.ShowPair();
        }
    }
    public static bool DarkPaper => Preferences.Night;
    private void Options(object sender,RoutedEventArgs e)
    {
        var box=new StackPanel{Margin=new Thickness(22)};
        var dlg=new Window{Owner=this,Title="Настройки чтения",Content=box,Width=440,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Background,Foreground=Foreground};
        var resume=new CheckBox{Content="Восстанавливать вкладки при запуске",IsChecked=Preferences.Resume,Foreground=Foreground};
        var speed=new Slider{Minimum=.4,Maximum=2,Value=Preferences.Speed,TickFrequency=.1,IsSnapToTickEnabled=true};
        box.Children.Add(resume);
        box.Children.Add(new TextBlock{Text="Пути к 12 PDF последнего окна, масштаб и позиция сохраняются локально. Отключение очищает список. Закладки хранятся отдельно.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,20)});
        box.Children.Add(new TextBlock{Text="Скорость прокрутки · от 40 до 200 %"}); box.Children.Add(speed);
        var clear=new CheckBox{Content="Удалить все мои закладки",Foreground=Foreground,Margin=new Thickness(0,15,0,15)}; box.Children.Add(clear);
        var ok=new Button{Content="Сохранить",IsDefault=true}; ok.Click+=(_,_)=>dlg.DialogResult=true; box.Children.Add(ok);
        if(dlg.ShowDialog()!=true)return;
        Preferences.Resume=resume.IsChecked==true; Preferences.Speed=speed.Value;
        if(clear.IsChecked==true){Preferences.Marks.Clear();RefreshMarks();} SaveOptions();
    }
    private void RefreshMarks()
    {
        MarkList.ItemsSource=_viewModel.SelectedTab is {} t && Preferences.Marks.TryGetValue(t.Document.FilePath,out var marks)?marks.Select(n=>new Entry($"Страница {n}",n)).ToArray():null;
    }
    private void Mark(object sender,RoutedEventArgs e)
    {
        if(_viewModel.SelectedTab is not {} t)return;
        var path=t.Document.FilePath;
        if(!Preferences.Marks.TryGetValue(path,out var marks)) Preferences.Marks[path]=marks=[];
        if(!marks.Add(t.CurrentPage))marks.Remove(t.CurrentPage);
        if(marks.Count==0)Preferences.Marks.Remove(path);
        RefreshMarks();SaveOptions();NavigationPanelTabs.SelectedItem=BookPanel;
    }
    private void Jump(object sender,SelectionChangedEventArgs e)
    {
        if(sender is ListBox {SelectedItem:Entry entry} list && _viewModel.SelectedTab is {} t && entry.Page>=1 && entry.Page<=t.Pages.Count)
        {list.SelectedIndex=-1;t.CurrentPage=entry.Page; ScrollToPage(t,entry.Page);}
    }
    private async void Outline(object sender,RoutedEventArgs e)
    {
        if(_viewModel.SelectedTab is not {} t)return;
        OutlineStatus.Text="Загрузка…";
        try
        {
            var result=await Task.Run(()=>
            {
                using var doc=UglyToad.PdfPig.PdfDocument.Open(PdfInputPolicy.ValidateFile(t.Document.FilePath));
                var links=new List<Entry>();
                if(doc.TryGetBookmarks(out var tree) && tree!=null)
                {
                    var stack=new Stack<BookmarkNode>(tree.Roots.Reverse());
                    for(int i=0;i<5000 && stack.TryPop(out var node);i++)
                    {
                        if(node is DocumentBookmarkNode link && node.GetType()==typeof(DocumentBookmarkNode)) links.Add(new Entry($"{link.PageNumber}   {node.Title}",link.PageNumber));
                        foreach(var child in node.Children.Reverse())stack.Push(child);
                    }
                }
                return links;
            });
            if(t!=_viewModel.SelectedTab)return;
            OutlineList.ItemsSource=result;OutlineStatus.Text=result.Count==0?"Нет внутренних разделов":"Оглавление";
        } catch {if(t==_viewModel.SelectedTab)OutlineStatus.Text="Оглавление недоступно";}
    }
}
