using Captovix;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
internal static class Program
{
    static void Check(bool value,string name){if(!value)throw new Exception(name);Console.WriteLine("PASS: "+name);}
    [STAThread] static int Main(){try{
        var hits=SmartPrivacy.Detect([new(new(8,8,35,10),"Email: a@example.test"),new(new(8,35,40,10),"Mã: 079203000123"),new(new(4,55,30,10),"Ordinary text")],100,80);
        Check(hits.Length==2&&hits.All(c=>c.Bounds.X>=0&&c.Bounds.Right<=100),"Privacy candidates bounded, ordinary text unchanged");
        var shifted=SmartPrivacy.Detect([new(new(0,0,12,8),"Password demo")],100,80,30,40);Check(shifted.Single().Bounds.X==26&&shifted[0].Bounds.Y==36,"Region OCR coordinates map to full snapshot");
        var white=Enumerable.Repeat((byte)255,100*80*4).ToArray();var bitmap=BitmapSource.Create(100,80,96,96,PixelFormats.Bgra32,null,white,400);bitmap.Freeze();var masked=SmartPrivacy.Mask(bitmap,hits);var pixels=ImageTransfer.Bgra(masked);int at=(12*100+12)*4;Check(pixels[at]==0&&pixels[at+1]==0&&pixels[at+2]==0&&pixels[at+3]==255,"Opaque redaction at detected line");Check(ImageTransfer.Bgra(bitmap).SequenceEqual(white),"Original pixels unchanged");Check(pixels[(75*100+95)*4]==255,"Unselected area unchanged");
        var tsv=OcrTable.ToTsv([new(new(0,0,20,10),"ID"),new(new(100,0,25,10),"Name"),new(new(0,30,20,10),"01"),new(new(100,30,30,10),"Alice")]);Check(tsv=="ID\tName\n01\tAlice","Regular table row / column reconstruction");Check(OcrTable.SafeTsv("=1+1\tNormal")=="'=1+1\tNormal","Spreadsheet formula guarded");
        // Instantiate the production library, measure its actual WPF containers at desktop width.
        var app=new App();app.InitializeComponent();Directory.CreateDirectory(App.DataRoot);var store=new MediaStore();var current=DateTimeOffset.Now;var now=new DateTimeOffset(current.Year,current.Month,15,12,0,0,current.Offset);for(int j=0;j<6;j++){var path=Path.Combine(App.DataRoot,$"fixture-{j}.png");ImageTransfer.Save(bitmap,path);store.Items.Add(new(){FilePath=path,Title="Fixture "+j,Created=now.AddDays(j<3?0:-1).AddSeconds(-j),Width=100,Height=80});}
        // If the first day of a month, set all fixtures to two dates in the same prior month.
        if(store.Items.Select(i=>i.Created.LocalDateTime.Month).Distinct().Count()>1){var d=new DateTimeOffset(now.Year,now.Month,1,12,0,0,now.Offset).AddDays(-2);for(int j=0;j<6;j++)store.Items[j].Created=d.AddDays(j<3?0:-1).AddSeconds(-j);}
        var type=typeof(MediaStore).Assembly.GetType("Captovix.SmartLibraryWindow",true)!;var window=(Window)Activator.CreateInstance(type,new object[]{store,(Func<MediaItem[],bool>)(_=>false),(Action<MediaItem[]>)(_=>{}),(Func<MediaItem[],Task<bool>>)(_=>Task.FromResult(false)),true})!;
        window.Width=1100;window.Height=680;window.Show();window.UpdateLayout();
        var list=(ListBox)type.GetField("_list",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;list.UpdateLayout();
        IEnumerable<DependencyObject> Desc(DependencyObject root){for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var c=VisualTreeHelper.GetChild(root,i);yield return c;foreach(var child in Desc(c))yield return child;}}
        var tiles=Desc(list).OfType<ListBoxItem>().Where(x=>x.DataContext is MediaItem).ToArray();Check(tiles.Length>=6,"Grouped WPF library realizes both days");
        var groups=tiles.GroupBy(x=>((MediaItem)x.DataContext).Created.LocalDateTime.Date).OrderByDescending(g=>g.Key).ToArray();var first=groups[0].Select(t=>t.TranslatePoint(new Point(),list)).ToArray();var second=groups[1].Select(t=>t.TranslatePoint(new Point(),list)).ToArray();Check(first.Length==3&&Math.Abs(first[0].Y-first[1].Y)<2&&Math.Abs(first[0].X-first[1].X)>20,"Same date tiles wrap horizontally");Check(second.Min(t=>t.Y)>first.Max(t=>t.Y)+30,"Next date group placed below first");Check(tiles.All(t=>Math.Abs(t.ActualWidth-tiles[0].ActualWidth)<2&&Math.Abs(t.ActualHeight-tiles[0].ActualHeight)<2),"Uniform card dimensions");window.Close();Console.WriteLine("OCR / Privacy / Library candidate checks passed.");return 0;
    }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}}
}
