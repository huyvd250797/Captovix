using System.IO;
using System.Windows;
using Microsoft.Win32;
namespace Captovix;
public partial class MainWindow
{
    private Annotation? _studioCopiedStyle;
    private string StudioTemplateFolder=>Path.Combine(App.DataRoot,"AnnotationTemplates");
    private void CopyStudioStyle(){if(!RequireLicense()||!AdaptiveSelectionReady||Surface.SelectedIds.Count!=1||Surface.Selected is not {} a||!SmartAnnotationOperations.StyleCompatible(a,a))return;_studioCopiedStyle=a.Copy();_studioCopiedStyle.PixelPng=null;SetStatus("Đã sao chép định dạng · chọn đối tượng đích rồi Áp dụng định dạng.");}
    private void PasteStudioStyle(){if(!RequireLicense()||!AdaptiveSelectionReady||_studioCopiedStyle is not {} style||!PrepareEditorSave())return;try{int count=0;ChangeSelected(a=>{if(SmartAnnotationOperations.ApplyStyle(style,a))count++;});Surface.Refresh();SyncProperties();SetStatus($"Đã áp dụng định dạng cho {count} đối tượng tương thích · Ctrl+Z hoàn tác.");}catch(Exception ex){SetStatus(ex.Message);}}
    private void SaveStudioTemplate(){if(!RequireLicense()||!AdaptiveSelectionReady||!PrepareEditorSave())return;try{var json=SmartAnnotationOperations.CreateTemplate(_session!.Document,Surface.SelectedIds);Directory.CreateDirectory(StudioTemplateFolder);var picker=new SaveFileDialog{InitialDirectory=StudioTemplateFolder,FileName="Chu-thich.cvxannotation",Filter="Mẫu chú thích Captovix|*.cvxannotation",DefaultExt=".cvxannotation"};if(picker.ShowDialog(this)!=true)return;MediaStore.AtomicWrite(picker.FileName,json);SetStatus("Đã lưu mẫu chú thích vector.");}catch(Exception ex){SetStatus(ex.Message);}}
    private void InsertStudioTemplate(){if(!RequireLicense()||!AdaptiveImageReady||!PrepareEditorSave())return;try{Directory.CreateDirectory(StudioTemplateFolder);var picker=new OpenFileDialog{InitialDirectory=StudioTemplateFolder,Filter="Mẫu chú thích Captovix|*.cvxannotation"};if(picker.ShowDialog(this)!=true)return;if(new FileInfo(picker.FileName).Length>AnnotationClipboard.MaxChars*4L)throw new IOException("Mẫu quá lớn.");var json=File.ReadAllText(picker.FileName);SmartAnnotationOperations.ValidateTemplate(json);HashSet<string> ids=[];_session!.Change(d=>{ids=AnnotationClipboard.Paste(d,json,16,EditorRenderer.Box,Surface.EditingBounds);RasterPixels.ValidateDecoded(d);});SelectTool(EditorTool.Select);Surface.SelectIds(ids);Surface.Refresh();SyncProperties();SetStatus($"Đã chèn {ids.Count} đối tượng từ mẫu · Ctrl+Z hoàn tác.");}catch(Exception ex){SetStatus(ex.Message);}}
}
