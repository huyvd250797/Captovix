using Captovix;
using System.IO;
using System.Text.Json;
internal static class Program
{
 [STAThread] static int Main(){try{
  int n=0;void Check(bool pass,string label){if(!pass)throw new Exception(label);Console.WriteLine("PASS: "+label);n++;}
  void Reject(Action a,string label){bool refused=false;try{a();}catch(Exception ex) when(ex is IOException or InvalidDataException){refused=true;}Check(refused,label);}
  string root=App.DataRoot;Check(root.StartsWith(Path.Combine(Path.GetTempPath(),"Captovix-TestSandbox"),StringComparison.OrdinalIgnoreCase),"Isolated test root");
  var store=new MediaStore();string file=Path.Combine(store.Root,"source.mp4"),other=Path.Combine(store.Root,"second.mp4");File.WriteAllText(file,"same fixture");File.WriteAllText(other,"same fixture");File.WriteAllText(file+".mic.wav","audio");
  var item=new MediaItem{Title="Saved video",FilePath=file,IsVideo=true,Pinned=true,Protected=true};var second=new MediaItem{Title="Duplicate",FilePath=other,IsVideo=true};store.Items.Add(item);store.Items.Add(second);store.Save();
  var rows=SafeStorage.Scan(store.Items,root,true);Check(rows.Count(r=>r.Kind=="Trùng byte")==2&&File.Exists(file)&&File.Exists(other),"Exact duplicate reporting is non-destructive");
  var receipt=MediaTrash.Stage(root,JsonSerializer.Serialize(new[]{second}),new[]{other});store.Items.Remove(second);store.Save();MediaTrash.CommitDelete(receipt);store=new MediaStore();Check(SafeStorage.Trash(root).Rows.Single().Items.Single().Id==second.Id,"Committed trash visible after reopening store");
  File.WriteAllText(other,"collision");Reject(()=>SafeStorage.Restore(store,receipt.Folder),"Restore refuses collision");Check(File.ReadAllText(other)=="collision"&&File.Exists(receipt.Entries[0].Stored),"Collision does not overwrite either copy");File.Delete(other);
  Check(SafeStorage.Restore(store,receipt.Folder)==1&&File.ReadAllText(other)=="same fixture"&&store.Items.Any(i=>i.Id==second.Id)&&SafeStorage.Trash(root).Rows.Length==0,"Restore commits media and metadata");
  string projects=Path.Combine(root,"VideoProjects");Directory.CreateDirectory(projects);string project=Path.Combine(projects,item.Id+".cvxvideo");File.WriteAllText(project,JsonSerializer.Serialize(new{Version=1,SourcePath=file,SourceDuration=TimeSpan.FromSeconds(10),Clips=new[]{new{Start=TimeSpan.Zero,End=TimeSpan.FromSeconds(10)}},Position=TimeSpan.Zero,SelectedClip=0}));
  string parent=Path.Combine(Path.GetDirectoryName(root)!,"SafeStorage-fixture-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(parent);
  try{
   string backup=StorageSnapshot.Create(root,parent);var manifest=StorageSnapshot.Verify(backup);Check(manifest.Files.Any(f=>f.Original==file+".mic.wav")&&manifest.Files.Any(f=>f.Original==project)&&manifest.Files.All(f=>!f.Relative.Contains("licensing")),"Backup includes video project and audio sidecar, excludes credentials");
   string recovered=StorageSnapshot.RecoverToFolder(backup,parent);var items=JsonSerializer.Deserialize<MediaItem[]>(File.ReadAllText(Path.Combine(recovered,"library.json")))!;var moved=items.Single(i=>i.Id==item.Id);Check(moved.Pinned&&moved.Protected&&moved.FilePath.StartsWith(recovered,StringComparison.OrdinalIgnoreCase)&&File.ReadAllText(moved.FilePath)=="same fixture"&&File.Exists(moved.FilePath+".mic.wav"),"Recovery preserves identity, protection, media and audio layout");
   using(var json=JsonDocument.Parse(File.ReadAllText(Path.Combine(recovered,"VideoProjects",Path.GetFileName(project)))))Check(json.RootElement.GetProperty("SourcePath").GetString()==moved.FilePath,"Project source remapped to recovered media");Check(File.Exists(file)&&File.Exists(project)&&File.Exists(store.Metadata),"Original library left untouched");
   string payload=Path.Combine(backup,manifest.Files.Single(f=>f.Original==file).Relative);File.AppendAllText(payload,"tampered");Reject(()=>StorageSnapshot.Verify(backup),"Checksum refuses modified payload");Reject(()=>StorageSnapshot.RecoverToFolder(backup,parent),"Corrupt backup cannot restore");
   string missing=Path.Combine(store.Root,"missing.mp4");store.Items.Add(new(){Title="Missing",FilePath=missing,IsVideo=true});store.Save();Check(SafeStorage.Scan(store.Items,root,false).Any(i=>i.Path==missing),"Integrity scan detects missing media");Reject(()=>StorageSnapshot.Create(root,parent),"Missing source prevents incomplete backup publication");Check(!Directory.GetDirectories(parent,"*.partial").Any(),"Failed backup leaves no published partial folder");
  }finally{Directory.Delete(parent,true);}
  Console.WriteLine($"{n} safe storage checks passed. Sandbox: {root}");return 0;
 }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
