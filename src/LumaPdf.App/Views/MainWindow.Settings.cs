using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using LumaPdf.Services;
namespace LumaPdf.Views;
public partial class MainWindow
{
    private static readonly string[] Palette=["#5846DB","#0068BD","#007658","#006C80","#B34800","#BB2947","#8236AB","#505766"];
    private static readonly string[] Names=["Индиго","Синий","Изумруд","Океан","Закат","Кармин","Аметист","Графит"];
    private static bool EffectiveLight()
    {
        if(LayoutPrefs.FollowWindows)try{return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1) is not 0;}
        catch(Exception ex) when(ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException){}
        return LayoutPrefs.Light;
    }
    private void WatchAppearance()
    {
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
        timer.Tick+=(_,_)=>{if(LayoutPrefs.FollowWindows && EffectiveLight()!=_isLightTheme)ApplyTheme(_isLightTheme=EffectiveLight());};
        timer.Start();Closed+=(_,_)=>timer.Stop();
        AddHandler(ToolTipService.ToolTipOpeningEvent,new ToolTipEventHandler((_,e)=>{if(!LayoutPrefs.Tips)e.Handled=true;}));
    }
    private void CapturePanels()
    {
        if(!LayoutPrefs.KeepPanels)return;
        var p=LayoutPrefs;
        double left=_full?_beforeFull:Sidebar.Width.Value;p.LeftOpen=left>0;p.RightOpen=_tools;
        p.LeftSize=p.LeftOpen.Value?left:_panelWidth;p.RightSize=ToolsPanel.Width;
    }
    private void Settings(int start)
    {
        var p=LayoutPrefs;
        var dialog=new Window{Owner=this,Title="Настройки · Luma PDF",Width=780,Height=545,MinWidth=660,MinHeight=430,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        dialog.SetResourceReference(BackgroundProperty,"WindowBrush");dialog.SetResourceReference(ForegroundProperty,"TextBrush");
        var root=new DockPanel{Margin=new Thickness(20)};dialog.Content=root;
        var bottom=new DockPanel{Margin=new Thickness(0,16,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
        var reset=new Button{Content="Сбросить оформление"};bottom.Children.Add(reset);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};bottom.Children.Add(actions);
        actions.Children.Add(new Button{Content="Отмена",IsCancel=true});
        var ok=new Button{Content="Применить",IsDefault=true,Foreground=Brushes.White};ok.SetResourceReference(BackgroundProperty,"AccentBrush");actions.Children.Add(ok);
        var nav=new StackPanel{Width=186,Margin=new Thickness(0,5,16,0)};root.Children.Add(nav);
        var panel=new Border{CornerRadius=new CornerRadius(14),Padding=new Thickness(23,16,18,16)};panel.SetResourceReference(BackgroundProperty,"PanelBrush");root.Children.Add(panel);
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};panel.Child=scroll;
        var pages=new List<StackPanel>();var links=new List<Button>();
        void Go(int i){scroll.Content=pages[i];scroll.ScrollToHome();foreach(var b in links)b.SetResourceReference(BackgroundProperty,b==links[i]?"SurfaceBrush":"WindowBrush");}
        TextBlock Label(StackPanel a,string title,int size=14){var label=new TextBlock{Text=title,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2,8,5,8),FontWeight=size>=16?FontWeights.SemiBold:FontWeights.Normal};if(size<14)label.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");a.Children.Add(label);return label;}
        Label(nav,"LUMA  /  НАСТРОЙКИ",12);
        foreach(var title in new[]{"Внешний вид","Рабочая область","Чтение","Конфиденциальность","О программе"})
        {
            int index=pages.Count;var a=new StackPanel();pages.Add(a);Label(a,title,22);
            var b=new Button{Content=title,HorizontalContentAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,3,0,3)};b.Click+=(_,_)=>Go(index);links.Add(b);nav.Children.Add(b);
        }
        CheckBox Check(int i,string text,bool flag){var c=new CheckBox{Content=text,IsChecked=flag,Margin=new Thickness(3,8,0,8)};c.SetResourceReference(ForegroundProperty,"TextBrush");pages[i].Children.Add(c);return c;}
        RadioButton[] Choices(int i,string key,string[] titles,int selected)
        {
            var row=new WrapPanel();pages[i].Children.Add(row);
            return titles.Select((s,j)=>{var b=new RadioButton{Content=s,GroupName=key,Margin=new Thickness(3,6,12,6),IsChecked=j==selected};b.SetResourceReference(ForegroundProperty,"TextBrush");row.Children.Add(b);return b;}).ToArray();
        }
        int Index(RadioButton[] items)=>Array.FindIndex(items,b=>b.IsChecked==true);
        Label(pages[0],"Тема",16);var theme=Choices(0,"Theme",["Светлая","Тёмная","Как в Windows"],p.FollowWindows?2:p.Light?0:1);
        Label(pages[0],"Акцентный цвет",16);var colors=new WrapPanel();pages[0].Children.Add(colors);
        var caption=Label(pages[0],"",13);int accent=p.Accent;
        void Select(int n){accent=n;caption.Text=Names[n]+"  ·  "+Palette[n];int k=0;foreach(Button b in colors.Children)b.Content=k++==n?"✓":"";}
        for(int j=0;j<Palette.Length;j++){int n=j;var b=new Button{Width=40,Height=35,Padding=new Thickness(0),ToolTip=Names[j],Foreground=Brushes.White,Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Palette[j]))};colors.Children.Add(b);b.Click+=(_,_)=>Select(n);}Select(accent);
        var status=Check(0,"Строка состояния при чтении",p.Status);var tips=Check(0,"Подсказки в основном окне",p.Tips);
        Label(pages[1],"Начальная компоновка",16);var mode=Choices(1,"Layout",["Fluent","Minimal","Professional"],p.Mode);
        Label(pages[1],"Fluent — панель слева. Minimal — без панелей. Professional — обе панели.",13);
        var keep=Check(1,"Запоминать ширину и видимость панелей",p.KeepPanels);
        Label(pages[1],"Размер миниатюр",16);var thumb=Choices(1,"Thumb",["Маленькие","Средние","Большие"],p.Thumb);
        Label(pages[2],"Скорость прокрутки",16);var speedLabel=Label(pages[2],"",14);var speed=new Slider{Minimum=.4,Maximum=2,TickFrequency=.1,IsSnapToTickEnabled=true,Value=Preferences.Speed};pages[2].Children.Add(speed);speedLabel.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Value"){Source=speed,StringFormat="{0:P0}"});
        var cross=Check(2,"Листать между PDF на границе документа",CrossFiles.IsChecked==true);
        Label(pages[2],"F4 — навигация    ·    F8 — инструменты\nF11 — во весь экран    ·    Ctrl+T — главная",13);
        var history=Check(3,"Хранить до 20 недавних PDF",p.History);var resume=Check(3,"Восстанавливать вкладки при запуске",Preferences.Resume);
        Label(pages[3],"Сеанс хранит пути, масштаб и позиции до 12 PDF последнего окна. Отключение истории или сеанса очищает соответствующий список после применения. Избранное и закладки хранятся отдельно на устройстве.",13);
        var clear=Check(3,"Удалить все закладки страниц при применении",false);
        Label(pages[4],"Luma PDF  1.5.0  ·  Modern Workspace",18);Label(pages[4],$"Windows x64   /   {AppFolders.Mode}\n.NET 10   ·   WPF   ·   PDFium");Label(pages[4],"Локальные данные\n"+AppFolders.Root,13);Label(pages[4],"Проверяйте контрольные суммы на странице релиза.\nПроверить обновления можно в главном меню.",13);
        bool defaults=false;
        reset.Click+=(_,_)=>{defaults=true;theme[0].IsChecked=mode[0].IsChecked=thumb[1].IsChecked=true;Select(0);status.IsChecked=tips.IsChecked=keep.IsChecked=true;Go(0);};
        ok.Click+=(_,_)=>{if(clear.IsChecked==true && MessageBox.Show(dialog,"Удалить закладки во всех PDF?","Luma PDF",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;dialog.DialogResult=true;};
        Go(start);if(dialog.ShowDialog()!=true)return;
        bool newLayout=defaults||Index(mode)!=p.Mode||keep.IsChecked!=p.KeepPanels;
        if(newLayout){p.LeftOpen=p.RightOpen=null;p.LeftSize=240;p.RightSize=218;}else CapturePanels();
        p.Mode=Index(mode);p.KeepPanels=keep.IsChecked==true;p.Thumb=Index(thumb);p.Status=status.IsChecked==true;p.Tips=tips.IsChecked==true;p.Accent=accent;
        p.FollowWindows=Index(theme)==2;p.Light=Index(theme)!=1;p.History=history.IsChecked==true;Preferences.Resume=resume.IsChecked==true;Preferences.Speed=speed.Value;Preferences.Cross=cross.IsChecked==true;
        if(clear.IsChecked==true)Preferences.Marks.Clear();p.Normalize();SaveOptions();
        foreach(var w in Application.Current.Windows.OfType<MainWindow>())
        {
            w.ApplyTheme(w._isLightTheme=EffectiveLight());w.CrossFiles.IsChecked=Preferences.Cross;
            w.ResizePreviews();if(newLayout)w.SetMode();w.UpdateActions();w.RefreshMarks();w.RefreshLibrary();
        }
    }
    private void ResizePreviews()
    {
        double width=new[]{80,112,140}[LayoutPrefs.Thumb];Resources["PreviewWidth"]=width;Resources["PreviewHeight"]=Math.Round(width*1.30);
    }
}
