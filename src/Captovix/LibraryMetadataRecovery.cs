using System.IO;
using System.Text.Json;
namespace Captovix;
internal static class LibraryMetadataRecovery
{
    internal static List<MediaItem> Read(string path)
    {
        return Parse(File.ReadAllText(path));
    }
    internal static List<MediaItem> Parse(string text)
    {
        var items=JsonSerializer.Deserialize<List<MediaItem>>(text)??throw new InvalidDataException("Empty library metadata.");
        if(items.Any(i=>i==null||string.IsNullOrWhiteSpace(i.Id)||string.IsNullOrWhiteSpace(i.FilePath)||!Path.IsPathFullyQualified(i.FilePath))||items.Select(i=>i.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=items.Count)throw new InvalidDataException("Invalid library identity or path.");
        return items;
    }
    internal static IEnumerable<string> Backups(string path)=>Enumerable.Range(1,3).Select(i=>path+".bak."+i);
    internal static void Rotate(string path)
    {
        // Only known-good revisions are copied; never overwrite a good backup with broken JSON.
        var backups=Backups(path).ToArray();
        for(int i=backups.Length-1;i>0;i--)if(File.Exists(backups[i-1]))try{Read(backups[i-1]);MediaStore.AtomicWrite(backups[i],File.ReadAllText(backups[i-1]));}catch(Exception ex){App.Log(ex);}
        if(File.Exists(path)){Read(path);MediaStore.AtomicWrite(backups[0],File.ReadAllText(path));}
    }
    internal static List<MediaItem> Load(string path,out bool recovered,out bool degraded)
    {
        recovered=false;degraded=false;bool exists=File.Exists(path);var backups=Backups(path).ToArray();
        if(exists)try{return Read(path);}catch(Exception ex){App.Log(ex);File.Copy(path,path+".corrupt-"+Guid.NewGuid().ToString("N"),false);}
        foreach(var backup in backups)if(File.Exists(backup))try{var items=Read(backup);degraded=backup!=backups[0]||File.Exists(path+".backup-stale");if(degraded)MediaStore.AtomicWrite(path+".review-required","Older or potentially stale metadata; review required.");MediaStore.AtomicWrite(path,File.ReadAllText(backup));recovered=true;return items;}catch(Exception ex){App.Log(ex);}
        degraded=exists||backups.Any(File.Exists);return [];
    }
}
