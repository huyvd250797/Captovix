using System.Windows;
using System.Windows.Controls;
namespace Captovix;
public partial class MainWindow
{
    // Only the filesystem stage runs off the UI thread. The caller owns the metadata commit/rollback.
    private T RunTrashTransfer<T>(Window owner,string title,Func<CancellationToken,Action<long>,T> work)
    {
        using var cts=new CancellationTokenSource();T result=default!;Exception? error=null;bool done=false;long bytes=0;bool oldBusy=_busy;
        var w=new Window{Owner=owner,Title=title,Width=430,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false};
        var panel=new StackPanel{Margin=new Thickness(18)};w.Content=panel;var label=new TextBlock{Text="Kiểm tra nguồn, sao chép và xác minh SHA256…",TextWrapping=TextWrapping.Wrap};panel.Children.Add(label);panel.Children.Add(new ProgressBar{Height=6,IsIndeterminate=true,Margin=new Thickness(0,12,0,10)});var cancel=new Button{Content="Hủy",HorizontalAlignment=HorizontalAlignment.Right};panel.Children.Add(cancel);
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};timer.Tick+=(_,_)=>{if(!cts.IsCancellationRequested)label.Text=$"Đang sao chép / xác minh · {Interlocked.Read(ref bytes)/1048576d:0.0} MB đã sao chép";};
        cancel.Click+=(_,_)=>{cts.Cancel();cancel.IsEnabled=false;label.Text="Đang hủy an toàn và phục hồi giao dịch…";};w.Closing+=(_,e)=>{if(!done){e.Cancel=true;cts.Cancel();cancel.IsEnabled=false;label.Text="Đang hủy an toàn…";}};
        w.Loaded+=async(_,_)=>{timer.Start();try{result=await Task.Run(()=>work(cts.Token,n=>Interlocked.Add(ref bytes,n)));}catch(Exception ex){error=ex;}finally{timer.Stop();done=true;w.Close();}};
        SetBusy(true);try{w.ShowDialog();}finally{timer.Stop();SetBusy(oldBusy);}if(error!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();return result;
    }
}
