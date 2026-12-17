using System.Windows;
using System.Windows.Controls;
namespace Captovix;
public partial class MainWindow
{
    private void ResizeWorkspaceCanvas_Click(object sender,RoutedEventArgs e)
    {
        if(!WorkspaceReady()||_session is not {} session||!FlushEdits())return;
        var doc=session.Document;var current=new ImageLayout(doc.Viewport,doc.Appearance);
        var panel=new StackPanel{Margin=new(18)};var dialog=FormDialog("Mở rộng canvas",panel,400,345);
        panel.Children.Add(new TextBlock{Text="Giữ nguyên pixel ảnh và đối tượng. Chỉ thêm không gian quanh canvas.",TextWrapping=TextWrapping.Wrap});
        var width=Input(panel,"Rộng đầu ra (px)",current.Width.ToString());var height=Input(panel,"Cao đầu ra (px)",current.Height.ToString());
        var anchor=new ComboBox{ItemsSource=new[]{"Trên trái","Trên giữa","Trên phải","Giữa trái","Chính giữa","Giữa phải","Dưới trái","Dưới giữa","Dưới phải"},SelectedIndex=4};panel.Children.Add(anchor);
        var error=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(error);
        panel.Children.Add(ActionButton("Áp dụng",()=>{try{
            if(!ReferenceEquals(session,_session))throw new InvalidOperationException("Canvas đang mở đã thay đổi.");
            int w=int.Parse(width.Text),h=int.Parse(height.Text);if(w<1||h<1||w>32768||h>32768)throw new InvalidOperationException("Kích thước không hợp lệ.");int dx=checked(w-current.Width),dy=checked(h-current.Height);
            if(dx<0||dy<0)throw new InvalidOperationException("Chỉ mở rộng canvas; dùng Crop nếu muốn thu nhỏ.");
            if(dx==0&&dy==0){dialog.Close();return;}
            int a=anchor.SelectedIndex,left=dx*(a%3)/2,top=dy*(a/3)/2;
            var next=CanvasEditing.Expand(doc.Viewport,doc.Appearance,left,top,dx-left,dy-top);
            EndInlineText(true);Surface.CancelInteraction();session.Change(d=>{d.Appearance=next;d.Validate(d.OriginalWidth,d.OriginalHeight,d.SourceHash);});Surface.Refresh();SyncProperties();FitImage();dialog.Close();SetStatus("Đã mở rộng canvas · Ctrl+Z để hoàn tác.");
        }catch(Exception ex){error.Text=ex.Message;}}));dialog.ShowDialog();
    }
    private void CenterWorkspaceLayers_Click(object sender,RoutedEventArgs e)
    {
        if(!WorkspaceReady()||_session==null||Surface.SelectedIds.Count==0||!ObjectControl.CanEdit(_session.Document,Surface.SelectedIds))return;
        try{EndInlineText(true);Surface.CancelInteraction();var ids=Surface.SelectedIds.ToArray();_session.Change(d=>{
            var layout=new ImageLayout(d.Viewport,d.Appearance);var box=ObjectPrecision.Frame(d,ids,EditorRenderer.GeometryBox);
            var delta=layout.SourceDelta(layout.Width/2d-box.CenterX,layout.Height/2d-box.CenterY);
            ConnectorStudio.DetachForTransform(d,ids.ToHashSet());foreach(var layer in ObjectControl.Members(d,ids))layer.Translate(delta.X,delta.Y);
            ObjectPrecision.RevealOutside(d,ids,EditorRenderer.GeometryBox);
        });Surface.Refresh();SyncProperties();}catch(Exception ex){SetStatus(ex.Message);}
    }
    private void EqualWorkspaceWidth_Click(object sender,RoutedEventArgs e)=>EqualWorkspaceLayers(true);
    private void EqualWorkspaceHeight_Click(object sender,RoutedEventArgs e)=>EqualWorkspaceLayers(false);
    private void EqualWorkspaceLayers(bool width)
    {
        if(!WorkspaceReady()||_session==null||Surface.SelectedIds.Count<2)return;
        var ids=Surface.SelectedIds.ToHashSet();var doc=_session.Document;var layers=doc.Annotations.Where(a=>ids.Contains(a.Id)).ToArray();
        if(layers.Length<2||layers.Any(a=>a.Kind!=AnnotationKind.ImageLayer||a.Width<=0||a.Height<=0||GroupLayout.Chain(a).Length>0)||!ObjectControl.CanEdit(doc,ids)){SetStatus("Chọn ít nhất hai lớp ảnh riêng, hiện và mở khóa (không trong nhóm).");return;}
        try{EndInlineText(true);Surface.CancelInteraction();var reference=layers.FirstOrDefault(a=>a.Id==Surface.SelectedId)??layers[0];double size=width?reference.Width:reference.Height;
            _session.Change(d=>{foreach(var a in d.Annotations.Where(a=>ids.Contains(a.Id))){double x=a.Left,y=a.Top,w=a.Width,h=a.Height;double scale=size/(width?w:h);a.X1=x;a.Y1=y;a.X2=x+w*scale;a.Y2=y+h*scale;}d.Validate(d.OriginalWidth,d.OriginalHeight,d.SourceHash);});Surface.Refresh();SyncProperties();SetStatus("Đã đồng nhất kích thước lớp ảnh, giữ tỷ lệ.");
        }catch(Exception ex){SetStatus(ex.Message);}
    }
}
