using System.Globalization;
using System.IO;
using System.Text;
namespace Captovix;
internal static class SmartLibraryQuery
{
    internal static string Normalize(string? text)
    {
        var result=new StringBuilder();foreach(char c in (text??"").Normalize(NormalizationForm.FormD).ToLowerInvariant())
            if(CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark)result.Append(c=='đ'?'d':c);
        return result.ToString().Normalize(NormalizationForm.FormC);
    }
    internal static IEnumerable<string> Collections(MediaItem i)=>new[]{i.Collection}.Concat(i.ExtraCollections??[]).Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.CurrentCultureIgnoreCase);
    internal static bool MatchesText(MediaItem i,string? query)
    {
        if(string.IsNullOrWhiteSpace(query))return true;
        var hay=Normalize(string.Join(" ",new[]{i.Title,Path.GetFileName(i.FilePath),i.Source,i.Notes,string.Join(" ",Collections(i)),string.Join(" ",i.Tags??[]),i.IsVideo?"video":"ảnh",i.Created.ToLocalTime().ToString("dd/MM/yyyy")}));
        return Normalize(query).Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).All(hay.Contains);
    }
    internal static bool IsProtected(MediaItem i,bool protectFavorites)=>i.Pinned||i.Protected||(protectFavorites&&i.Favorite);
    internal static long Size(MediaItem i){try{return new FileInfo(i.FilePath).Length;}catch{return -1;}}
    internal static DateTime Modified(MediaItem i){try{var path=i.IsVideo?i.FilePath:DocumentStore.EditPath(i.Id);return File.GetLastWriteTimeUtc(File.Exists(path)?path:i.FilePath);}catch{return i.Created.UtcDateTime;}}
    internal static IEnumerable<MediaItem> Sort(IEnumerable<MediaItem> items,int mode,Func<MediaItem,long> size,Func<MediaItem,DateTime> modified)
    {
        var pinned=items.OrderByDescending(i=>i.Pinned);
        return (mode switch{1=>pinned.ThenBy(i=>i.Created),2=>pinned.ThenBy(i=>i.Title,StringComparer.CurrentCultureIgnoreCase),3=>pinned.ThenByDescending(i=>i.Title,StringComparer.CurrentCultureIgnoreCase),4=>pinned.ThenByDescending(size),5=>pinned.ThenBy(size),6=>pinned.ThenByDescending(modified),_=>pinned.ThenByDescending(i=>i.Created)}).ThenBy(i=>i.Id,StringComparer.Ordinal);
    }
}
