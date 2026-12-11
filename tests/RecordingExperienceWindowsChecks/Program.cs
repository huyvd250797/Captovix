using Captovix;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.IO;
internal static class Program
{
    static void Check(bool ok,string title){if(!ok)throw new Exception(title);Console.WriteLine("PASS: "+title);}
    static IEnumerable<DependencyObject> Desc(DependencyObject root){for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var child=VisualTreeHelper.GetChild(root,i);yield return child;foreach(var next in Desc(child))yield return next;}}
    [STAThread] static int Main(){try{
        var app=new App();app.InitializeComponent();Directory.CreateDirectory(App.DataRoot);
        var store=new MediaStore();var now=DateTimeOffset.Now;var day=new DateTimeOffset(now.Year,now.Month,15,12,0,0,now.Offset);
        for(int i=0;i<60;i++)store.Items.Add(new MediaItem{Title="Fixture "+i,FilePath=Path.Combine(App.DataRoot,"fixture-"+i+".png"),Created=day.AddDays(i<49?0:i<55?-1:-2).AddSeconds(-i),Width=1920,Height=1080});
        var type=typeof(MediaStore).Assembly.GetType("Captovix.SmartLibraryWindow",true)!;
        var window=(Window)Activator.CreateInstance(type,new object[]{store,(Func<MediaItem[],bool>)(_=>false),(Action<MediaItem[]>)(_=>{}),(Func<MediaItem[],Task<bool>>)(_=>Task.FromResult(false)),true})!;
        window.Width=1100;window.Height=760;window.Show();window.UpdateLayout();
        var list=(ListBox)type.GetField("_list",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
        Button button(string label)=>Desc(window).OfType<Button>().First(b=>b.Content is string text&&text.Contains(label));
        button("Bộ lọc").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
        var fields=new[]{"_ocrMode","_type","_period","_sort","_source","_collection","_size","_format","_tag"}.Select(n=>(Control)type.GetField(n,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!).ToArray();
        Check(fields.All(f=>f.Height==36&&f.MinHeight==36),"Library filter controls share 36 DIP height");
        Check(fields.All(f=>f.ActualHeight>0&&Math.Abs(f.ActualHeight-36)<2),"Visible library controls measure uniformly");
        button("Thu gọn tất cả").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
        var collapsed=Desc(list).OfType<Expander>().ToArray();Check(collapsed.Length==3&&collapsed.All(e=>!e.IsExpanded),"Collapse all includes dates beyond the first page");
        Check(!button("Thu gọn tất cả").IsEnabled&&button("Mở rộng tất cả").IsEnabled,"Bulk buttons reflect collapsed state");
        button("Mở rộng tất cả").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));window.UpdateLayout();
        Check(Desc(list).OfType<Expander>().Any()&&Desc(list).OfType<Expander>().All(e=>e.IsExpanded),"Expand all restores visible groups");
        var append=type.GetMethod("AppendPage",BindingFlags.Instance|BindingFlags.NonPublic)!;append.Invoke(window,null);window.UpdateLayout();Check(Desc(list).OfType<Expander>().All(e=>e.IsExpanded),"Newly loaded groups inherit expanded state");
        var controlType=typeof(MediaStore).Assembly.GetType("Captovix.ProfessionalControls",true)!;var icon=new Button();controlType.GetMethod("IconOnly",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{icon,false});Check(icon.BorderThickness==new Thickness(0)&&icon.Background==Brushes.Transparent&&icon.Height==36,"Seek icon has no frame or background");
        window.Close();Console.WriteLine("Recording Experience UI checks passed.");return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
