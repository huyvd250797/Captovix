using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Captovix;
public partial class MainWindow
{
    private readonly DispatcherTimer _saveTimer=new(){Interval=TimeSpan.FromMilliseconds(550)};
    private readonly DispatcherTimer _textTimer=new(){Interval=TimeSpan.FromMilliseconds(700)};
    private EditorSession? _session;
    private MediaItem? _activeItem;
    private bool _editorReady,_syncProperties,_changingSelection,_fitMode=true,_actualPixels;
    private (bool Fit, bool Actual)? _readoutView;
    private void InitializeEditor()
    {
        _saveTimer.Tick+=async(_,_)=>{_saveTimer.Stop();if(_session?.InTransaction==true||_inlineId!=null){if(_session?.Dirty==true)_saveTimer.Start();return;}await AutoSaveAsync();};
        _textTimer.Tick+=(_,_)=>{_textTimer.Stop();if(_session?.InTransaction==true)Surface.FitSelectionCanvas();_session?.Commit();};
        Surface.SelectionChanged+=SyncProperties;
        Surface.VisualChanged+=UpdateEditorReadout;
        Surface.TextRequested+=BeginInlineText;
        Surface.VisualChanged+=PositionInlineText;
        Surface.CropFinished+=()=>{Surface.Tool=EditorTool.Crop;if(_actualPixels)Actual_Click(this,new RoutedEventArgs());else FitImage();};
        InitializeViewport();InitializeAdaptiveEditor();InitializeMockup();
        InitializeObjectControl();
        InitializeShapeStudio();
        InitializeAnnotationFeatures();
        InitializeCanvasMenu();
        InitializeTextStudio();
        InitializeVisualStudio();InitializeLiveProperties();
        // XAML raises selection events before later named controls exist.
        // Enable callbacks only after all editor subsystems have been wired.
        _editorReady=true;
        SelectTool(EditorTool.Select);
    }
    private void UpdateEditorReadout()
    {
        if(!_editorReady)return;
        // Refresh also fires while a surface is being cleared or replaced.
        // Only read dimensions from a complete, matching document/surface pair.
        if(_session is {} session&&ReferenceEquals(session,Surface.Session)&&Surface.Original!=null&&Surface.Layout is {} layout){
            OriginalSizeLabel.Text=$"Gốc: {Surface.Original.PixelWidth} × {Surface.Original.PixelHeight} px";
            ImageSizeLabel.Text=$"Xuất: {layout.Width} × {layout.Height} px · {session.Document.Annotations.Count} chú thích";
            ImageFidelityHint.Text=ImageFidelity.CanCopyPixels(layout)?"PNG/Copy: giữ pixel vùng không chỉnh. Vừa khung chỉ đổi cách xem.":"Xuất/Copy có resize theo thiết lập; zoom chỉ đổi cách xem.";
            RestoreCropButton.IsEnabled=session.Document.Crop!=null||session.Document.Appearance.OutputCrop!=null;
            ZoomLabel.Text=$"{Surface.PhysicalZoom*100:0.#}%";
            if (_readoutView != (_fitMode, _actualPixels))
            {
                _readoutView = (_fitMode, _actualPixels);
                FitViewButton.SetResourceReference(Control.BackgroundProperty,_fitMode?"Accent":"Surface");FitViewButton.SetResourceReference(Control.ForegroundProperty,_fitMode?"OnAccent":"Text");
                ActualViewButton.SetResourceReference(Control.BackgroundProperty,_actualPixels?"Accent":"Surface");ActualViewButton.SetResourceReference(Control.ForegroundProperty,_actualPixels?"OnAccent":"Text");
            }
            ZoomLabel.ToolTip=$"Zoom xem {Surface.PhysicalZoom*100:0.#}% · Windows scale {Surface.DisplayScale*100:0.#}%. Vừa khung có thể làm chữ trông nhỏ/mềm hơn; 100% = 1 pixel ảnh trên 1 pixel màn hình. Copy/PNG dùng kích thước Xuất / Copy, không dùng zoom.";
        }else{
            OriginalSizeLabel.Text=ImageSizeLabel.Text=ImageFidelityHint.Text="";ZoomLabel.Text="—";RestoreCropButton.IsEnabled=false;
        }
    }
    private void Session_Changed()
    {
        RememberCommittedTool();
        SavedLabel.Text="Đang lưu…";SavedLabel.Foreground=Brushes.DarkOrange;
        UndoButton.IsEnabled=_session?.CanUndo==true;RedoButton.IsEnabled=_session?.CanRedo==true;
        Surface.Refresh();SyncProperties();_saveTimer.Stop();_saveTimer.Start();
    }
    private bool PrepareEditorSave()
    {
        var previous = _licenseCheckpoint;
        _licenseCheckpoint = true;
        try
        {
            if (_mockupInspector?.Flush() == false) return false;
            FlushAutoProperties();
            EndInlineText(true);
            _textTimer.Stop();
            _session?.Commit();
            _saveTimer.Stop();
            return true;
        }
        finally { _licenseCheckpoint = previous; }
    }

