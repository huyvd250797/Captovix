using System.Windows;
using System.Windows.Controls;
namespace Captovix;
public partial class MainWindow
{
    private void InitializeCanvasMenu()
    {
        Surface.PreviewMouseRightButtonDown+=(_,_)=>{FlushAutoProperties();EndInlineText(true);};
        var menu=new ContextMenu();menu.Items.Add(new MenuItem{Header="Thao tác ảnh"});Surface.ContextMenu=menu;
        Surface.ContextMenuOpening+=(_,e)=>{if(!_editorReady||_session==null){e.Handled=true;return;}BuildCanvasMenu();};
    }
    private void BuildCanvasMenu()
    {
        if(!_editorReady||_session==null||Surface.ContextMenu is not {} menu)return;
        EndInlineText(true);menu.Items.Clear();AddPrecisionMenu(menu);
        var parent=new MenuItem{Header="Chọn nhóm cha",IsEnabled=Surface.Selected?.GroupId!=null};parent.Click+=(_,_)=>SelectGroupParent_Click(this,new());menu.Items.Add(parent);
        var enter=new MenuItem{Header="Vào nhóm / chọn phần tử con",IsEnabled=Surface.Selected?.GroupId!=null};enter.Click+=(_,_)=>EnterGroup_Click(this,new());menu.Items.Add(enter);
        var common=new MenuItem{Header="Thuộc tính chung…",IsEnabled=Surface.SelectedIds.Count>0};common.Click+=(_,_)=>GroupShared_Click(this,new());menu.Items.Add(common);
            bool active=ObjectControl.CanEdit(_session.Document,Surface.SelectedIds)&&Surface.Tool!=EditorTool.Crop;
            var units=AnnotationEditing.Units(_session.Document,Surface.SelectedIds);
            MenuItem Add(ItemsControl owner,string title,Action action,bool enabled=true){var item=new MenuItem{Header=title,IsEnabled=enabled};item.Click+=(_,_)=>action();owner.Items.Add(item);return item;}
            Add(menu,"Sửa Mockup chữ / nút…",()=>EditMockup_Click(this,new()),Surface.Selected?.Mockup!=null&&active);
            Add(menu,"Hoàn tác",()=>Undo_Click(this,new()),_session.CanUndo);Add(menu,"Làm lại",()=>Redo_Click(this,new()),_session.CanRedo);menu.Items.Add(new Separator());
            Add(menu,"Copy đối tượng · Ctrl+C",CopyObjects,Surface.SelectedIds.Count>0);Add(menu,"Dán · Ctrl+V",PasteObjects);
            Add(menu,"Sao chép định dạng",CopyStudioStyle,active&&Surface.SelectedIds.Count==1);Add(menu,"Áp dụng định dạng",PasteStudioStyle,active&&_studioCopiedStyle!=null);Add(menu,"Lưu mẫu chú thích…",SaveStudioTemplate,active);Add(menu,"Chèn mẫu chú thích…",InsertStudioTemplate,AdaptiveImageReady);
            Add(menu,"Hợp nhất ảnh",async ()=>await FlattenSelectedImageAsync(),active&&SelectedImage()!=null);
            Add(menu,"Nhân bản · Ctrl+D",()=>ObjectCommand("Duplicate"),active);
            Add(menu,"Nhóm · Ctrl+G",()=>ObjectCommand("Group"),active&&units.Length>1);
            Add(menu,"Bỏ nhóm · Ctrl+Shift+G",()=>ObjectCommand("Ungroup"),active&&units.Any(u=>u.Any(a=>a.GroupId!=null)));
            var order=new MenuItem{Header="Sắp xếp lớp",IsEnabled=active};menu.Items.Add(order);
            foreach(var (title,command) in new[]{("Lên trước cùng","Front"),("Lên một lớp","Forward"),("Xuống một lớp","Backward"),("Xuống sau cùng","Back")})Add(order,title,()=>ObjectCommand(command));
            var align=new MenuItem{Header="Căn chỉnh",IsEnabled=active};menu.Items.Add(align);AddAlignmentReference(align);
            foreach(var (title,command) in new[]{("Trái","Left"),("Giữa ngang","CenterX"),("Phải","Right"),("Trên","Top"),("Giữa dọc","CenterY"),("Dưới","Bottom")})Add(align,title,()=>AlignObjects(command));
            Add(align,"Chia đều ngang",()=>ObjectCommand("Horizontal"),units.Length>=3);Add(align,"Chia đều dọc",()=>ObjectCommand("Vertical"),units.Length>=3);
            var members=ObjectControl.Members(_session.Document,Surface.SelectedIds);bool unlock=members.Any(a=>a.Locked);
            Add(menu,unlock?"Mở khóa đối tượng":"Khóa đối tượng",()=>{_session.Change(d=>ObjectControl.Lock(d,Surface.SelectedIds,!unlock));Surface.Refresh();SyncProperties();},members.Length>0);
            Add(menu,"Ẩn đối tượng · hiện lại ở Layers",()=>{if(members.Any(a=>a.IsRedaction)&&AppDialog.Show(this,"Ẩn vùng che có thể để lộ nội dung gốc. Tiếp tục?","Cảnh báo bảo mật",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;_session.Change(d=>ObjectControl.Show(d,Surface.SelectedIds,false));Surface.Refresh();SyncProperties();},active);
            Add(menu,"Tháo liên kết đường nối",()=>Surface.DetachConnectors(),active&&members.Any(a=>a.StartAnchor!=null||a.EndAnchor!=null));
            Add(menu,"Xóa đối tượng · Delete",()=>Surface.DeleteSelected(),active);menu.Items.Add(new Separator());
            Add(menu,"Copy ảnh đã chỉnh · Ctrl+Shift+C",()=>Copy_Click(this,new()));Add(menu,"Xuất ảnh…",()=>Export_Click(this,new()));Add(menu,"OCR & chỉnh chữ…",()=>Assist_Click(this,new()));AppMenus.Decorate(menu);
    }
    private void AlignObjects(string tag)
    {
        if(_session==null||Surface.Tool==EditorTool.Crop||!ObjectControl.CanEdit(_session.Document,Surface.SelectedIds))return;
        EndInlineText(true);Surface.CancelInteraction();var ids=Surface.SelectedIds.ToHashSet();_session.Commit();
        _session.Change(d=>{ObjectPrecision.Align(d,ids,Enum.Parse<AnnotationAlignment>(tag),_alignmentReference,EditorRenderer.GeometryBox);});Surface.Refresh();SyncProperties();Surface.Focus();
    }
    private void SyncConnectorTools()
    {
        var selected=Surface.Selected;bool line=selected!=null&&ShapeStudio.IsLine(selected.Kind)||Surface.Tool is EditorTool.Arrow or EditorTool.Line;
        ConnectorPanel.Visibility=line?Visibility.Visible:Visibility.Collapsed;if(!line)return;
        ConnectorRoutePicker.SelectedIndex=(int)(selected!=null&&ShapeStudio.IsLine(selected.Kind)?selected.Route:Surface.ArrowRoute);
        ConnectorAttachToggle.IsChecked=Surface.ConnectToShapes;
        int links=selected==null?0:(selected.StartAnchor!=null?1:0)+(selected.EndAnchor!=null?1:0);
        ConnectorSummary.Text=Surface.SelectedIds.Count>0?$"{Surface.SelectedIds.Count} đối tượng được chọn · {links}/2 đầu đang liên kết":"Kéo từ shape này sang shape khác để tạo đường nối. V để chỉnh hai đầu và điểm điều khiển.";
        DetachConnectorButton.IsEnabled=links>0;
    }
    private void ConnectorRoute_Changed(object sender,SelectionChangedEventArgs e)
    {
        if(!_editorReady||_syncProperties||ConnectorRoutePicker.SelectedIndex<0)return;
        EndInlineText(true);Surface.SetConnectorRoute((ConnectorRoute)ConnectorRoutePicker.SelectedIndex);SyncProperties();
    }
    private void ConnectorAttach_Changed(object sender,RoutedEventArgs e){if(_editorReady&&!_syncProperties)Surface.ConnectToShapes=ConnectorAttachToggle.IsChecked==true;}
    private void DetachConnector_Click(object sender,RoutedEventArgs e){if(!RequireLicense())return;Surface.DetachConnectors();}
}
