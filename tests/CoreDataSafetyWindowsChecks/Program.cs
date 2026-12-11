using Captovix;
using System.IO;
using System.Reflection;
using System.Text.Json;
internal static class Program
{
 [STAThread] static int Main(){try{
  int n=0;void Check(bool b,string label){if(!b)throw new Exception(label);Console.WriteLine("PASS: "+label);n++;}
  var root=App.DataRoot;Check(root.StartsWith(Path.Combine(Path.GetTempPath(),"Captovix-TestSandbox"),StringComparison.OrdinalIgnoreCase),"Production library not used by WPF test");Directory.CreateDirectory(root);
  var store=new MediaStore();var file=Path.Combine(root,"fixture.mp4");File.WriteAllText(file,"video fixture");var item=new MediaItem{Id=Guid.NewGuid().ToString("N"),Title="Keep title",FilePath=file,IsVideo=true,Favorite=true,Protected=true,Tags=["important"]};store.Items.Add(item);store.Save();
  item.Title="Latest title";store.Save();Check(File.Exists(store.Metadata+".bak.1")&&File.Exists(store.Metadata+".bak.2"),"Valid revisions retained");File.WriteAllText(store.Metadata,"broken");store=new MediaStore();Check(store.Items.Single().Id==item.Id&&store.Items.Single().Title=="Latest title"&&store.Items.Single().Protected&&store.Items.Single().Favorite,"Metadata recovery preserves latest identity, labels and protection");
  item=store.Items.Single();var receipt=MediaTrash.Stage(root,JsonSerializer.Serialize(new[]{item}),new[]{file});Check(MediaTrash.IsPending(receipt)&&!File.Exists(file),"Delete journal durable before metadata commit");store.Items.Clear();store.Save();store=new MediaStore();Check(File.ReadAllText(file)=="video fixture"&&store.Items.Single().Id==item.Id&&!MediaTrash.IsPending(receipt),"Interrupted delete rolls back files and metadata");
  receipt=MediaTrash.Stage(root,JsonSerializer.Serialize(new[]{item}),new[]{file});store.Items.Clear();store.Save();MediaTrash.CommitDelete(receipt);store=new MediaStore();Check(store.Items.Count==0&&!File.Exists(file)&&File.Exists(receipt.Entries[0].Stored),"Committed delete is not rolled back on restart");
  MediaTrash.StageRestore(receipt);store.Items.Add(item);store.Save();store=new MediaStore();Check(store.Items.Count==0&&!File.Exists(file)&&File.Exists(receipt.Entries[0].Stored),"Interrupted restore rolls back files and metadata");
  MediaTrash.StageRestore(receipt);store.Items.Add(item);store.Save();MediaTrash.CommitRestore(receipt);store=new MediaStore();Check(store.Items.Single().Id==item.Id&&File.Exists(file),"Committed restore persists across restart");
  var projects=Path.Combine(root,"VideoProjects");Directory.CreateDirectory(projects);string projectId=Guid.NewGuid().ToString("N"),project=Path.Combine(projects,projectId+".cvxvideo");
  File.WriteAllText(project,JsonSerializer.Serialize(new {Version=1,SourcePath=file,SourceDuration=TimeSpan.FromSeconds(10),Clips=new[]{new {Start=TimeSpan.Zero,End=TimeSpan.FromSeconds(10)}},Position=TimeSpan.Zero,SelectedClip=0}));
  var protector=typeof(App).Assembly.GetType("Captovix.VideoSourceProtection")!.GetMethod("Referenced",BindingFlags.Static|BindingFlags.NonPublic)!;
  HashSet<string> References(params string[] excluded)=>(HashSet<string>)protector.Invoke(null,[root,excluded])!;
  Check(References().Contains(file)&&!References(projectId).Contains(file),"Referenced source protected; explicitly removed project excluded");File.Move(project,project+".bak");Check(References().Contains(file),"Backup-only video project protects source");File.WriteAllText(project+".bak","corrupt");bool refused=false;try{References();}catch(TargetInvocationException){refused=true;}Check(refused,"Unreadable project blocks dependency scan rather than allowing deletion");
  File.WriteAllText(store.Metadata,"invalid main");File.WriteAllText(store.Metadata+".bak.1","invalid latest");var degradedStore=new MediaStore();Check(!degradedStore.DestructiveChangesAllowed&&File.Exists(store.Metadata+".review-required"),"Older backup requires review before mutation");bool blocked=false;try{degradedStore.Save();}catch(IOException){blocked=true;}Check(blocked,"Degraded metadata cannot be overwritten");
  Console.WriteLine($"{n} data safety checks passed. Sandbox: {root}");return 0;
 }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
