using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LumaPdf.Services;
using LumaPdf.ViewModels;

namespace LumaPdf.Views;
public partial class MainWindow
{
    private static WorkspaceState LayoutPrefs => Preferences.Workspace;
    private int _section;
    private bool _tools;
    private void SetupModern()
    {
        ResizePreviews();WatchAppearance();ApplyTheme(_isLightTheme=EffectiveLight());
        SetMode();
        Hub.IsVisibleChanged+=(_,_)=>UpdateActions();
        Loaded+=(_,_)=>UpdateActions();
        SizeChanged+=(_,_)=>FitPanels();
        OpenHub(0);
        Activated+=(_,_)=> {if(Hub.IsVisible) RefreshLibrary();};
        DocumentTabs.PreviewMouseDown+=(_,e)=>
        {
            if(e.OriginalSource is not Visual hit)return;
            var item=hit as TabItem ?? FindVisualParent<TabItem>(hit);
            if(item?.DataContext is not PdfTabViewModel tab)return;
            if(e.ChangedButton==MouseButton.Middle){e.Handled=true;_viewModel.CloseTabCommand.Execute(tab);}
            else if(e.ChangedButton==MouseButton.Left) Hub.Visibility=Visibility.Collapsed;
        };
    }
    private void UpdateActions()
    {
        Shell.RowDefinitions[4].Height=new GridLength(!_full&&!Hub.IsVisible&&LayoutPrefs.Status?30:0);
        DocActions.Visibility=ReadStatus.Visibility=Hub.IsVisible?Visibility.Collapsed:Visibility.Visible;
    }
    private void ChangeTheme(bool light)
    {
        LayoutPrefs.FollowWindows=false; LayoutPrefs.Light=light;
        foreach(var w in Application.Current.Windows.OfType<MainWindow>())
            w.ApplyTheme(w._isLightTheme=light);
        SaveOptions();
    }
    private void SetMode()
    {
        var p=LayoutPrefs;
        _panelWidth=p.LeftSize;ToolsPanel.Width=p.RightSize;
        _tools=p.RightOpen??(p.Mode==2);
        double width=(p.LeftOpen??(p.Mode!=1))?_panelWidth:0;
        if(!_full)Sidebar.Width=new GridLength(width);else _beforeFull=width;
        AdjustBars();
    }
    private void FitPanels()
    {
        if(_full||ActualWidth<700||!_tools)return;
        double room=ActualWidth-288;
        if(Sidebar.Width.Value+ToolsPanel.Width<=room)return;
        ToolsPanel.Width=Math.Clamp(room-Sidebar.Width.Value,205,ToolsPanel.Width);
        if(Sidebar.Width.Value>0)Sidebar.Width=new GridLength(Math.Max(196,room-ToolsPanel.Width));
    }
    private void AdjustBars()
    {
        ToolsPanel.Visibility=!_full && _tools ? Visibility.Visible:Visibility.Collapsed;
        FitPanels();
        if(!_full){Shell.RowDefinitions[0].Height=new GridLength(42);Shell.RowDefinitions[1].Height=new GridLength(LayoutPrefs.Mode==1?38:46);Shell.RowDefinitions[2].Height=new GridLength(0);}
    }
    private void ShowTask(object sender,RoutedEventArgs e)
    {
        Sidebar.Width=new GridLength(270);
        NavigationPanelTabs.SelectedIndex=int.Parse((string)((Button)sender).Tag);
        if(ActualWidth<950){_tools=false;AdjustBars();}
    }
    private void ToolsToggle(object sender,RoutedEventArgs e)
    {
        if(_full||!_viewModel.HasDocument)return;
        BackToPdf(sender,e);_tools=!_tools;AdjustBars();
    }
    private void ShowRecent(object sender,RoutedEventArgs e)=>OpenHub(0);
    private void ShowStars(object sender,RoutedEventArgs e)=>OpenHub(1);
    private void ShowStyle(object sender,RoutedEventArgs e)=>Settings(0);
    private void BackToPdf(object sender,RoutedEventArgs e)
    {
        if(_viewModel.HasDocument){Hub.Visibility=Visibility.Collapsed;DocumentPagesList.Focus();}
    }
    private void OpenHub(int section)
    {
        if(_full)Full(this,new RoutedEventArgs());
        StopMotion();_section=section;
        Hub.Visibility=Visibility.Visible;
        HubTitle.Text=new[]{"Недавние документы","Избранное","Оформление и история"}[section];
        FilterFiles.Clear();RefreshLibrary();
    }
    private void SelectionUpdated()
    {
        if(_viewModel.SelectedTab is null)OpenHub(0);
        else Hub.Visibility=Visibility.Collapsed;
    }
    private void ForgetRecent(object sender,RoutedEventArgs e)
    {
        LayoutPrefs.Recent.Clear();SaveOptions();RefreshLibrary();
    }
    private void ToggleStar(string path)
    {
        if(!LayoutPrefs.Toggle(path))MessageBox.Show(this,"Только локальные PDF с путём до 1024 символов. Максимум 100 избранных.");
        else SaveOptions();
        RefreshSheet();
        RefreshLibrary();
    }
    private void StarCurrent(object sender,RoutedEventArgs e)
    {
        if(_viewModel.SelectedTab is {} tab)ToggleStar(tab.Document.FilePath);
    }
    private void FilterLibrary(object sender,TextChangedEventArgs e)=>RefreshLibrary();
    private void RefreshLibrary()
    {
        if(LibraryRows is null || _section==2)return;
        bool recent=_section==0;
        var files=recent?LayoutPrefs.Recent:LayoutPrefs.Stars;
        ClearRecent.Visibility=recent&&files.Count>0?Visibility.Visible:Visibility.Collapsed;
        LibraryRows.Children.Clear();
        FilterFiles.Visibility=files.Count>0?Visibility.Visible:Visibility.Collapsed;
        foreach(var path in files.Where(p=>p.Contains(FilterFiles.Text.Trim(),StringComparison.OrdinalIgnoreCase)))
        {
            var row=new DockPanel{Margin=new Thickness(0,3,0,3)};
            bool saved=LayoutPrefs.Stars.Contains(path,StringComparer.OrdinalIgnoreCase);
            var star=new Button{Content=saved?"★":"☆",ToolTip=saved?"Убрать из избранного":"В избранное",FontSize=17};
            star.Click+=(_,_)=>ToggleStar(path);
            DockPanel.SetDock(star,Dock.Right);row.Children.Add(star);
            var open=new Button{ToolTip=path,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Content=new TextBlock{Text=Path.GetFileName(path),TextTrimming=TextTrimming.CharacterEllipsis}};
            open.Click+=async (_,_)=>await OpenDocumentAsync(path);
            row.Children.Add(open);LibraryRows.Children.Add(row);
        }
        if(LibraryRows.Children.Count==0)LibraryRows.Children.Add(new TextBlock{TextWrapping=TextWrapping.Wrap,
            Text=files.Count>0?"Ничего не найдено":!recent?"Добавьте документ через меню «В избранное / убрать».":
                LayoutPrefs.History?"Здесь появятся открытые PDF.":"История выключена. Включить её можно в настройках конфиденциальности."});
    }
    private void CloseGroup(object sender,RoutedEventArgs e)
    {
        if(sender is not MenuItem {DataContext:PdfTabViewModel tab} item)return;
        var docs=_viewModel.Documents;
        if(!docs.Contains(tab))return;
        _viewModel.SelectedTab=tab;
        foreach(var other in docs.Skip(item.Tag as string=="right"?docs.IndexOf(tab)+1:0).ToArray())
            if(other!=tab)_viewModel.CloseTabCommand.Execute(other);
    }
}