    private bool FlushEditsCore(bool report=true)
    {
        if (!PrepareEditorSave()) return false;
        // Finish the older worker before a final save/load can overtake it. Worker never waits for UI.
        try{_autoSaveWork?.GetAwaiter().GetResult();if(_autoSaveWork?.IsCompletedSuccessfully==true&&ReferenceEquals(_autoSaveSession,_session))_session?.MarkSaved(_autoSaveRevision);}catch(Exception ex){App.Log(ex);}
        if(_session==null||_activeItem==null||Surface.Original==null||!_session.Dirty)return true;
        try{
            DocumentStore.Save(_activeItem,_session,Surface.Original);_store.RequestThumbnail(_activeItem);SavedLabel.Text="✓ Đã lưu";SavedLabel.Foreground=new SolidColorBrush(Color.FromRgb(35,148,110));return true;
        }catch(Exception ex){App.Log(ex);SavedLabel.Text="Chưa lưu · Ctrl+S thử lại";SavedLabel.Foreground=Brushes.Firebrick;SetStatus("Không lưu được chú thích: "+ex.Message);if(report)AppDialog.Show(this,"Chưa lưu được phần chỉnh sửa. Nội dung vẫn đang ở Editor; hãy kiểm tra dung lượng/quyền thư mục và nhấn Ctrl+S.\n\n"+ex.Message,"Captovix",MessageBoxButton.OK,MessageBoxImage.Warning);return false;}
    }
    private void UnloadEditor()
    {
        CancelQueuedWheelZoom();
        _mockupInspector?.Clear();_inspectorSession=null;
        _imageLoadGeneration++;_imageLoadCancellation?.Cancel();EndInlineText(false);_textTimer.Stop();_saveTimer.Stop();if(_session!=null)_session.Changed-=Session_Changed;
        _spaceHeld=false;EndPan();Surface.CancelInteraction();
        // Load raises callbacks synchronously. Release the old session first so
        // every subscriber sees the same empty state while the canvas unloads.
        _session=null;_activeItem=null;Surface.Load(null,null);UndoButton.IsEnabled=RedoButton.IsEnabled=false;
    }
    private readonly System.Threading.SemaphoreSlim _imageLoadWorker=new(1);
    private System.Threading.CancellationTokenSource? _imageLoadCancellation;
    private long _imageLoadGeneration;
    private Task? _imageReadWork;
    private Task? _closingReadWork;
    private Task DrainEditorReads()=>_closingReadWork??throw new InvalidOperationException("Editor has not completed its close sequence.");
    private async Task OpenImageAsync(MediaItem item)
    {
        using var measurement=PerformanceTimings.Measure("image.open");
        var generation=++_imageLoadGeneration;var cancellation=new System.Threading.CancellationTokenSource();_imageLoadCancellation?.Cancel();_imageLoadCancellation=cancellation;
        var token=cancellation.Token;CopyButton.IsEnabled=ExportButton.IsEnabled=false;SavedLabel.Text="Đang mở ảnh…";
        try{
        await _imageLoadWorker.WaitAsync(token);
        (BitmapSource bitmap,EditorSession session,string? warning) loaded;
        try{var work=Task.Run(()=>{try{token.ThrowIfCancellationRequested();var image=MediaStore.LoadImage(item.FilePath);token.ThrowIfCancellationRequested();var editing=DocumentStore.Load(item,image,out var message,token);token.ThrowIfCancellationRequested();return(image,editing,message);}catch(OperationCanceledException){EditorRenderer.ReleaseImageCaches(clearSharedRaster:false);throw;}},token);_imageReadWork=work;try{loaded=await work;}finally{if(ReferenceEquals(_imageReadWork,work))_imageReadWork=null;}}finally{_imageLoadWorker.Release();}
        if(token.IsCancellationRequested||generation!=_imageLoadGeneration||!ReferenceEquals(Selected,item))return;
        var (bitmap,session,warning)=loaded;
        _activeItem=item;_session=session;session.Changed+=Session_Changed;
        ImageScroll.Visibility=ImageTools.Visibility=ZoomTools.Visibility=EditorProperties.Visibility=Visibility.Visible;
        Surface.SetDisplayScale(VisualTreeHelper.GetDpi(this).DpiScaleX);Surface.Load(bitmap,session);if(Surface.Tool==EditorTool.Crop)Surface.StartCrop();CopyButton.IsEnabled=ExportButton.IsEnabled=true;SavedLabel.Text="✓ Đã lưu";_fitMode=true;_actualPixels=false;
        _=Dispatcher.BeginInvoke(()=>{if(ReferenceEquals(_session,session))FitImage();},DispatcherPriority.Loaded);
        if(warning!=null){if(session.Dirty){SavedLabel.Text="Đã khôi phục · Ctrl+S để lưu";SavedLabel.SetResourceReference(TextBlock.ForegroundProperty,"Warning");}SetStatus("Kiểm tra trạng thái khôi phục tài liệu.");AppDialog.Show(this,warning,"Kiểm tra dữ liệu chỉnh sửa",MessageBoxButton.OK,MessageBoxImage.Warning);}
        }catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested&&generation==_imageLoadGeneration&&ReferenceEquals(Selected,item)){App.Log(ex);SetStatus("Không mở được ảnh: "+ex.Message);SavedLabel.Text="Không mở được ảnh";}}
        finally{if(ReferenceEquals(_imageLoadCancellation,cancellation))_imageLoadCancellation=null;cancellation.Dispose();}
    }
    // Stable editor/test contract. User morphing uses the separate core path.
    private void SelectTool(EditorTool tool)=>SelectToolCore(tool,false);
    private void SelectToolCore(EditorTool tool,bool preserveSelection)
    {
        if(Surface==null)return;FlushAutoProperties();EndInlineText(true);Surface.CancelInteraction();if(!preserveSelection&&!_morphApplying&&Surface.SelectedIds.Count==1&&Surface.Selected is {} used)_toolRecall.Remember(used);RememberAdaptiveTool(tool);
        if(Surface.Tool==EditorTool.Crop&&tool!=EditorTool.Crop)Surface.ClearCropDraft();
        if(!preserveSelection&&tool is not (EditorTool.Select or EditorTool.Crop))Surface.SelectIds([]);
        if(tool is not (EditorTool.PixelRectangle or EditorTool.PixelEllipse or EditorTool.PixelLasso))Surface.ClearPixelRegion();Surface.Tool=tool;if(!preserveSelection){ApplyLatestSavedStyle(tool);RestoreAdaptiveTool(tool);RecallDrawingStyle(tool);}if(tool==EditorTool.Crop)Surface.StartCrop();Surface.Cursor=tool==EditorTool.Select?Cursors.Arrow:Cursors.Cross;
        foreach(var button in ToolBox.Children.OfType<Button>()){
            var selected=button.Tag?.ToString()==tool.ToString()||button.Tag?.ToString()=="PixelRectangle"&&Surface.IsPixelTool;button.SetResourceReference(Control.BackgroundProperty,selected?"Accent":"Surface");button.SetResourceReference(Control.ForegroundProperty,selected?"OnAccent":"Text");
        }
        SyncProperties();
        ToolHint.Text=tool switch{
            EditorTool.PixelRectangle or EditorTool.PixelEllipse or EditorTool.PixelLasso=>"Kéo vùng pixel trên ảnh nền; Ctrl+C copy, Ctrl+X cắt, Delete xóa; tô màu bên phải.",
            EditorTool.Mockup=>"Mockup · Kéo trọn vùng label/title/nút cũ · nhận chữ và sửa trên nền màu phẳng · Nhấp đúp Mockup để sửa · Alt+kéo tạo chồng · Ctrl+Z hoàn tác.",
            EditorTool.Select=>"Shift/Ctrl+click chọn nhiều • Alt+click chọn lớp dưới • Tay nắm tròn xoay • Shift khóa hướng/tỷ lệ/góc 15° • Ctrl+con lăn zoom; con lăn cuộn dọc; Shift+con lăn cuộn ngang • Space kéo khung nhìn",
            EditorTool.Shape=>"Chọn hình và viền/nền ở bảng thuộc tính → kéo để vẽ • Shift giữ tỷ lệ • V để chọn và sửa lại.",
            EditorTool.Line or EditorTool.Arrow=>"Chọn thẳng/gấp khúc/cong bên phải • Kéo từ shape sang shape để nối • Kéo để vẽ • Shift khóa hướng mỗi 45° • V để sửa đầu mút; chỉnh kiểu nét và đầu mũi tên bên phải.",
            EditorTool.Text=>"Kéo tạo khung chữ có xem trước • Thả để nhập • Kéo tay nắm để resize/reflow • Double-click sửa • Ctrl+Enter hoàn tất.",
            EditorTool.Callout=>"Nhấn điểm đuôi rồi kéo giãn rộng/cao tự do, kể cả đường chéo • Thả để nhập chữ • Chỉ kéo mới tạo • Kéo tâm để dời thân, giữ đuôi • Kéo ngoài tâm dời cả Callout • Công cụ giữ nguyên để vẽ tiếp.",
            EditorTool.Freehand=>"Giữ chuột trái để vẽ tự do • Thả chuột kết thúc nét • Esc hủy nét đang vẽ.",
            EditorTool.Step=>"Click để đặt số bước tự tăng. Nhấp đúp vào bước để sửa số.",
            EditorTool.Crop=>"Kéo vùng hoặc tay nắm rồi thả chuột để crop ngay • Nhập kích thước dùng Áp dụng • Esc hủy • Space kéo khung nhìn.",
            EditorTool.Magnifier=>"Kéo vùng đặt kính tại chỗ • Chỉnh 1.25–8× và hình vùng bên phải • Alt+kéo để đặt kính lên đối tượng có sẵn.",
            EditorTool.Spotlight=>"Kéo vùng giữ sáng • Chỉnh độ tối bên phải • Nhiều vùng sáng được hợp lại; màu/độ tối theo Spotlight trên cùng.",
            EditorTool.Highlight=>"Kéo phủ vùng cần làm nổi bật. Chọn màu ở bảng thuộc tính.",
            EditorTool.Blur or EditorTool.Pixelate=>"Kéo vùng cần xử lý • Khi kéo vùng tạm che kín; thả chuột để áp dụng • Chỉnh mức xử lý bên phải.",
            EditorTool.Cover=>"Kéo vùng để che kín bằng màu đang chọn • Xuất PNG/JPEG để chia sẻ ảnh đã che.",_=>"Kéo vùng trống để vẽ • Bấm đối tượng để sửa • Alt+kéo vẽ chồng."};
    }
    private void Tool_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;if(sender is Button {Tag:string tool}){_session?.Commit();SelectUserTool(Enum.Parse<EditorTool>(tool));Surface.Focus();}}
    private void SyncProperties()
    {
        if(!_editorReady||_syncProperties||_autoApplying)return;_syncProperties=true;
        try{
            ExtendCanvasButton.IsEnabled=_session!=null&&!_busy;var a=Surface.Selected;DeleteAnnotationButton.IsEnabled=a!=null;PropertyTitle.Text=a==null?"Thuộc tính chú thích":a.Kind switch{AnnotationKind.Arrow=>"Mũi tên",AnnotationKind.Rectangle=>"Khung chữ nhật",AnnotationKind.Ellipse=>"Hình ellipse",AnnotationKind.Text=>"Chữ",AnnotationKind.Highlight=>"Highlight",AnnotationKind.Magnifier=>"Kính phóng đại",AnnotationKind.Spotlight=>"Spotlight",AnnotationKind.Blur=>"Làm mờ",AnnotationKind.Pixelate=>"Pixel hóa · dữ liệu cũ",AnnotationKind.ImageLayer=>"Lớp ảnh",AnnotationKind.Cover=>"Che kín",AnnotationKind.Callout=>"Hộp chú thích",AnnotationKind.Freehand=>"Nét vẽ tự do",_=>ShapeStudio.IsClosed(a.Kind)||a.Kind==AnnotationKind.Line?ShapeStudio.Label(a.Kind):"Số bước"};
            if(Surface.SelectedIds.Count>1)PropertyTitle.Text=$"Đã chọn {Surface.SelectedIds.Count} đối tượng";
            if(a!=null){Surface.InkColor=a.Color;Surface.StrokeSize=a.Stroke;Surface.TextSize=a.FontSize;Surface.EffectSize=a.EffectSize;}
            SelectValue(StrokePicker,Surface.StrokeSize);SelectValue(FontPicker,Surface.TextSize);
            SyncTextStudio();SyncObjectControl();SyncShapeStudio();SyncAnnotationFeatures();SyncFocusStudio();SyncCropProperties();SyncAdvancedAnnotation();SyncImageAppearance();SyncVisualStudio();SyncPixelStudio();SyncCompositionControls();SyncMockup();
            foreach(var b in ColorPalette.Children.OfType<Button>())b.BorderThickness=new Thickness(b.Tag?.ToString()==Surface.InkColor?3:1);
            TextProperties.Visibility=a?.Kind is AnnotationKind.Text or AnnotationKind.Callout&&Surface.SelectedIds.Count==1?Visibility.Visible:Visibility.Collapsed;
            StepProperties.Visibility=a?.Kind==AnnotationKind.Step&&Surface.SelectedIds.Count==1?Visibility.Visible:Visibility.Collapsed;
            if(a?.Kind is AnnotationKind.Text or AnnotationKind.Callout&&AnnotationText.Text!=a.Text)AnnotationText.Text=a.Text;
            if(a?.Kind==AnnotationKind.Step)StepNumber.Text=TextStudio.StepLabel(a);
            RestoreCropButton.IsEnabled=_session?.Document.Crop!=null||_session?.Document.Appearance.OutputCrop!=null;
        }finally{_syncProperties=false;}
    }
    private static void SelectValue(ComboBox picker,double value){
        foreach(ComboBoxItem i in picker.Items)if(double.TryParse(i.Tag?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)&&Math.Abs(v-value)<.01){picker.SelectedItem=i;return;}
        var previous=picker.Items.OfType<ComboBoxItem>().FirstOrDefault(x=>Equals(x.Uid,"AdaptiveCustomValue"));if(previous!=null)picker.Items.Remove(previous);var custom=new ComboBoxItem{Uid="AdaptiveCustomValue",Content=$"{value:0.#} px",Tag=value.ToString(CultureInfo.InvariantCulture)};picker.Items.Add(custom);picker.SelectedItem=custom;
    }
    private static double PickedValue(ComboBox picker,double fallback)=>picker.SelectedItem is ComboBoxItem i&&double.TryParse(i.Tag?.ToString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var v)?v:fallback;
    private void Color_Click(object sender,RoutedEventArgs e)
    {if(!RequireLicense())return;
        if(sender is not Button {Tag:string color})return;if(StudioTarget().Kind==AnnotationKind.Step){SetObjectPaint(color,true);return;}Surface.InkColor=color;
        ChangeSelected(a=>{a.Color=color;if(a.Kind==AnnotationKind.Text)a.TextColor=color;});
        if(Surface.Tool==EditorTool.Text&&Surface.SelectedIds.Count==0)Surface.TextDefaults.TextColor=color;
        Surface.Refresh();SyncProperties();
    }
    private void Style_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(!_editorReady||_syncProperties)return;
        var stroke=PickedValue(StrokePicker,4);var font=PickedValue(FontPicker,28);Surface.StrokeSize=stroke;Surface.TextSize=font;
        ChangeSelected(a=>{a.Stroke=stroke;a.FontSize=font;if(_session!=null)EditorRenderer.FitText(a,Surface.EditingBounds,true);});
        Surface.Refresh();SyncProperties();
    }
    private void AnnotationText_Changed(object sender,TextChangedEventArgs e)
    {
        if(_syncProperties||_session==null||!ObjectControl.CanEdit(_session.Document,Surface.SelectedIds)||Surface.Selected is not {Kind:AnnotationKind.Text or AnnotationKind.Callout} a)return;
        _session.Begin();a.Text=AnnotationText.Text.Length>20000?AnnotationText.Text[..20000]:AnnotationText.Text;EditorRenderer.FitText(a,Surface.EditingBounds,true);SavedLabel.Text="Đang chỉnh sửa…";Surface.InvalidateVisual();_textTimer.Stop();_textTimer.Start();
    }
    private void PropertyText_LostFocus(object sender,KeyboardFocusChangedEventArgs e){_textTimer.Stop();if(_session?.InTransaction==true)Surface.FitSelectionCanvas();_session?.Commit();}
    private void PropertyText_KeyDown(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape){_textTimer.Stop();_session?.Cancel();Surface.Refresh();SyncProperties();SavedLabel.Text=_session?.Dirty==true?"Đang lưu…":"✓ Đã lưu";Surface.Focus();e.Handled=true;}
        else if(e.Key==Key.Enter&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){_session?.Commit();Surface.Focus();e.Handled=true;}
    }
    private void StepNumber_Commit(object sender,KeyboardFocusChangedEventArgs e)=>CommitStep();
    private void StepNumber_KeyDown(object sender,KeyEventArgs e){if(e.Key==Key.Enter){CommitStep();Surface.Focus();e.Handled=true;}}
    private void CommitStep(){if(_syncProperties||_session==null||!ObjectControl.CanEdit(_session.Document,Surface.SelectedIds)||Surface.Selected is not {Kind:AnnotationKind.Step} a)return;if(StepNumber.Text!=TextStudio.StepLabel(a)&&TextStudio.TryStepNumber(StepNumber.Text,out var number,out var tenths)){var id=a.Id;_session.Change(d=>d.SetStepNumber(d.Annotations.First(x=>x.Id==id),number,tenths));}SyncProperties();}
    private void DeleteAnnotation_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;Surface.DeleteSelected();}
    private void RestoreCrop_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;if(_session==null)return;SelectTool(EditorTool.Select);try{_=new ImageLayout(new PixelRect(0,0,_session.Document.OriginalWidth,_session.Document.OriginalHeight),_session.Document.Appearance);_session.Change(d=>{d.Crop=null;d.Appearance.OutputCrop=null;});Surface.Refresh();if(_fitMode)FitImage();}catch(Exception ex){SetStatus("Chưa khôi phục crop: "+ex.Message);}}
    private void Undo_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;FlushAutoProperties();Surface.CancelInteraction();if(Surface.Tool==EditorTool.Crop){Surface.ClearCropDraft();return;}_session?.Undo();Surface.Refresh();SyncProperties();if(_fitMode)FitImage();}
    private void Redo_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;FlushAutoProperties();Surface.CancelInteraction();if(Surface.Tool==EditorTool.Crop){Surface.ClearCropDraft();return;}_session?.Redo();Surface.Refresh();SyncProperties();if(_fitMode)FitImage();}
    private void FitImage()
    {
        _fitMode=true;_actualPixels=false;if(_session==null||Surface.Layout is not {} v)return;
        Surface.SetZoom(ImageFidelity.FitZoom(v.Width,v.Height,Math.Max(40,(ImageScroll.ViewportWidth>0?ImageScroll.ViewportWidth:ImageScroll.ActualWidth)-12-2*EditorSurface.WorkspacePad),Math.Max(40,(ImageScroll.ViewportHeight>0?ImageScroll.ViewportHeight:ImageScroll.ActualHeight)-12-2*EditorSurface.WorkspacePad),Surface.DisplayScale));
    }
    private void Fit_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;FitImage();}
    private void Actual_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;ZoomAtCenter(ImageFidelity.ActualZoom(VisualTreeHelper.GetDpi(this).DpiScaleX));_actualPixels=true;UpdateEditorReadout();}
    private void ZoomOut_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;ZoomAtCenter(Surface.Zoom/1.25);}
    private void ZoomIn_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;ZoomAtCenter(Surface.Zoom*1.25);}
    protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi,newDpi);if(Surface==null)return;
        var physical=Surface.PhysicalZoom;Surface.SetDisplayScale(newDpi.DpiScaleX);if(_session==null)return;
        if(_actualPixels)Surface.SetZoom(ImageFidelity.ActualZoom(newDpi.DpiScaleX));
        else if(!_fitMode)Surface.SetZoom(physical/newDpi.DpiScaleX);
        var session=_session;Dispatcher.BeginInvoke(()=>{if(!ReferenceEquals(_session,session))return;if(_fitMode)FitImage();else Surface.Refresh();},DispatcherPriority.Loaded);
    }
    private void Viewport_Changed(object sender,SizeChangedEventArgs e){if(_fitMode&&_inlineId==null&&_session!=null)FitImage();}
    private void Editor_KeyDown(object sender,KeyEventArgs e)
    {if(!LicenseRuntime.Full){e.Handled=true;return;}
        if(_keyEditors.Values.Any(v=>v.Key.IsKeyboardFocusWithin)||_toolKeyEditors.Values.Any(v=>v.Key.IsKeyboardFocusWithin))return;
        if(HandleWorkspaceKeys(e))return;
        if(e.Key==Key.C&&MediaList.IsKeyboardFocusWithin&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){CopyLibrarySelection();e.Handled=true;return;}
        if(e.Key==Key.A&&MediaList.IsKeyboardFocusWithin&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){MediaList.SelectAll();e.Handled=true;return;}
        if(e.Key==Key.Delete&&MediaList.IsKeyboardFocusWithin){Delete_Click(sender,e);e.Handled=true;return;}
        if(HandleVideoKeys(e))return;
        if(e.Key==Key.Escape&&Surface.Tool==EditorTool.Stamp){Surface.CancelInteraction();e.Handled=true;return;}
        var ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);var typing=Keyboard.FocusedElement is TextBoxBase;
        if(TryTextShortcut(e))return;
        if(ViewportKey(e,typing))return;
        if(AdaptiveEditorKey(e,typing))return;
        if(Surface.IsMouseCaptured&&e.Key!=Key.Escape){
            if(ctrl&&e.Key==Key.Z){FlushAutoProperties();Surface.CancelInteraction();_session?.Undo();Surface.Refresh();SyncProperties();}
            e.Handled=true;return;
        }
        if(ctrl&&e.Key==Key.S){if(Surface.Tool==EditorTool.Crop&&!ApplyCropFromFields()){e.Handled=true;return;}if(StepNumber.IsKeyboardFocusWithin)CommitStep();_ = SaveEditorAsync();e.Handled=true;return;}
        if(typing||Keyboard.FocusedElement is ComboBox or ComboBoxItem||_session==null||_busy)return;
        if(TryToolShortcut(e))return;
        if(!ctrl&&e.Key==Key.F2){BeginInlineText();e.Handled=true;return;}
        if(ctrl){
            if(Surface.IsPixelTool&&Surface.PixelRegion!=null&&!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)&&e.Key is Key.C or Key.X){PixelAction(e.Key==Key.C?"Copy":"Cut");e.Handled=true;return;}
            if(e.Key==Key.D){ObjectCommand("Duplicate");e.Handled=true;return;}
            if(e.Key==Key.G){ObjectCommand(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?"Ungroup":"Group");e.Handled=true;return;}
            if(e.Key is Key.OemCloseBrackets or Key.OemOpenBrackets){ObjectCommand(e.Key==Key.OemCloseBrackets?(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?"Front":"Forward"):(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?"Back":"Backward"));e.Handled=true;return;}
            if(e.Key==Key.Z){if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))Redo_Click(sender,e);else Undo_Click(sender,e);e.Handled=true;}
            else if(e.Key==Key.Y){Redo_Click(sender,e);e.Handled=true;}
            else if(e.Key==Key.C){if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)||Surface.SelectedIds.Count==0)Copy_Click(sender,e);else CopyObjects();e.Handled=true;}
            else if(e.Key==Key.V){PasteObjects();e.Handled=true;}
            else if(e.Key==Key.A){Surface.SelectAll();e.Handled=true;}
            return;
        }
        if(Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))return;
        if(e.Key==Key.Escape){Surface.CancelInteraction();Surface.ClearCropDraft();Surface.ClearPixelRegion();e.Handled=true;return;}
        if(Surface.IsPixelTool&&Surface.PixelRegion!=null&&e.Key==Key.Delete){PixelAction("Erase");e.Handled=true;return;}
        if(e.Key==Key.Delete){Surface.DeleteSelected();e.Handled=true;return;}
        double step=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?10:1;
        if(e.Key is Key.Left or Key.Right or Key.Up or Key.Down){Surface.Nudge(e.Key==Key.Left?-step:e.Key==Key.Right?step:0,e.Key==Key.Up?-step:e.Key==Key.Down?step:0);e.Handled=true;return;}

    }
}
