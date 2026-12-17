using Captovix;
using System.IO;
using System.Text.Json;
using System.Diagnostics;
internal static class Program
{
    [STAThread] static int Main(){try{
        int n=0;void Check(bool condition,string name){if(!condition)throw new Exception(name);n++;Console.WriteLine("PASS: "+name);}
        Check(App.DataRoot.StartsWith(Path.Combine(Path.GetTempPath(),"Captovix-TestSandbox"),StringComparison.OrdinalIgnoreCase),"Library tests never use production data");
        var old=new MediaItem{Title="Báo lỗi Đăng nhập",FilePath=Path.Combine(App.DataRoot,"legacy.png"),Created=DateTimeOffset.Now.AddDays(-90),Collection="Công việc",Tags=["Tập huấn"],Notes="Hướng dẫn"};
        var items=Enumerable.Range(0,10000).Select(i=>new MediaItem{Title="Capture "+i,FilePath=Path.Combine(App.DataRoot,i+".png"),Created=DateTimeOffset.Now.AddMinutes(-i)}).Append(old).ToArray();
        Check(!items.OrderByDescending(i=>i.Created).Take(30).Contains(old),"Fixture outside recent list");
        var sw=Stopwatch.StartNew();var result=items.Where(i=>SmartLibraryQuery.MatchesText(i,"bao loi dang nhap")).ToArray();sw.Stop();
        Check(result.Length==1&&ReferenceEquals(result[0],old),"Whole library accent-insensitive multi-token search");Console.WriteLine($"Search {items.Length} metadata items: {sw.ElapsedMilliseconds} ms (informational only)");
        Check(SmartLibraryQuery.MatchesText(old,"TẬP HUẤN huong dan legacy.png"),"Case, tag, notes, filename search");
        old.ExtraCollections=["Dự án", "Công việc"];Check(SmartLibraryQuery.Collections(old).Count()==2&&SmartLibraryQuery.MatchesText(old,"du an"),"Multiple logical collections, legacy primary retained");
        old.Pinned=true;Check(SmartLibraryQuery.Sort(items,0,_=>0,_=>DateTime.MinValue).First()==old,"Pinned first even if oldest");
        Check(SmartLibraryQuery.IsProtected(old,false),"Pinned protected even when favorite policy disabled");old.Protected=true;old.Pinned=false;Check(SmartLibraryQuery.IsProtected(old,false),"Unpin leaves manual protection");old.Protected=false;old.Favorite=true;Check(!SmartLibraryQuery.IsProtected(old,false)&&SmartLibraryQuery.IsProtected(old,true),"Favorite respects existing policy");
        var legacy=JsonSerializer.Deserialize<MediaItem>("{\"Title\":\"Old\",\"Collection\":\"Archive\"}")!;Check(!legacy.Pinned&&legacy.ExtraCollections.Length==0&&SmartLibraryQuery.Collections(legacy).Single()=="Archive","Legacy JSON remains readable");
        Directory.CreateDirectory(App.DataRoot);File.WriteAllText(old.FilePath,"fixture");var store=new MediaStore();old.Pinned=true;old.Notes="Ghi chú";store.Items.Add(old);store.Save();var restored=new MediaStore().Items.Single();Check(restored.Id==old.Id&&restored.Pinned&&restored.Notes==old.Notes&&restored.ExtraCollections.SequenceEqual(old.ExtraCollections)&&restored.FilePath==old.FilePath,"Save/reload preserves identity, metadata and source path");
        var order=Enumerable.Range(1,4).Select(n=>new MediaItem{Title=n.ToString(),Created=DateTimeOffset.Now.AddMinutes(-n)}).ToArray();
        Check(LibraryWorkspaceOrder.Display(order).SequenceEqual(order),"Newest first before custom order");
        Check(LibraryWorkspaceOrder.CopyOrder(order,new[]{order[1],order[3],order[0],order[2]}).SequenceEqual(order.Reverse()),"Batch copy follows reversed visual order, not click order");
        var moved=LibraryWorkspaceOrder.Move(order,new[]{order[2].Id,order[3].Id},order[0].Id,false);
        Check(moved.SequenceEqual(new[]{order[2],order[3],order[0],order[1]}),"Move selection as a stable block");
        for(int index=0;index<moved.Length;index++)moved[index].WorkspaceOrder=index;
        Check(LibraryWorkspaceOrder.Display(order).SequenceEqual(moved),"Custom order independent of capture date");
        Check(LibraryWorkspaceOrder.CopyOrder(moved,new[]{order[0],order[3]}).SequenceEqual(new[]{order[0],order[3]}),"Subset copy after move");
        var newItem=new MediaItem{Title="New",Created=DateTimeOffset.Now};Check(LibraryWorkspaceOrder.Display(order.Append(newItem)).First()==newItem,"New unranked capture above custom ordering");
        var roundtrip=JsonSerializer.Deserialize<MediaItem[]>(JsonSerializer.Serialize(order))!;
        Check(LibraryWorkspaceOrder.Display(roundtrip).Select(i=>i.Id).SequenceEqual(moved.Select(i=>i.Id)),"JSON reload preserves workspace ordering");
        Check(LibraryWorkspaceOrder.Move(order,new[]{order[0].Id},order[0].Id,true).SequenceEqual(moved),"Drop onto own selection is a no-op");
        old.WorkspaceOrder=17;store.Save();restored=new MediaStore().Items.Single();Check(restored.WorkspaceOrder==17,"Metadata roundtrip retains rank");
        File.WriteAllText(store.Metadata,"broken JSON");restored=new MediaStore().Items.Single();Check(restored.Pinned&&restored.WorkspaceOrder==17&&restored.ExtraCollections.SequenceEqual(old.ExtraCollections),"Metadata recovery preserves new library fields");
        Console.WriteLine($"{n} Smart Library checks passed.");return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
