namespace Captovix;

/// <summary>Local ordering is independent of capture dates and file paths.</summary>
public static class LibraryWorkspaceOrder
{
    public static MediaItem[] Display(IEnumerable<MediaItem> items)
    {
        var all=items.ToArray();
        return all.Any(i=>i.WorkspaceOrder.HasValue)
            ? all.OrderBy(i=>i.WorkspaceOrder.HasValue?1:0).ThenBy(i=>i.WorkspaceOrder??0).ThenByDescending(i=>i.Created).ThenBy(i=>i.Id,StringComparer.Ordinal).ToArray()
            : all.OrderByDescending(i=>i.Pinned).ThenByDescending(i=>i.Favorite).ThenByDescending(i=>i.Created).ThenBy(i=>i.Id,StringComparer.Ordinal).ToArray();
    }
    public static MediaItem[] Move(IEnumerable<MediaItem> items,IEnumerable<string> selected,string target,bool after)
    {
        var all=Display(items);var ids=selected.ToHashSet(StringComparer.Ordinal);
        if(ids.Contains(target))return all;
        var moved=all.Where(i=>ids.Contains(i.Id)).ToArray();var rest=all.Where(i=>!ids.Contains(i.Id)).ToList();
        int at=rest.FindIndex(i=>i.Id==target);if(at<0||moved.Length==0)return all;
        rest.InsertRange(at+(after?1:0),moved);return rest.ToArray();
    }
    public static MediaItem[] CopyOrder(IEnumerable<MediaItem> visible,IEnumerable<MediaItem> selected)
    {
        var ids=selected.Select(i=>i.Id).ToHashSet(StringComparer.Ordinal);
        return visible.Where(i=>ids.Contains(i.Id)).Reverse().ToArray();
    }
}
