using System.Globalization;
using System.Text;
namespace Captovix;

// Pure helpers shared by the UI and regression suite. No I/O or image copies.
public static class AdaptiveEditorOperations
{
    public static string SearchKey(string text)
    {
        var normalized=text.Normalize(NormalizationForm.FormD);
        return new string(normalized.Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant().Replace('đ','d');
    }
    public static bool Matches(string label,string query)=>SearchKey(query).Split(' ',StringSplitOptions.RemoveEmptyEntries).All(word=>SearchKey(label).Contains(word,StringComparison.Ordinal));
    public static string DescribeChange(int before,int after)=>after>before?$"Thêm {after-before} đối tượng":after<before?$"Xóa {before-after} đối tượng":"Chỉnh sửa / bố cục ảnh";
    public static SnapResult GridSnap(AnnotationBox box,SnapResult result,double grid,double tolerance,bool axisLock,double dx,double dy)
    {
        if(!double.IsFinite(grid)||grid<=0||!double.IsFinite(tolerance)||tolerance<0)return result;
        double x=result.X,y=result.Y;double? gx=result.GuideX,gy=result.GuideY;
        if(gx==null&&(!axisLock||dx!=0)){double edge=Math.Round((box.X+x)/grid)*grid;double delta=edge-box.X-x;if(Math.Abs(delta)<=tolerance){x+=delta;gx=edge;}}
        if(gy==null&&(!axisLock||dy!=0)){double edge=Math.Round((box.Y+y)/grid)*grid;double delta=edge-box.Y-y;if(Math.Abs(delta)<=tolerance){y+=delta;gy=edge;}}
        return new(x,y,gx,gy);
    }
    // Tree is front-to-back, underlying document is back-to-front. Only move
    // complete sibling units in one render tier; no cross-parent reparenting.
    public static bool ReorderSibling(EditorDocument doc,IEnumerable<string> source,IEnumerable<string> target,string? scope,bool above)
    {
        var s=source.ToHashSet();var t=target.ToHashSet();if(s.Count==0||t.Count==0||s.Overlaps(t))return false;
        var all=doc.Annotations;var picked=all.Where(a=>s.Contains(a.Id)).ToArray();var dest=all.Where(a=>t.Contains(a.Id)).ToArray();
        if(picked.Length!=s.Count||dest.Length!=t.Count||picked.Any(a=>a.Locked||!a.Visible))return false;
        string? Unit(Annotation a){var chain=GroupLayout.Chain(a);int i=scope==null?0:Array.IndexOf(chain,scope)+1;if(scope!=null&&i==0)return null;return i<chain.Length?"g:"+chain[i]:"a:"+a.Id;}
        bool Complete(Annotation[] entries,HashSet<string> ids){var unit=Unit(entries[0]);return unit!=null&&entries.All(a=>Unit(a)==unit)&&all.Where(a=>Unit(a)==unit).All(a=>ids.Contains(a.Id));}
        if(!Complete(picked,s)||!Complete(dest,t))return false;
        int tier=AnnotationEditing.Tier(picked[0]);if(picked.Concat(dest).Any(a=>AnnotationEditing.Tier(a)!=tier))return false;
        var order=all.Where(a=>!s.Contains(a.Id)).ToList();int at=above?order.FindLastIndex(a=>t.Contains(a.Id))+1:order.FindIndex(a=>t.Contains(a.Id));order.InsertRange(at,picked);
        if(order.SequenceEqual(all))return false;doc.Annotations=order;return true;
    }
    public static bool HiddenPrivacy(EditorDocument doc)=>doc.Annotations.Any(a=>a.IsRedaction&&!a.Visible);
}
