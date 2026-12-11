using System.IO;
using System.Windows;
using System.Threading;

namespace Captovix;
public partial class App : Application
{
    private Mutex? _singleInstance;
    private readonly ExceptionDialogGate _errorDialogs=new();
    internal Exception? StartupFailure { get; private set; }
    private bool _startupHealthy;
    private StartupSplash? _splash;

    internal void ConfirmStartup()
    {
        if (_startupHealthy || StartupFailure != null) return;
        _startupHealthy = true;
        CloseStartupSplash();
        ReleaseRecoveryState.Healthy(DataRoot, VersionInfo.Current);
        try { StartupHealthSignal.Signal(); }
        catch (Exception error) { Log(error); }
    }

    public static bool StartedAutomatically {get;set;}
    protected override void OnStartup(StartupEventArgs e)
    {
        bool first;
        using (var gate = new Mutex(false, IsTestProcess?StartupHealthSignal.RepairGate+".Test."+Environment.ProcessId:StartupHealthSignal.RepairGate))
        {
            bool mayStart;
            try { mayStart = gate.WaitOne(0); }
            catch (AbandonedMutexException) { mayStart = true; }
            if (!mayStart) { Shutdown(1); return; }
            try { _singleInstance = new Mutex(true, IsTestProcess?StartupHealthSignal.AppMutex+".Test."+Environment.ProcessId:StartupHealthSignal.AppMutex, out first); }
            finally { gate.ReleaseMutex(); }
        }
        if (!first) { CaptureTray.RestoreExisting(); Shutdown(); return; }
        DispatcherUnhandledException += (_, a) => {
            // Mark handled before entering MessageBox's nested dispatcher.
            a.Handled=true;
            if (!_startupHealthy)
            {
                if (StartupFailure == null)
                {
                    StartupFailure = a.Exception;
                    Dispatcher.BeginInvoke(() => Shutdown(1));
                }
                return;
            }
            _errorDialogs.Report(()=>{Log(a.Exception);AppDialog.Show("Có lỗi: " + a.Exception.Message + "\nBáo cáo lỗi được lưu trong thư mục dữ liệu của app.", "Captovix");});
        };
        AppScrolling.Initialize();Dispatcher.BeginInvoke(()=>{AppearanceManager.SaveShortcutBrand();BrandShortcuts.Repair();},System.Windows.Threading.DispatcherPriority.ApplicationIdle);WindowTheme.Initialize();AppearanceManager.Initialize();
        base.OnStartup(e);
        if(StartupHealthSignal.Probe==null){
            _splash=new StartupSplash();
            _splash.Show();
        }
        Dispatcher.BeginInvoke(() => {
            var main=new MainWindow();
            MainWindow=main;
            ShutdownMode=ShutdownMode.OnMainWindowClose;
            main.Show();
        },System.Windows.Threading.DispatcherPriority.Background);
    }
    internal void CloseStartupSplash()
    {
        _splash?.Close();
        _splash=null;
    }

    internal static bool IsTestProcess=>System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name?.EndsWith("Checks",StringComparison.Ordinal)==true;
    private static readonly string TestRoot=Path.Combine(Path.GetTempPath(),"Captovix-TestSandbox",Guid.NewGuid().ToString("N"));
    public static string DataRoot => IsTestProcess?TestRoot:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HuyVo", "Captovix");
    private static readonly object LogGate=new();
    public static void Log(Exception e) { try { lock(LogGate){Directory.CreateDirectory(DataRoot);var path=Path.Combine(DataRoot,"errors.log");if(File.Exists(path)&&new FileInfo(path).Length>2*1024*1024){for(int i=3;i>=2;i--)if(File.Exists(path+"."+(i-1)))File.Move(path+"."+(i-1),path+"."+i,true);File.Move(path,path+".1",true);}File.AppendAllText(path,$"{DateTimeOffset.Now:O} {e}\n");} } catch { } }
    protected override void OnExit(ExitEventArgs e) { if(_startupHealthy)PerformanceTimings.WriteReport();StaImageWorker.Stop();AppearanceManager.Stop(); _singleInstance?.Dispose(); base.OnExit(e); }
}
