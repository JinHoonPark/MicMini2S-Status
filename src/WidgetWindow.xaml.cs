using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MicMiniStatus;

/// <summary>주 모니터의 작업 표시줄 위에 겹쳐 띄우는 위젯. 좌우로 끌어 옮길 수 있다.</summary>
public partial class WidgetWindow : Window
{
    static readonly Color Good = Color.FromRgb(0xA3, 0xE6, 0x35), Low = Color.FromRgb(0xFB, 0xBF, 0x24),
        Critical = Color.FromRgb(0xF8, 0x71, 0x71), Idle = Color.FromRgb(0x8A, 0x97, 0xAB);
    static readonly string OffsetFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MicMiniStatus", "offset.txt");

    readonly WinEventProc foregroundChanged;
    IntPtr handle;
    /// <summary>알림 영역 왼쪽 끝에서 위젯 오른쪽 끝까지의 거리(물리 픽셀).</summary>
    int offset = 8;
    int? dragStart;

    public WidgetWindow()
    {
        InitializeComponent();
        foregroundChanged = (_, _, _, _, _, _, _) => Place();
        if (File.Exists(OffsetFile) && int.TryParse(File.ReadAllText(OffsetFile), out int saved)) offset = saved;
        Render(new Status(Link.NoReceiver, []));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        handle = new WindowInteropHelper(this).Handle;
        const int extendedStyle = -20, toolWindow = 0x80, noActivate = 0x08000000;
        SetWindowLongW(handle, extendedStyle, GetWindowLongW(handle, extendedStyle) | toolWindow | noActivate);

        // 작업 표시줄을 누르면 작업 표시줄이 위젯 위로 올라오므로 다시 맨 위로 올린다.
        const uint foregroundEvent = 3;
        SetWinEventHook(foregroundEvent, foregroundEvent, IntPtr.Zero, foregroundChanged, 0, 0, 0);
        new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => Place(), Dispatcher).Start();
        SizeChanged += (_, _) => Place();
        Place();
    }

    internal void Render(Status status)
    {
        InstallItem.Visibility = status.Link == Link.NoDriver ? Visibility.Visible : Visibility.Collapsed;
        Rows.Children.Clear();
        if (status.Transmitters.Count == 0)
        {
            (string text, string tip) = status.Link switch
            {
                Link.NoReceiver => ("수신기 없음", "DJI 수신기를 USB에 연결하세요."),
                Link.NoDriver => ("드라이버 필요", "오른쪽 버튼을 눌러 드라이버를 설치하세요."),
                Link.Failed => ("읽기 실패", $"수신기를 읽지 못했습니다. 2초마다 다시 시도합니다.\n{status.Error}"),
                _ => ("송신기 꺼짐", "수신기는 연결됐지만 켜진 송신기가 없습니다."),
            };
            Rows.Children.Add(Label(text, 12, Idle));
            Card.ToolTip = tip;
            SetIconColor(Idle);
            return;
        }

        bool single = status.Transmitters.Count == 1;
        foreach (var transmitter in status.Transmitters)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Label($"TX{transmitter.Unit}", single ? 12 : 10, Idle));
            var percent = Label($"{transmitter.Percent}%", single ? 23 : 14, ColorOf(transmitter));
            percent.FontWeight = FontWeights.Bold;
            percent.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(percent);
            if (transmitter.Charging)
            {
                var bolt = Label("\uE945", single ? 14 : 10, Low);
                bolt.FontFamily = new FontFamily("Segoe MDL2 Assets");
                bolt.Margin = new Thickness(5, 0, 0, 0);
                row.Children.Add(bolt);
            }
            Rows.Children.Add(row);
        }
        Card.ToolTip = string.Join("\n\n", status.Transmitters.Select(Describe));
        SetIconColor(ColorOf(status.Transmitters.MaxBy(t => t.Gauge)!));
    }

    static string Describe(Transmitter t) =>
        $"송신기 {t.Unit} — 배터리 약 {t.Percent}% (7단계 중 {8 - t.Gauge}){(t.Charging ? ", 충전 중" : "")}\n" +
        $"노이즈 캔슬링 {(t.NoiseCancelling ? "켜짐" : "꺼짐")} · 로우컷 {(t.LowCut ? "켜짐" : "꺼짐")}";

    static Color ColorOf(Transmitter t) => t.Percent >= 40 ? Good : t.Percent >= 20 ? Low : Critical;

    static TextBlock Label(string text, double size, Color color) => new()
    {
        Text = text, FontSize = size, Foreground = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
        LineHeight = size * 1.15, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
    };

    void SetIconColor(Color color)
    {
        Photo.Opacity = color == Idle ? 0.45 : 1;
        Glow.Color = Color.FromArgb(0xB0, color.R, color.G, color.B);
    }

    void Place()
    {
        IntPtr taskbar = FindWindowW("Shell_TrayWnd", null);
        IntPtr tray = FindWindowExW(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        // 탐색기가 다시 시작되는 동안에는 작업 표시줄이 없다.
        if (!GetWindowRect(taskbar, out Rect bar) || !GetWindowRect(tray, out Rect notify)) return;

        Visibility wanted = IsFullScreenAppOn(taskbar) ? Visibility.Hidden : Visibility.Visible;
        if (Visibility != wanted) Visibility = wanted;

        double scale = GetDpiForWindow(taskbar) / 96.0;
        Height = (bar.Bottom - bar.Top) / scale;
        int width = (int)Math.Ceiling(ActualWidth * scale);
        int x = Math.Clamp(notify.Left - offset - width, bar.Left, Math.Max(bar.Left, bar.Right - width));
        const uint noSize = 1, noActivate = 0x10;
        SetWindowPos(handle, new IntPtr(-1), x, bar.Top, 0, 0, noSize | noActivate);
    }

    static bool IsFullScreenAppOn(IntPtr taskbar)
    {
        IntPtr foreground = GetForegroundWindow();
        var name = new StringBuilder(64);
        GetClassNameW(foreground, name, name.Capacity);
        // CoreWindow는 화면 캡처 도구나 시작 메뉴 같은 시스템 화면이다.
        if (name.ToString() is "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow" || !GetWindowRect(foreground, out Rect window)) return false;
        const uint nearest = 2;
        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfoW(MonitorFromWindow(taskbar, nearest), ref monitor);
        Rect screen = monitor.Screen;
        return window.Left <= screen.Left && window.Top <= screen.Top && window.Right >= screen.Right && window.Bottom >= screen.Bottom;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        GetCursorPos(out Point cursor);
        dragStart = cursor.X + offset;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragStart is not { } start) return;
        GetCursorPos(out Point cursor);
        offset = start - cursor.X;
        Place();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (dragStart == null) return;
        dragStart = null;
        ReleaseMouseCapture();
        Directory.CreateDirectory(Path.GetDirectoryName(OffsetFile)!);
        File.WriteAllText(OffsetFile, offset.ToString());
    }

    // 활성화되지 않는 창이므로, 메뉴 바깥을 눌렀을 때 메뉴가 닫히도록 직접 앞으로 가져온다.
    protected override void OnContextMenuOpening(ContextMenuEventArgs e) => SetForegroundWindow(handle);

    void OnInstall(object sender, RoutedEventArgs e) => App.InstallDriverElevated();

    void OnExit(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    delegate void WinEventProc(IntPtr hook, uint type, IntPtr window, int objectId, int childId, uint thread, uint time);
    struct Rect { public int Left, Top, Right, Bottom; }
    struct Point { public int X, Y; }
    struct MonitorInfo { public int Size; public Rect Screen, Work; public int Flags; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowW(string name, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string name, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr window, StringBuilder name, int length);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr window, int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr window, int index, int value);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);
}
