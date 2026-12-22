using System.ComponentModel;
using System.Diagnostics;
using System.Windows;

namespace MicMiniStatus;

public partial class App : Application
{
    const string InstallArgument = "--install-driver";
    Mutex? singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains(InstallArgument))
        {
            try { DriverInstaller.Install(); }
            catch (Exception error) { MessageBox.Show($"드라이버를 설치하지 못했습니다.\n{error.Message}", "Mic Mini 상태"); }
            Shutdown();
            return;
        }

        singleInstance = new Mutex(true, "MicMiniStatus", out bool first);
        if (!first)
        {
            Shutdown();
            return;
        }
        var widget = new WidgetWindow();
        widget.Show();
        new Thread(() => ReceiverMonitor.Run(status => Dispatcher.BeginInvoke(() => widget.Render(status)))) { IsBackground = true }.Start();
    }

    public static void InstallDriverElevated()
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, InstallArgument) { UseShellExecute = true, Verb = "runas" }); }
        catch (Win32Exception) { } // 사용자가 관리자 권한 요청을 취소함
    }
}
