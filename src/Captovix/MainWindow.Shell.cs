using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
namespace Captovix;
public partial class MainWindow
{
    private bool _libraryBottom;
    private double _libraryWidth=190,_filmstripHeight=112,_inspectorWidth=250;
    private void Sidebar_Resized(object sender,System.Windows.Controls.Primitives.DragCompletedEventArgs e){if(_videoStudio){SaveStudioResize(sender);return;}if(!_libraryBottom)_libraryWidth=LibraryColumn.ActualWidth;else _filmstripHeight=FilmstripRow.ActualHeight;if(InspectorPane.Visibility==Visibility.Visible)_inspectorWidth=InspectorColumn.ActualWidth;SaveLibraryLayout();if(_session!=null){_fitMode=true;_actualPixels=false;FitImage();}}
    private readonly System.Collections.Generic.Dictionary<Button,object> _libraryLabels=new();
    private Style? _mediaCardStyle;
    private bool? _appliedLibraryOrientation;
    private double _appliedLibraryCardWidth=double.NaN;
    private Window? _settingsDialog;
    private void InitializeShell()
    {
        try{var path=Path.Combine(App.DataRoot,"editor-layout.json");if(File.Exists(path)){using var d=JsonDocument.Parse(File.ReadAllText(path));_libraryBottom=d.RootElement.TryGetProperty("LibraryBottom",out var b)&&b.GetBoolean();if(d.RootElement.TryGetProperty("LibraryWidth",out var w))_libraryWidth=Math.Clamp(w.GetDouble(),140,480);if(d.RootElement.TryGetProperty("FilmstripHeight",out var h))_filmstripHeight=Math.Clamp(h.GetDouble(),96,260);if(!d.RootElement.TryGetProperty("LayoutVersion",out var layoutVersion)||layoutVersion.GetInt32()<125)_filmstripHeight=Math.Min(_filmstripHeight,112);if(d.RootElement.TryGetProperty("InspectorWidth",out var i))_inspectorWidth=Math.Clamp(i.GetDouble(),210,520);InspectorColumn.Width=new(_inspectorWidth);}}catch(Exception ex){App.Log(ex);}
        MediaLocationButton.ToolTip="Lưu media mới: "+_store.Root+"\nBấm để chọn thư mục khác.";ApplyLibraryLayout();LibraryMorePopup.Child.AddHandler(Button.ClickEvent,new RoutedEventHandler((_,_)=>LibraryMorePopup.IsOpen=false));
    }
    private void ApplyLibraryLayout()
    {
        LibraryColumn.MinWidth=_libraryBottom?0:140;LibraryColumn.MaxWidth=_libraryBottom?0:480;LibraryColumn.Width=new(_libraryBottom?0:_libraryWidth);FilmstripRow.MinHeight=_libraryBottom?96:0;FilmstripRow.MaxHeight=_libraryBottom?260:0;FilmstripRow.Height=new(_libraryBottom?_filmstripHeight:0);
        LibrarySplitter.Visibility=_libraryBottom?Visibility.Collapsed:Visibility.Visible;FilmstripSplitter.Visibility=_libraryBottom?Visibility.Visible:Visibility.Collapsed;
        InspectorColumn.MinWidth=InspectorPane.Visibility==Visibility.Visible?210:0;InspectorColumn.MaxWidth=520;MediaList.Tag=_libraryBottom?Math.Clamp(_filmstripHeight-70,24,180):76d;
        Grid.SetRow(LibraryPane,_libraryBottom?2:0);Grid.SetColumn(LibraryPane,0);Grid.SetColumnSpan(LibraryPane,_libraryBottom?3:1);
        Grid.SetColumn(EditorPane,_libraryBottom?0:2);Grid.SetColumnSpan(EditorPane,_libraryBottom?3:1);
        DockPanel.SetDock(LibraryActionsHost,_libraryBottom?Dock.Left:Dock.Bottom);
        LibraryMorePopup.IsOpen=false;
        foreach(var button in LibraryFooterRow.Children.OfType<Button>()){
            bool visible=button==LibraryNewButton||button==LibraryDeleteButton||button==ArchiveButton||button==LibraryLayoutButton;
            button.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
            if(!visible)continue;
            var key=button==LibraryNewButton?"Add":button==LibraryDeleteButton?"Delete":button==ArchiveButton?"Library":_libraryBottom?"LibraryVertical":"LibraryHorizontal";
            button.Content=AppIcons.Content(key,"",_libraryBottom?14:17);button.Width=28;button.Height=_libraryBottom?20:30;button.MinWidth=28;button.MinHeight=_libraryBottom?20:30;button.Margin=_libraryBottom?new Thickness(1,0,1,0):new Thickness(1);button.Padding=new(2);
        }
        LibraryLayoutButton.ToolTip=_libraryBottom?"Chuyển sang thư viện dọc bên trái":"Chuyển sang thư viện ngang phía dưới";
        System.Windows.Automation.AutomationProperties.SetName(LibraryLayoutButton,LibraryLayoutButton.ToolTip.ToString());
        LibraryFooterRow.Height=double.NaN;LibraryFooterRow.Width=_libraryBottom?34:double.NaN;LibraryFooterRow.Orientation=_libraryBottom?Orientation.Vertical:Orientation.Horizontal;
        DockPanel.SetDock(LibraryHeader,Dock.Top);LibraryHeader.Width=double.NaN;LibraryHeader.Visibility=_libraryBottom?Visibility.Collapsed:Visibility.Visible;
        VirtualizingPanel.SetScrollUnit(MediaList,ScrollUnit.Pixel);
        bool orientationChanged=_appliedLibraryOrientation!=_libraryBottom;
        double cardWidth=_libraryBottom?Math.Clamp((_filmstripHeight-36)*1.4,85,250):double.NaN;
        bool cardChanged=orientationChanged||!_appliedLibraryCardWidth.Equals(cardWidth);
        if(orientationChanged){
            var factory=new FrameworkElementFactory(typeof(VirtualizingStackPanel));factory.SetValue(VirtualizingPanel.ScrollUnitProperty,ScrollUnit.Pixel);factory.SetValue(VirtualizingStackPanel.OrientationProperty,_libraryBottom?Orientation.Horizontal:Orientation.Vertical);MediaList.ItemsPanel=new ItemsPanelTemplate(factory);
            _appliedLibraryOrientation=_libraryBottom;
        }
        if(cardChanged){
            _mediaCardStyle??=MediaList.ItemContainerStyle;var style=new Style(typeof(ListBoxItem),_mediaCardStyle);style.Setters.Add(new Setter(FrameworkElement.WidthProperty,cardWidth));MediaList.ItemContainerStyle=style;
            _appliedLibraryCardWidth=cardWidth;
        }
        ScrollViewer.SetHorizontalScrollBarVisibility(MediaList,_libraryBottom?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled);ScrollViewer.SetVerticalScrollBarVisibility(MediaList,_libraryBottom?ScrollBarVisibility.Disabled:ScrollBarVisibility.Auto);
        if(orientationChanged||cardChanged)Dispatcher.BeginInvoke(()=>{if(_fitMode&&_session!=null)FitImage();if(Selected!=null)MediaList.ScrollIntoView(Selected);});
    }
    private void LibraryLayout_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;_libraryBottom=(sender as MenuItem)?.Tag?.ToString()=="Bottom";SaveLibraryLayout();}
    private void ToggleLibrary_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;_libraryBottom=!_libraryBottom;SaveLibraryLayout();}
    private void SaveLibraryLayout(){ApplyLibraryLayout();try{MediaStore.AtomicWrite(Path.Combine(App.DataRoot,"editor-layout.json"),JsonSerializer.Serialize(new{LayoutVersion=125,LibraryBottom=_libraryBottom,LibraryWidth=_libraryWidth,FilmstripHeight=_filmstripHeight,InspectorWidth=_inspectorWidth}));}catch(Exception ex){App.Log(ex);SetStatus("Chưa lưu được bố cục thư viện: "+ex.Message);}}
    private void ToggleInspector_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;bool hide=InspectorPane.Visibility==Visibility.Visible;InspectorPane.Visibility=hide?Visibility.Collapsed:Visibility.Visible;InspectorColumn.MinWidth=hide?0:210;InspectorColumn.Width=new(hide?0:_inspectorWidth);if(_fitMode)FitImage();}
    private void ExitMenu_Click(object sender,RoutedEventArgs e)=>RequestExit();
    private void SettingsMenu_Click(object sender,RoutedEventArgs e)=>OpenSettings((sender as FrameworkElement)?.Tag?.ToString()??"Capture");
    private void OpenSettings(string selected)
    {
        if(!LicenseRuntime.Full&&selected!="Updates"){RequireLicense();return;}
        if(_settingsDialog!=null){_settingsDialog.Activate();return;}if(_busy){SetStatus("Kết thúc phiên chụp/quay trước khi mở thiết lập.");return;}
        FlushAutoProperties();
        var dialog=new Window{Owner=this,Title="Captovix · Thiết lập",Width=Math.Min(880,SystemParameters.WorkArea.Width-32),Height=Math.Min(660,SystemParameters.WorkArea.Height-32),MinWidth=Math.Min(720,SystemParameters.WorkArea.Width-32),MinHeight=Math.Min(440,SystemParameters.WorkArea.Height-32),WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};_settingsDialog=dialog;
        dialog.SetResourceReference(StyleProperty,typeof(Window));
        var shell=new DockPanel{Margin=new Thickness(16)};dialog.Content=shell;
        var footer=new DockPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(footer,Dock.Bottom);shell.Children.Add(footer);
        var close=new Button{Content="Đóng",MinWidth=88,Height=36,Padding=new Thickness(12,4,12,4)};close.Click+=(_,_)=>dialog.Close();DockPanel.SetDock(close,Dock.Right);footer.Children.Add(close);
        var note=new TextBlock{Text="Lưu thay đổi bằng nút Lưu của từng nhóm thiết lập.",TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};note.SetResourceReference(TextBlock.ForegroundProperty,"Muted");footer.Children.Add(note);
        var layout=new Grid();layout.ColumnDefinitions.Add(new(){Width=new(210)});layout.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});shell.Children.Add(layout);
        var nav=new DockPanel{Margin=new Thickness(0,0,12,0)};layout.Children.Add(nav);var search=new TextBox{ToolTip="Tìm nhóm hoặc nội dung cài đặt"};var searchLabel=new TextBlock{Text="TÌM CÀI ĐẶT",FontSize=11,Margin=new Thickness(2,0,0,6)};searchLabel.SetResourceReference(TextBlock.ForegroundProperty,"Muted");DockPanel.SetDock(searchLabel,Dock.Top);nav.Children.Add(searchLabel);ProfessionalControls.Field(search);search.SetResourceReference(StyleProperty,"SettingsTextField");search.Margin=new Thickness(0,0,0,10);DockPanel.SetDock(search,Dock.Top);nav.Children.Add(search);
        var navList=new StackPanel();
        var noResults=new TextBlock{Text="Không tìm thấy nhóm phù hợp.",TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed,Margin=new Thickness(4,8,4,4)};
        noResults.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
        nav.Children.Add(new ScrollViewer{Content=navList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var host=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};Grid.SetColumn(host,1);layout.Children.Add(host);
        var views=new Dictionary<string,FrameworkElement>{{"Capture",CaptureSettingsView},{"Editor",EditorSettingsView},{"Hotkeys",HotkeysSettingsView},{"Updates",UpdatesExpander},{"Metadata",MetadataSettingsView}};
        views["Appearance"]=BuildAppearanceSettings();views["Storage"]=BuildStorageSettings();
        var entries=new[]{("Capture","Chụp & quay","Camera"),("Appearance","Giao diện","Layout"),("Editor","Trình chỉnh sửa","Settings"),("Hotkeys","Phím tắt & chạy nền","Settings"),("Storage","Dung lượng & bộ nhớ","Folder"),("Metadata","Thông tin ảnh / video","ImageLayer"),("Updates","Cập nhật ứng dụng","Refresh")};
        var buttons=new Dictionary<string,Button>();FrameworkElement? mounted=null;
        void Show(string key){if(!LicenseRuntime.Full&&key!="Updates"){RequireLicense();return;}if(mounted!=null){if(host.Content is ScrollViewer previous)previous.Content=null;host.Content=null;if(mounted!=views["Appearance"]&&mounted!=views["Storage"])SettingsStaging.Children.Add(mounted);}mounted=views[key];SettingsStaging.Children.Remove(mounted);if(mounted is Expander ex)ex.IsExpanded=true;ProfessionalControls.NormalizeSettings(mounted);host.Content=key=="Appearance"?mounted:new ScrollViewer{Content=mounted,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};foreach(var kv in buttons){kv.Value.SetResourceReference(Control.BackgroundProperty,kv.Key==key?"Soft":"Surface");kv.Value.SetResourceReference(Control.ForegroundProperty,kv.Key==key?"AccentText":"Text");}}
        foreach(var entry in entries){var key=entry.Item1;var b=new Button{Content=entry.Item2,Height=38,MinHeight=38,Margin=new Thickness(0,0,0,5),Padding=new Thickness(10,4,10,4),HorizontalContentAlignment=HorizontalAlignment.Stretch};var border=new FrameworkElementFactory(typeof(Border));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Left);presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(presenter);var template=new ControlTemplate(typeof(Button)){VisualTree=border};
            var focus=new Trigger{Property=UIElement.IsKeyboardFocusedProperty,Value=true};
            focus.Setters.Add(new Setter(Control.BorderBrushProperty,new DynamicResourceExtension("AccentText")));
            focus.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));
            border.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));
            template.Triggers.Add(focus);b.Template=template;b.Click+=(_,_)=>Show(key);buttons.Add(key,b);navList.Children.Add(b);}
        navList.Children.Add(noResults);
        search.TextChanged+=(_,_)=>{var q=SmartLibraryQuery.Normalize(search.Text);foreach(var entry in entries){var key=entry.Item1;var text=entry.Item2+" "+string.Join(" ",ProfessionalControls.Logical(views[key]).Select(x=>x switch{TextBlock tb=>tb.Text,ContentControl c when c.Content is string label=>label,_=>""}));buttons[key].Visibility=SmartLibraryQuery.Normalize(text).Contains(q)?Visibility.Visible:Visibility.Collapsed;}
            noResults.Visibility=buttons.Values.Any(button=>button.Visibility==Visibility.Visible)?Visibility.Collapsed:Visibility.Visible;};
        Show(views.ContainsKey(selected)?selected:"Capture");
        dialog.Closing+=(_,_)=>{AppearanceManager.DiscardPreview();FlushAutoProperties();if(mounted!=null){if(host.Content is ScrollViewer scroll)scroll.Content=null;host.Content=null;if(mounted!=views["Appearance"]&&mounted!=views["Storage"])SettingsStaging.Children.Add(mounted);mounted=null;}_settingsDialog=null;Dispatcher.BeginInvoke(RenderUpdateUi);};dialog.ShowDialog();
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root){foreach(var child in System.Windows.LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>()){yield return child;foreach(var next in Descendants(child))yield return next;}}
}
