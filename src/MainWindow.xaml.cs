using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeepIsland.Plugins;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics;
using Windows.UI;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using WinRT.Interop;
using Path = System.IO.Path;
using VirtualKey = Windows.System.VirtualKey;

namespace DeepIsland
{
    public sealed partial class MainWindow : Window
    {
        private const double CollapsedWidth = 250;
        private const double CollapsedHeight = 44;
        private const double CollapsedRadius = 22;
        private const double ExpandedWidth = 400;
        private const double ExpandedHeight = 310;
        private const double ExpandedRadius = 28;
        private const double CmdWidth = 460;
        private const double CmdHeight = 400;
        private const double CmdRadius = 28;
        private const double NotifWidth = 380;
        private const double NotifHeight = 132;
        private const double NotifRadius = 26;
        private const double NotifDismissDelayMs = 5200;
        private const double NotifHoverDismissDelayMs = 1200;
        private const double PluginRowHeight = 18;
        private const double PluginRowDetailHeight = 32;
        private const double PluginRowSpacing = 4;
        private const double PluginSectionSpacing = 8;
        private const double PluginSectionPadding = 16;
        private const double TopOffsetDip = 8;
        private const double AnimationDurationMs = 420;
        private const double RecentAppBadgeSize = 26;
        private const double RecentAppBadgeGap = 8;
        private const double RecentAppBadgeLeft = (CollapsedWidth / 2) + RecentAppBadgeGap;
        private const double RecentAppWindowHalfWidth = RecentAppBadgeLeft + RecentAppBadgeSize + 1;
        private const int RecentAppPollMs = 400;
        private const int CpuHistoryCapacity = 60;
        private const int MiniHistoryCapacity = 20;
        private const int CmdOutputLimit = 20000;
        private const int CmdTimeoutSeconds = 15;
        private const uint CpOem = 1;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_BORDER = 0x00800000;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_DLGFRAME = 0x00400000;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_SYSMENU = 0x00080000;
        private const int WS_MINIMIZEBOX = 0x00020000;
        private const int WS_MAXIMIZEBOX = 0x00010000;
        private const int WS_POPUP = unchecked((int)0x80000000);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private static readonly IntPtr HWND_TOPMOST = new(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new(-2);
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWCP_DONOTROUND = 1;
        private const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
        private const int RGN_OR = 2;
        private const int SW_RESTORE = 9;

        private const uint PDH_FMT_DOUBLE = 0x00000200;
        private const uint PDH_FMT_NOCAP100 = 0x00008000;
        private const uint PDH_MORE_DATA = 0x800007D2;
        private const uint PDH_CSTATUS_VALID_DATA = 0x00000000;
        private const uint PDH_CSTATUS_NEW_DATA = 0x00000001;

        private readonly IntPtr _hwnd;
        private readonly AppWindow _appWindow;
        private readonly OverlappedPresenter? _presenter;
        private readonly double _scale;
        private int _windowCenterX;
        private int _windowTopY;
        private int _currentWindowWidth;
        private int _currentWindowHeight;

        private bool _hasCpuSample;
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private double _cpuUsage = -1;
        private readonly List<double> _cpuHistory = new();
        private double _ramUsage = -1;
        private double _ramUsedGb;
        private double _ramTotalGb;
        private double _gpuUsage = -1;
        private readonly List<double> _gpuHistory = new();
        private double _diskReadBytesPerSec;
        private double _diskWriteBytesPerSec;
        private IntPtr _pdhQuery;
        private IntPtr _gpuCounter;
        private IntPtr _diskReadCounter;
        private IntPtr _diskWriteCounter;
        private readonly SolidColorBrush _cpuLowBrush = new(Color.FromArgb(255, 50, 215, 75));
        private readonly SolidColorBrush _cpuMidBrush = new(Color.FromArgb(255, 255, 214, 10));
        private readonly SolidColorBrush _cpuHighBrush = new(Color.FromArgb(255, 255, 69, 58));

        private readonly DispatcherQueueTimer _clockTimer;
        private readonly DispatcherQueueTimer _hoverTimer;
        private readonly DispatcherQueueTimer _collapseTimer;
        private readonly DispatcherQueueTimer _notifDismissTimer;

        private DispatcherQueueTimer? _animationTimer;
        private DateTime _animationStart;
        private double _animFromWidth;
        private double _animFromHeight;
        private double _animFromRadius;
        private double _animFromT;
        private double _animToWidth;
        private double _animToHeight;
        private double _animToRadius;
        private double _animToT;
        private double _progress;
        private double _layoutWidth = CollapsedWidth;
        private double _layoutHeight = CollapsedHeight;
        private double _layoutRadius = CollapsedRadius;
        private readonly DispatcherQueueTimer _recentAppTimer;
        private IntPtr _recentAppWindow;
        private int _recentAppRequest;
        private readonly int _ownProcessId = Environment.ProcessId;
        private bool _isExpanded;
        private bool _cmdOpen;
        private bool _cmdRunning;
        private string _cmdWorkingDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private readonly StringBuilder _cmdOutput = new();
        private readonly List<string> _cmdHistory = new();
        private int _cmdHistoryIndex;
        private CancellationTokenSource? _cmdCts;

        private bool _autoCollapse = true;
        private bool _pinned = true;

        private bool _notifOpen;
        private bool _pointerInside;
        private bool _notifAccessAllowed;
        private bool _notifPolling;
        private bool _notifSeeded;
        private readonly HashSet<uint> _seenNotificationIds = new();

        private readonly PluginManager _pluginManager;
        private readonly List<PluginRowView> _pluginRows = new();
        private string? _pluginSignature;

        private UIElement? _dragElement;
        private PointInt32 _dragStartWindow;
        private POINT _dragStartCursor;
        private bool _dragMoved;
        private bool _isDragging;

        public MainWindow()
        {
            InitializeComponent();

            _hwnd = WindowNative.GetWindowHandle(this);
            _appWindow = AppWindow;
            var windowId = Win32Interop.GetWindowIdFromWindow(_hwnd);

            if (_appWindow.Presenter is OverlappedPresenter presenter)
            {
                _presenter = presenter;
                presenter.SetBorderAndTitleBar(false, false);
                presenter.IsResizable = false;
                presenter.IsMaximizable = false;
                presenter.IsMinimizable = false;
                presenter.IsAlwaysOnTop = true;
            }

            _appWindow.Title = "DeepIsland";
            _appWindow.SetIcon("Assets/AppIcon.ico");
            ApplyBorderlessWindowStyle();

            _scale = GetDpiForWindow(_hwnd) / 96.0;

            var workArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary).WorkArea;
            _windowCenterX = workArea.X + workArea.Width / 2;
            _windowTopY = workArea.Y + (int)Math.Round(TopOffsetDip * _scale);
            _currentWindowWidth = (int)Math.Round(CollapsedWidth * _scale);
            _currentWindowHeight = (int)Math.Round(CollapsedHeight * _scale);
            _appWindow.MoveAndResize(new RectInt32(
                _windowCenterX - _currentWindowWidth / 2,
                _windowTopY,
                _currentWindowWidth,
                _currentWindowHeight));

            // WinUI 的 IsAlwaysOnTop 在无边框窗口上不一定生效，这里用 Win32 再确认一次
            ApplyTopmost();
            Activated += (_, _) =>
            {
                if (_pinned)
                {
                    ApplyTopmost();
                }
            };

            _clockTimer = DispatcherQueue.CreateTimer();
            _clockTimer.Interval = TimeSpan.FromSeconds(1);
            _clockTimer.Tick += ClockTimer_Tick;

            _hoverTimer = DispatcherQueue.CreateTimer();
            _hoverTimer.Interval = TimeSpan.FromMilliseconds(160);
            _hoverTimer.IsRepeating = false;
            _hoverTimer.Tick += HoverTimer_Tick;

            _collapseTimer = DispatcherQueue.CreateTimer();
            _collapseTimer.Interval = TimeSpan.FromMilliseconds(600);
            _collapseTimer.IsRepeating = false;
            _collapseTimer.Tick += CollapseTimer_Tick;

            _notifDismissTimer = DispatcherQueue.CreateTimer();
            _notifDismissTimer.Interval = TimeSpan.FromMilliseconds(NotifDismissDelayMs);
            _notifDismissTimer.IsRepeating = false;
            _notifDismissTimer.Tick += NotifDismissTimer_Tick;

            _recentAppTimer = DispatcherQueue.CreateTimer();
            _recentAppTimer.Interval = TimeSpan.FromMilliseconds(RecentAppPollMs);
            _recentAppTimer.Tick += RecentAppTimer_Tick;

            UpdateClock();
            SampleCpuUsage();
            SampleMemoryUsage();
            InitializePerformanceCounters();
            SamplePerformanceCounters();
            UpdateMetricsUi();
            _pluginManager = new PluginManager(CaptureMetrics);
            _pluginManager.Load();
            RefreshPlugins(forceRebuild: true);
            ApplyLayout(CollapsedWidth, CollapsedHeight, CollapsedRadius);
            _clockTimer.Start();
            _recentAppTimer.Start();
            _ = InitializeNotificationsAsync();

            Closed += (_, _) =>
            {
                _clockTimer.Stop();
                _recentAppTimer.Stop();
                _notifDismissTimer.Stop();
                _cmdCts?.Cancel();
                _pluginManager.Unload();
                ClosePerformanceCounters();
            };
        }

        private void UpdateClock()
        {
            var now = DateTime.Now;
            ClockText.Text = now.ToString("HH:mm");
            DateText.Text = now.ToString("dddd, MMM d");
        }

        private void SampleCpuUsage()
        {
            if (!GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user))
            {
                return;
            }

            ulong idleTime = idle.ToUInt64();
            ulong kernelTime = kernel.ToUInt64();
            ulong userTime = user.ToUInt64();

            if (_hasCpuSample)
            {
                ulong idleDelta = idleTime - _prevIdle;
                ulong totalDelta = (kernelTime - _prevKernel) + (userTime - _prevUser);
                if (totalDelta > 0)
                {
                    _cpuUsage = Math.Clamp((1.0 - (double)idleDelta / totalDelta) * 100.0, 0, 100);
                    _cpuHistory.Add(_cpuUsage);
                    if (_cpuHistory.Count > CpuHistoryCapacity)
                    {
                        _cpuHistory.RemoveAt(0);
                    }
                }
            }

            _prevIdle = idleTime;
            _prevKernel = kernelTime;
            _prevUser = userTime;
            _hasCpuSample = true;
        }

        private void SampleMemoryUsage()
        {
            var status = new MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0)
            {
                return;
            }

            ulong used = status.TotalPhys - status.AvailPhys;
            _ramUsage = Math.Clamp((double)used / status.TotalPhys * 100.0, 0, 100);
            _ramUsedGb = used / 1024.0 / 1024.0 / 1024.0;
            _ramTotalGb = status.TotalPhys / 1024.0 / 1024.0 / 1024.0;
        }

        private void InitializePerformanceCounters()
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out _pdhQuery) != 0)
            {
                _pdhQuery = IntPtr.Zero;
                return;
            }

            if (PdhAddEnglishCounterW(_pdhQuery, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _gpuCounter) != 0)
            {
                _gpuCounter = IntPtr.Zero;
            }

            if (PdhAddEnglishCounterW(_pdhQuery, @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", IntPtr.Zero, out _diskReadCounter) != 0)
            {
                _diskReadCounter = IntPtr.Zero;
            }

            if (PdhAddEnglishCounterW(_pdhQuery, @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", IntPtr.Zero, out _diskWriteCounter) != 0)
            {
                _diskWriteCounter = IntPtr.Zero;
            }

            PdhCollectQueryData(_pdhQuery);
        }

        private void ClosePerformanceCounters()
        {
            if (_pdhQuery == IntPtr.Zero)
            {
                return;
            }

            PdhCloseQuery(_pdhQuery);
            _pdhQuery = IntPtr.Zero;
            _gpuCounter = IntPtr.Zero;
            _diskReadCounter = IntPtr.Zero;
            _diskWriteCounter = IntPtr.Zero;
        }

        private void SamplePerformanceCounters()
        {
            if (_pdhQuery == IntPtr.Zero || PdhCollectQueryData(_pdhQuery) != 0)
            {
                return;
            }

            if (_gpuCounter != IntPtr.Zero)
            {
                double gpu = ReadCounterArraySum(_gpuCounter);
                if (gpu >= 0)
                {
                    _gpuUsage = Math.Clamp(gpu, 0, 100);
                    _gpuHistory.Add(_gpuUsage);
                    if (_gpuHistory.Count > CpuHistoryCapacity)
                    {
                        _gpuHistory.RemoveAt(0);
                    }
                }
            }

            if (_diskReadCounter != IntPtr.Zero && TryReadCounterValue(_diskReadCounter, out double read))
            {
                _diskReadBytesPerSec = Math.Max(0, read);
            }

            if (_diskWriteCounter != IntPtr.Zero && TryReadCounterValue(_diskWriteCounter, out double write))
            {
                _diskWriteBytesPerSec = Math.Max(0, write);
            }
        }

        private static double ReadCounterArraySum(IntPtr counter)
        {
            uint bufferSize = 0;
            uint itemCount = 0;
            uint status = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref bufferSize, ref itemCount, IntPtr.Zero);
            if (status != PDH_MORE_DATA || bufferSize == 0)
            {
                return -1;
            }

            IntPtr buffer = Marshal.AllocHGlobal((int)bufferSize);
            try
            {
                status = PdhGetFormattedCounterArrayW(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref bufferSize, ref itemCount, buffer);
                if (status != 0)
                {
                    return -1;
                }

                int itemSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
                double sum = 0;
                for (int i = 0; i < itemCount; i++)
                {
                    var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(IntPtr.Add(buffer, i * itemSize));
                    if (item.Value.CStatus == PDH_CSTATUS_VALID_DATA || item.Value.CStatus == PDH_CSTATUS_NEW_DATA)
                    {
                        sum += item.Value.DoubleValue;
                    }
                }

                return sum;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static bool TryReadCounterValue(IntPtr counter, out double value)
        {
            value = 0;
            if (PdhGetFormattedCounterValue(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, out _, out PDH_FMT_COUNTERVALUE formatted) != 0)
            {
                return false;
            }

            if (formatted.CStatus != PDH_CSTATUS_VALID_DATA && formatted.CStatus != PDH_CSTATUS_NEW_DATA)
            {
                return false;
            }

            value = formatted.DoubleValue;
            return true;
        }

        private static string FormatRate(double bytesPerSecond)
        {
            double mb = bytesPerSecond / 1024.0 / 1024.0;
            if (mb >= 1024)
            {
                return $"{mb / 1024.0:0.00} GB/s";
            }

            if (mb >= 1)
            {
                return $"{mb:0.0} MB/s";
            }

            return $"{bytesPerSecond / 1024.0:0} KB/s";
        }

        private static string FormatRateCompact(double bytesPerSecond)
        {
            double mb = bytesPerSecond / 1024.0 / 1024.0;
            if (mb >= 100)
            {
                return $"{mb:0}M/s";
            }

            if (mb >= 1)
            {
                return $"{mb:0.0}M/s";
            }

            double kb = bytesPerSecond / 1024.0;
            return kb >= 1 ? $"{kb:0}K/s" : "0K/s";
        }

        private void UpdateMetricsUi()
        {
            var cpuBrush = GetUsageBrush(_cpuUsage, 50, 80);
            CpuText.Foreground = cpuBrush;
            CpuLine.Stroke = cpuBrush;
            MiniCpuLine.Stroke = cpuBrush;
            CpuText.Text = _cpuUsage < 0 ? "CPU --%" : $"CPU {_cpuUsage:0}%";

            var ramBrush = GetUsageBrush(_ramUsage, 65, 85);
            RamText.Foreground = ramBrush;
            RamBarFill.Background = ramBrush;
            RamText.Text = _ramUsage < 0 ? "--%" : $"{_ramUsage:0}%";
            RamDetailText.Text = _ramUsage < 0
                ? "-- / -- GB"
                : $"{_ramUsedGb:0.0} / {_ramTotalGb:0.0} GB";
            UpdateRamBar();

            var gpuBrush = GetUsageBrush(_gpuUsage, 50, 80);
            GpuText.Foreground = gpuBrush;
            GpuBarFill.Background = gpuBrush;
            GpuText.Text = _gpuUsage < 0 ? "--%" : $"{_gpuUsage:0}%";
            GpuDetailText.Text = _gpuHistory.Count == 0
                ? "peak --%"
                : $"peak {GetGpuPeak():0}% · {CpuHistoryCapacity}s";
            UpdateGpuBar();

            IoReadText.Text = $"R {FormatRate(_diskReadBytesPerSec)}";
            IoWriteText.Text = $"W {FormatRate(_diskWriteBytesPerSec)}";

            CompactCpuText.Text = $"{(_cpuUsage < 0 ? "CPU --%" : $"CPU {_cpuUsage:0}%")} · {(_gpuUsage < 0 ? "GPU --%" : $"GPU {_gpuUsage:0}%")}";
            CompactRamText.Text = $"{(_ramUsage < 0 ? "RAM --%" : $"RAM {_ramUsage:0}%")} · IO {FormatRateCompact(_diskReadBytesPerSec + _diskWriteBytesPerSec)}";

            UpdateCpuCharts();
        }

        private double GetGpuPeak()
        {
            double peak = 0;
            foreach (double value in _gpuHistory)
            {
                peak = Math.Max(peak, value);
            }

            return peak;
        }

        private void UpdateRamBar()
        {
            RamBarFill.Width = _ramUsage < 0 ? 0 : Math.Max(0, RamBarHost.ActualWidth * _ramUsage / 100.0);
        }

        private void UpdateGpuBar()
        {
            GpuBarFill.Width = _gpuUsage < 0 ? 0 : Math.Max(0, GpuBarHost.ActualWidth * _gpuUsage / 100.0);
        }

        private SolidColorBrush GetUsageBrush(double usage, double midThreshold, double highThreshold)
        {
            if (usage < 0)
            {
                return _cpuLowBrush;
            }

            return usage >= highThreshold ? _cpuHighBrush : usage >= midThreshold ? _cpuMidBrush : _cpuLowBrush;
        }

        private void UpdateCpuCharts()
        {
            UpdateCpuChart();
            UpdateMiniChart();

            double peak = 0;
            foreach (double value in _cpuHistory)
            {
                peak = Math.Max(peak, value);
            }

            CpuPeakText.Text = _cpuHistory.Count == 0
                ? "peak --%"
                : $"peak {peak:0}% · {CpuHistoryCapacity}s";
        }

        private void UpdateCpuChart()
        {
            double width = CpuChartHost.ActualWidth;
            double height = CpuChartHost.ActualHeight;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            bool hasLine = _cpuHistory.Count >= 2;
            CpuEmptyText.Visibility = hasLine ? Visibility.Collapsed : Visibility.Visible;
            CpuLine.Visibility = hasLine ? Visibility.Visible : Visibility.Collapsed;
            CpuArea.Visibility = hasLine ? Visibility.Visible : Visibility.Collapsed;
            if (!hasLine)
            {
                CpuLine.Points.Clear();
                CpuArea.Points.Clear();
                return;
            }

            var points = BuildChartPoints(width, height, CpuHistoryCapacity);
            CpuLine.Points = points;
            CpuArea.Points = CloseArea(points, height);
            CpuArea.Fill = BuildAreaBrush(GetUsageBrush(_cpuUsage, 50, 80));
        }

        private void UpdateMiniChart()
        {
            double width = MiniCpuChart.Width;
            double height = MiniCpuChart.Height;
            bool hasLine = _cpuHistory.Count >= 2;
            MiniCpuLine.Visibility = hasLine ? Visibility.Visible : Visibility.Collapsed;
            MiniCpuArea.Visibility = hasLine ? Visibility.Visible : Visibility.Collapsed;
            if (!hasLine)
            {
                MiniCpuLine.Points.Clear();
                MiniCpuArea.Points.Clear();
                return;
            }

            var points = BuildChartPoints(width, height, MiniHistoryCapacity);
            MiniCpuLine.Points = points;
            MiniCpuArea.Points = CloseArea(points, height);
            MiniCpuArea.Fill = BuildAreaBrush(GetUsageBrush(_cpuUsage, 50, 80));
        }

        private PointCollection BuildChartPoints(double width, double height, int capacity)
        {
            var points = new PointCollection();
            int count = _cpuHistory.Count;
            int start = Math.Max(0, count - capacity);
            int visible = count - start;
            double step = capacity > 1 ? width / (capacity - 1) : 0;
            for (int i = 0; i < visible; i++)
            {
                double value = Math.Clamp(_cpuHistory[start + i], 0, 100);
                double x = width - (visible - 1 - i) * step;
                double y = height - value / 100.0 * height;
                points.Add(new Point(x, y));
            }

            return points;
        }

        private static PointCollection CloseArea(PointCollection line, double height)
        {
            var area = new PointCollection();
            foreach (var point in line)
            {
                area.Add(point);
            }

            area.Add(new Point(line[line.Count - 1].X, height));
            area.Add(new Point(line[0].X, height));
            return area;
        }

        private static Brush BuildAreaBrush(SolidColorBrush lineBrush)
        {
            var color = lineBrush.Color;
            return new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop { Color = Color.FromArgb(72, color.R, color.G, color.B), Offset = 0 },
                    new GradientStop { Color = Color.FromArgb(0, color.R, color.G, color.B), Offset = 1 },
                },
            };
        }

        private void CpuChartHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            DrawChartGrid();
            UpdateCpuChart();
        }

        private void RamBarHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateRamBar();
        }

        private void GpuBarHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdateGpuBar();
        }

        private void DrawChartGrid()
        {
            CpuGridCanvas.Children.Clear();
            double width = CpuGridCanvas.ActualWidth;
            double height = CpuGridCanvas.ActualHeight;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            var gridBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
            for (int i = 1; i <= 4; i++)
            {
                var line = new Line
                {
                    X1 = 0,
                    X2 = width,
                    Y1 = 0,
                    Y2 = 0,
                    Stroke = gridBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 3, 3 },
                };
                CpuGridCanvas.Children.Add(line);
                Canvas.SetTop(line, height * i / 4.0);
            }
        }

        private void ClockTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            UpdateClock();
            SampleCpuUsage();
            SampleMemoryUsage();
            SamplePerformanceCounters();
            UpdateMetricsUi();
            RefreshPlugins();
            EnsureTopmost();
            _ = PollNotificationsAsync();
        }

        private void PinToggle_Changed(object sender, RoutedEventArgs e)
        {
            _pinned = PinToggle.IsChecked == true;
            ApplyTopmost();
        }

        private void ApplyTopmost()
        {
            if (_hwnd == IntPtr.Zero)
            {
                return;
            }

            if (_presenter is not null)
            {
                _presenter.IsAlwaysOnTop = _pinned;
            }

            SetWindowPos(
                _hwnd,
                _pinned ? HWND_TOPMOST : HWND_NOTOPMOST,
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        private void EnsureTopmost()
        {
            if (!_pinned || _hwnd == IntPtr.Zero)
            {
                return;
            }

            if ((GetWindowLong(_hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) == 0)
            {
                ApplyTopmost();
            }
        }

        private void AutoCollapseToggle_Changed(object sender, RoutedEventArgs e)
        {
            _autoCollapse = AutoCollapseToggle.IsChecked == true;
        }

        private void CollapseButton_Click(object sender, RoutedEventArgs e)
        {
            Collapse();
        }

        private void EscapeAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            if (_cmdOpen)
            {
                CloseCmd();
            }
            else if (_notifOpen)
            {
                CloseNotification();
            }
            else
            {
                Collapse();
            }

            args.Handled = true;
        }

        private void CmdButton_Click(object sender, RoutedEventArgs e)
        {
            OpenCmd();
        }

        private void CmdCloseButton_Click(object sender, RoutedEventArgs e)
        {
            CloseCmd();
        }

        private void Island_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            _pointerInside = true;
            _collapseTimer.Stop();
            if (_notifOpen)
            {
                _notifDismissTimer.Stop();
                return;
            }

            if (!_isExpanded && !_isDragging)
            {
                _hoverTimer.Start();
            }
        }

        private void Island_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _pointerInside = false;
            _hoverTimer.Stop();

            if (_notifOpen)
            {
                if (_autoCollapse && !_isDragging)
                {
                    _notifDismissTimer.Interval = TimeSpan.FromMilliseconds(NotifHoverDismissDelayMs);
                    _notifDismissTimer.Start();
                }

                return;
            }

            if (_isExpanded && _autoCollapse && !_isDragging && !_cmdOpen)
            {
                _collapseTimer.Start();
            }
        }

        private void HoverTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            if (!_isDragging)
            {
                Expand();
            }
        }

        private void CollapseTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            if (_autoCollapse && _isExpanded && !_isDragging && !_cmdOpen && !_notifOpen)
            {
                Collapse();
            }
        }

        private void Expand()
        {
            _hoverTimer.Stop();
            _collapseTimer.Stop();
            if (_isExpanded)
            {
                return;
            }

            _isExpanded = true;
            AnimateLayout(ExpandedWidth, GetExpandedHeight(), ExpandedRadius, 1);
        }

        private void Collapse()
        {
            _hoverTimer.Stop();
            _collapseTimer.Stop();
            if (!_isExpanded)
            {
                return;
            }

            _isExpanded = false;
            _cmdOpen = false;
            _notifOpen = false;
            _notifDismissTimer.Stop();
            AnimateLayout(CollapsedWidth, CollapsedHeight, CollapsedRadius, 0);
        }

        private void OpenCmd()
        {
            _hoverTimer.Stop();
            _collapseTimer.Stop();
            if (_cmdOpen)
            {
                return;
            }

            _isExpanded = true;
            _cmdOpen = true;
            CmdPanel.Visibility = Visibility.Visible;
            if (_cmdOutput.Length == 0)
            {
                AppendCmdOutput("DeepIsland Command Prompt");
                AppendCmdOutput($"Working directory: {_cmdWorkingDir}");
                AppendCmdOutput("Type 'plugins' to list plugins, 'plugins reload' to rescan them.");
            }

            AnimateLayout(CmdWidth, CmdHeight, CmdRadius, 1);
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                if (_cmdOpen)
                {
                    CmdInput.Focus(FocusState.Programmatic);
                }
            });
        }

        private void CloseCmd()
        {
            if (!_cmdOpen)
            {
                return;
            }

            _cmdOpen = false;
            AnimateLayout(ExpandedWidth, GetExpandedHeight(), ExpandedRadius, 1);
        }

        private SystemMetrics CaptureMetrics() => new()
        {
            CpuPercent = _cpuUsage,
            RamPercent = _ramUsage,
            RamUsedGb = _ramUsedGb,
            RamTotalGb = _ramTotalGb,
            GpuPercent = _gpuUsage,
            DiskReadBytesPerSec = _diskReadBytesPerSec,
            DiskWriteBytesPerSec = _diskWriteBytesPerSec,
        };

        private double GetExpandedHeight()
        {
            if (_pluginRows.Count == 0)
            {
                return ExpandedHeight;
            }

            double rows = 0;
            foreach (PluginRowView row in _pluginRows)
            {
                rows += row.Detail is null ? PluginRowHeight : PluginRowDetailHeight;
            }

            rows += (_pluginRows.Count - 1) * PluginRowSpacing;
            return ExpandedHeight + PluginSectionSpacing + PluginSectionPadding + rows;
        }

        private void RefreshPlugins(bool forceRebuild = false)
        {
            List<PluginWidget> widgets = _pluginManager.CollectWidgets();
            string signature = BuildPluginSignature(widgets);
            if (forceRebuild || signature != _pluginSignature)
            {
                RebuildPluginRows(widgets);
                _pluginSignature = signature;
                if (_isExpanded && !_cmdOpen && !_notifOpen)
                {
                    AnimateLayout(ExpandedWidth, GetExpandedHeight(), ExpandedRadius, 1);
                }

                return;
            }

            for (int i = 0; i < _pluginRows.Count; i++)
            {
                PluginRowView row = _pluginRows[i];
                PluginWidget widget = widgets[i];
                if (!string.Equals(row.Value.Text, widget.Value, StringComparison.Ordinal))
                {
                    row.Value.Text = widget.Value;
                }

                if (row.Detail is not null)
                {
                    string detail = widget.Detail ?? string.Empty;
                    if (!string.Equals(row.Detail.Text, detail, StringComparison.Ordinal))
                    {
                        row.Detail.Text = detail;
                    }
                }
            }
        }

        private static string BuildPluginSignature(List<PluginWidget> widgets)
        {
            var builder = new StringBuilder();
            foreach (PluginWidget widget in widgets)
            {
                builder.Append(widget.Title)
                    .Append('\u001f')
                    .Append(string.IsNullOrEmpty(widget.Detail) ? '0' : '1')
                    .Append(widget.OnActivate is null ? '0' : '1')
                    .Append('\u001e');
            }

            return builder.ToString();
        }

        private void RebuildPluginRows(List<PluginWidget> widgets)
        {
            PluginList.Children.Clear();
            _pluginRows.Clear();

            var titleBrush = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));
            var valueBrush = new SolidColorBrush(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
            var detailBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));

            foreach (PluginWidget widget in widgets)
            {
                bool hasDetail = !string.IsNullOrEmpty(widget.Detail);
                var grid = new Grid { ColumnSpacing = 8 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var title = new TextBlock
                {
                    Text = widget.Title,
                    FontSize = 11,
                    Foreground = titleBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                grid.Children.Add(title);

                var value = new TextBlock
                {
                    Text = widget.Value,
                    FontSize = 11,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = valueBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                Grid.SetColumn(value, 1);
                grid.Children.Add(value);

                TextBlock? detail = null;
                if (hasDetail)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    Grid.SetRow(title, 0);
                    Grid.SetRow(value, 0);

                    detail = new TextBlock
                    {
                        Text = widget.Detail ?? string.Empty,
                        FontSize = 10,
                        Foreground = detailBrush,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 1, 0, 0),
                    };
                    Grid.SetRow(detail, 1);
                    Grid.SetColumnSpan(detail, 2);
                    grid.Children.Add(detail);
                }

                var container = new Border
                {
                    Height = hasDetail ? PluginRowDetailHeight : PluginRowHeight,
                    CornerRadius = new CornerRadius(6),
                    Child = grid,
                };

                if (widget.OnActivate is Action activate)
                {
                    container.Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
                    container.Tapped += (_, _) =>
                    {
                        try
                        {
                            activate();
                            RefreshPlugins();
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"Plugin action failed: {ex.Message}");
                        }
                    };
                }

                PluginList.Children.Add(container);
                _pluginRows.Add(new PluginRowView(value, detail));
            }

            PluginSection.Visibility = _pluginRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ReloadPlugins()
        {
            _pluginManager.Unload();
            _pluginManager.Load();
            RefreshPlugins(forceRebuild: true);
        }

        private string DescribePlugins()
        {
            var builder = new StringBuilder();
            builder.Append($"Plugins ({_pluginManager.Plugins.Count}):");
            if (_pluginManager.Plugins.Count == 0)
            {
                builder.Append("\n  (none)");
            }

            foreach (LoadedPlugin loaded in _pluginManager.Plugins)
            {
                string version = string.IsNullOrEmpty(loaded.Plugin.Version) ? string.Empty : $" v{loaded.Plugin.Version}";
                string status = loaded.Error is null ? "ok" : $"error: {loaded.Error}";
                builder.Append($"\n  {loaded.Plugin.Id} - {loaded.Plugin.Name}{version} [{status}]");
            }

            if (_pluginManager.Errors.Count > 0)
            {
                builder.Append("\nLoad problems:");
                foreach (string error in _pluginManager.Errors)
                {
                    builder.Append($"\n  {error}");
                }
            }

            builder.Append("\nFolders:");
            foreach (string directory in _pluginManager.Directories)
            {
                builder.Append($"\n  {directory}");
            }

            return builder.ToString();
        }

        private sealed class PluginRowView
        {
            public PluginRowView(TextBlock value, TextBlock? detail)
            {
                Value = value;
                Detail = detail;
            }

            public TextBlock Value { get; }

            public TextBlock? Detail { get; }
        }

        private async Task InitializeNotificationsAsync()
        {
            try
            {
                var listener = UserNotificationListener.Current;
                var status = listener.GetAccessStatus();
                if (status != UserNotificationListenerAccessStatus.Allowed)
                {
                    status = await listener.RequestAccessAsync();
                }

                _notifAccessAllowed = status == UserNotificationListenerAccessStatus.Allowed;
                if (!_notifAccessAllowed)
                {
                    return;
                }

                listener.NotificationChanged += Listener_NotificationChanged;
                await PollNotificationsAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Notification listener unavailable: {ex.Message}");
                _notifAccessAllowed = false;
            }
        }

        private void Listener_NotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
        {
            if (args.ChangeKind != UserNotificationChangedKind.Added)
            {
                return;
            }

            DispatcherQueue.TryEnqueue(() => _ = PollNotificationsAsync());
        }

        private async Task PollNotificationsAsync()
        {
            if (!_notifAccessAllowed || _notifPolling)
            {
                return;
            }

            _notifPolling = true;
            try
            {
                var listener = UserNotificationListener.Current;
                if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
                {
                    _notifAccessAllowed = false;
                    return;
                }

                var notifications = await listener.GetNotificationsAsync(NotificationKinds.Toast);
                var fresh = new List<UserNotification>();
                foreach (var notification in notifications)
                {
                    if (_seenNotificationIds.Add(notification.Id))
                    {
                        fresh.Add(notification);
                    }
                }

                bool seeded = _notifSeeded;
                _notifSeeded = true;
                if (!seeded || fresh.Count == 0)
                {
                    return;
                }

                fresh.Sort((a, b) => b.CreationTime.CompareTo(a.CreationTime));
                await ShowNotificationAsync(fresh[0]);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Notification poll failed: {ex.Message}");
            }
            finally
            {
                _notifPolling = false;
            }
        }

        private async Task ShowNotificationAsync(UserNotification userNotification)
        {
            if (_isDragging || _cmdOpen)
            {
                return;
            }

            string appName = "Notification";
            string title = string.Empty;
            string body = string.Empty;
            BitmapImage? logo = null;

            try
            {
                var appInfo = userNotification.AppInfo;
                if (appInfo is not null)
                {
                    string? displayName = appInfo.DisplayInfo?.DisplayName;
                    if (!string.IsNullOrWhiteSpace(displayName))
                    {
                        appName = displayName;
                    }

                    var logoRef = appInfo.DisplayInfo?.GetLogo(new Size(32, 32));
                    if (logoRef is not null)
                    {
                        var image = new BitmapImage();
                        await image.SetSourceAsync(await logoRef.OpenReadAsync());
                        logo = image;
                    }
                }

                var binding = userNotification.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                var texts = binding?.GetTextElements();
                if (texts is not null)
                {
                    var lines = new List<string>();
                    foreach (var element in texts)
                    {
                        string text = element.Text;
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            lines.Add(text.Trim());
                        }
                    }

                    if (lines.Count > 0)
                    {
                        title = lines[0];
                    }

                    if (lines.Count > 1)
                    {
                        body = string.Join("\n", lines.GetRange(1, lines.Count - 1));
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Notification content read failed: {ex.Message}");
            }

            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
            {
                title = appName;
                body = "New notification";
            }
            else if (string.IsNullOrWhiteSpace(title))
            {
                title = appName;
            }

            _notifOpen = true;
            _isExpanded = true;
            _hoverTimer.Stop();
            _collapseTimer.Stop();

            NotifAppIcon.Source = logo;
            NotifAppName.Text = appName;
            NotifTitleText.Text = title;
            NotifBodyText.Text = body;
            NotifBodyText.Visibility = string.IsNullOrWhiteSpace(body) ? Visibility.Collapsed : Visibility.Visible;
            NotifTimeText.Text = DateTime.Now.ToString("HH:mm");

            AnimateLayout(NotifWidth, NotifHeight, NotifRadius, 1);
            if (_autoCollapse && !_pointerInside)
            {
                _notifDismissTimer.Interval = TimeSpan.FromMilliseconds(NotifDismissDelayMs);
                _notifDismissTimer.Start();
            }
        }

        private void CloseNotification()
        {
            if (!_notifOpen)
            {
                return;
            }

            _notifDismissTimer.Stop();
            _notifOpen = false;
            if (_pointerInside && _autoCollapse)
            {
                AnimateLayout(ExpandedWidth, ExpandedHeight, ExpandedRadius, 1);
            }
            else
            {
                _isExpanded = false;
                AnimateLayout(CollapsedWidth, CollapsedHeight, CollapsedRadius, 0);
            }
        }

        private void NotifDismissTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            CloseNotification();
        }

        private void NotifCloseButton_Click(object sender, RoutedEventArgs e)
        {
            CloseNotification();
        }

        private void NotifBody_Tapped(object sender, TappedRoutedEventArgs e)
        {
            CloseNotification();
        }

        private void AnimateLayout(double width, double height, double radius, double t)
        {
            _animFromWidth = _layoutWidth;
            _animFromHeight = _layoutHeight;
            _animFromRadius = _layoutRadius;
            _animFromT = _progress;
            _animToWidth = width;
            _animToHeight = height;
            _animToRadius = radius;
            _animToT = t;
            _animationStart = DateTime.UtcNow;

            if (_animationTimer is null)
            {
                _animationTimer = DispatcherQueue.CreateTimer();
                _animationTimer.Interval = TimeSpan.FromMilliseconds(15);
                _animationTimer.Tick += AnimationTimer_Tick;
            }

            _animationTimer.Start();
        }

        private static double SpringEase(double t)
        {
            if (t <= 0)
            {
                return 0;
            }

            if (t >= 1)
            {
                return 1;
            }

            const double damping = 0.42;
            const double omega = 15;
            double damped = omega * Math.Sqrt(1 - damping * damping);
            double envelope = Math.Exp(-damping * omega * t);
            return 1 - envelope * (Math.Cos(damped * t) + (damping * omega / damped) * Math.Sin(damped * t));
        }

        private void AnimationTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            double elapsed = (DateTime.UtcNow - _animationStart).TotalMilliseconds;
            double t = Math.Clamp(elapsed / AnimationDurationMs, 0, 1);
            double eased = 1 - Math.Pow(1 - t, 3);
            double spring = SpringEase(t);
            // Collapsing squashes harder than expanding stretches, so soften its bounce.
            double bounce = _animToWidth < _animFromWidth ? 0.6 : 1.0;
            double geo = 1 + (spring - 1) * bounce;
            _progress = _animFromT + (_animToT - _animFromT) * eased;
            double width = Math.Clamp(
                _animFromWidth + (_animToWidth - _animFromWidth) * geo,
                Math.Min(_animFromWidth, _animToWidth) - 34,
                Math.Max(_animFromWidth, _animToWidth) + 26);
            double height = Math.Clamp(
                _animFromHeight + (_animToHeight - _animFromHeight) * geo,
                Math.Min(_animFromHeight, _animToHeight) - 14,
                Math.Max(_animFromHeight, _animToHeight) + 26);
            double radius = Math.Min(
                Math.Clamp(_animFromRadius + (_animToRadius - _animFromRadius) * geo, 0, Math.Max(_animFromRadius, _animToRadius)),
                Math.Min(width, height) / 2);
            ApplyLayout(width, height, radius);

            if (t >= 1)
            {
                sender.Stop();
                _progress = _animToT;
                ApplyLayout(_animToWidth, _animToHeight, _animToRadius);
            }
        }

        private void RecentAppTimer_Tick(DispatcherQueueTimer sender, object args)
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || hwnd == _hwnd || hwnd == _recentAppWindow)
            {
                return;
            }

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || pid == _ownProcessId)
            {
                return;
            }

            if (!TryDescribeAppWindow(hwnd, pid, out string title, out string processName, out string? executablePath))
            {
                return;
            }

            _recentAppWindow = hwnd;
            ToolTipService.SetToolTip(RecentAppBadge, title.Length > 0 ? title : processName);
            RecentAppFallbackText.Text = processName.Length > 0 ? processName[..1].ToUpperInvariant() : "?";
            _ = LoadRecentAppIconAsync(executablePath, ++_recentAppRequest);
            ApplyLayout(_layoutWidth, _layoutHeight, _layoutRadius);
        }

        private static bool TryDescribeAppWindow(IntPtr hwnd, uint pid, out string title, out string processName, out string? executablePath)
        {
            title = string.Empty;
            processName = string.Empty;
            executablePath = null;

            if (!IsWindowVisible(hwnd) || GetWindowTextLength(hwnd) == 0)
            {
                return false;
            }

            var className = new StringBuilder(128);
            GetClassName(hwnd, className, className.Capacity);
            switch (className.ToString())
            {
                case "Progman":
                case "WorkerW":
                case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":
                case "NotifyIconOverflowWindow":
                case "MultitaskingViewFrame":
                case "ForegroundStaging":
                case "XamlExplorerHostIslandWindow":
                    return false;
                case "ApplicationFrameWindow":
                    // UWP apps are hosted by ApplicationFrameHost; the real app runs in a child core window.
                    if (TryGetHostedAppProcess(hwnd, out uint hostedPid))
                    {
                        pid = hostedPid;
                    }

                    break;
            }

            var titleBuilder = new StringBuilder(GetWindowTextLength(hwnd) + 1);
            GetWindowText(hwnd, titleBuilder, titleBuilder.Capacity);
            title = titleBuilder.ToString();

            try
            {
                using var process = Process.GetProcessById((int)pid);
                processName = process.ProcessName;
                try
                {
                    executablePath = process.MainModule?.FileName;
                }
                catch (Exception)
                {
                    executablePath = null;
                }
            }
            catch (Exception)
            {
                return false;
            }

            return processName.Length > 0;
        }

        private static bool TryGetHostedAppProcess(IntPtr frameWindow, out uint pid)
        {
            uint hostedPid = 0;
            EnumChildWindows(frameWindow, (child, _) =>
            {
                var className = new StringBuilder(128);
                GetClassName(child, className, className.Capacity);
                if (!className.ToString().Equals("Windows.UI.Core.CoreWindow", StringComparison.Ordinal))
                {
                    return true;
                }

                GetWindowThreadProcessId(child, out hostedPid);
                return false;
            }, IntPtr.Zero);

            pid = hostedPid;
            return hostedPid != 0;
        }

        private async Task LoadRecentAppIconAsync(string? executablePath, int request)
        {
            ImageSource? source = null;
            if (!string.IsNullOrEmpty(executablePath))
            {
                try
                {
                    source = await AppIconLoader.LoadAsync(executablePath);
                }
                catch (Exception)
                {
                    source = null;
                }
            }

            if (request != _recentAppRequest)
            {
                return;
            }

            RecentAppIcon.Source = source;
            RecentAppIcon.Visibility = source is null ? Visibility.Collapsed : Visibility.Visible;
            RecentAppFallbackText.Visibility = source is null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RecentAppBadge_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (_recentAppWindow == IntPtr.Zero || !IsWindow(_recentAppWindow))
            {
                return;
            }

            if (IsIconic(_recentAppWindow))
            {
                ShowWindow(_recentAppWindow, SW_RESTORE);
            }

            SetForegroundWindow(_recentAppWindow);
            e.Handled = true;
        }

        private void ApplyLayout(double width, double height, double radius)
        {
            _layoutWidth = width;
            _layoutHeight = height;
            _layoutRadius = radius;

            Island.Width = width;
            Island.Height = height;
            Island.CornerRadius = new CornerRadius(radius);

            double collapsedOpacity = Math.Clamp(1 - _progress / 0.35, 0, 1);
            double expandedOpacity = _cmdOpen || _notifOpen ? 0 : Math.Clamp((_progress - 0.35) / 0.5, 0, 1);
            double cmdOpacity = _cmdOpen ? Math.Clamp((_progress - 0.35) / 0.5, 0, 1) : 0;
            double notifOpacity = _notifOpen ? Math.Clamp((_progress - 0.35) / 0.5, 0, 1) : 0;

            CollapsedContent.Opacity = collapsedOpacity;
            ExpandedContent.Opacity = expandedOpacity;
            CmdPanel.Opacity = cmdOpacity;
            NotifPanel.Opacity = notifOpacity;
            CollapsedContent.IsHitTestVisible = collapsedOpacity > 0.5;
            ExpandedContent.IsHitTestVisible = expandedOpacity > 0.5;
            CmdPanel.IsHitTestVisible = cmdOpacity > 0.5;
            NotifPanel.IsHitTestVisible = notifOpacity > 0.5;

            CollapsedContent.Visibility = collapsedOpacity > 0.01 ? Visibility.Visible : Visibility.Collapsed;
            ExpandedContent.Visibility = expandedOpacity > 0.01 ? Visibility.Visible : Visibility.Collapsed;
            CmdPanel.Visibility = cmdOpacity > 0.01 ? Visibility.Visible : Visibility.Collapsed;
            NotifPanel.Visibility = notifOpacity > 0.01 ? Visibility.Visible : Visibility.Collapsed;

            double badgeOpacity = _recentAppWindow == IntPtr.Zero ? 0 : collapsedOpacity;
            RecentAppBadge.Opacity = badgeOpacity;
            RecentAppBadge.Visibility = badgeOpacity > 0.01 ? Visibility.Visible : Visibility.Collapsed;

            UpdateWindowBounds(width, height, radius);
        }

        private async void CmdInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                string command = CmdInput.Text;
                CmdInput.Text = string.Empty;
                await RunCmdAsync(command);
            }
            else if (e.Key == VirtualKey.Up && _cmdHistory.Count > 0)
            {
                e.Handled = true;
                if (_cmdHistoryIndex > 0)
                {
                    _cmdHistoryIndex--;
                }

                CmdInput.Text = _cmdHistory[_cmdHistoryIndex];
                CmdInput.SelectionStart = CmdInput.Text.Length;
            }
            else if (e.Key == VirtualKey.Down && _cmdHistory.Count > 0)
            {
                e.Handled = true;
                if (_cmdHistoryIndex < _cmdHistory.Count - 1)
                {
                    _cmdHistoryIndex++;
                    CmdInput.Text = _cmdHistory[_cmdHistoryIndex];
                }
                else
                {
                    _cmdHistoryIndex = _cmdHistory.Count;
                    CmdInput.Text = string.Empty;
                }

                CmdInput.SelectionStart = CmdInput.Text.Length;
            }
        }

        private async Task RunCmdAsync(string rawCommand)
        {
            if (_cmdRunning)
            {
                return;
            }

            string command = rawCommand.Trim();
            if (command.Length == 0)
            {
                AppendCmdOutput($"{_cmdWorkingDir}>");
                return;
            }

            if (_cmdHistory.Count == 0 || _cmdHistory[^1] != command)
            {
                _cmdHistory.Add(command);
            }

            _cmdHistoryIndex = _cmdHistory.Count;

            if (command.Equals("cls", StringComparison.OrdinalIgnoreCase) || command.Equals("clear", StringComparison.OrdinalIgnoreCase))
            {
                _cmdOutput.Clear();
                CmdOutputText.Text = string.Empty;
                return;
            }

            if (command.Equals("plugins", StringComparison.OrdinalIgnoreCase))
            {
                AppendCmdOutput(DescribePlugins());
                return;
            }

            if (command.Equals("plugins reload", StringComparison.OrdinalIgnoreCase) || command.Equals("plugin reload", StringComparison.OrdinalIgnoreCase))
            {
                ReloadPlugins();
                AppendCmdOutput(DescribePlugins());
                return;
            }

            AppendCmdOutput($"{_cmdWorkingDir}>{command}");

            if (TryChangeDirectory(command))
            {
                return;
            }

            _cmdRunning = true;
            CmdInput.IsEnabled = false;
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/d /s /c \"chcp 65001>nul & {command}\"",
                    WorkingDirectory = _cmdWorkingDir,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };

                using var process = new Process { StartInfo = startInfo };
                process.Start();
                Task<byte[]> stdoutTask = ReadAllBytesAsync(process.StandardOutput.BaseStream);
                Task<byte[]> stderrTask = ReadAllBytesAsync(process.StandardError.BaseStream);

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(CmdTimeoutSeconds));
                _cmdCts = cts;
                try
                {
                    await process.WaitForExitAsync(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                    }

                    AppendCmdOutput($"[timed out after {CmdTimeoutSeconds}s]");
                }
                finally
                {
                    _cmdCts = null;
                }

                AppendCmdOutput(DecodeConsoleText(await stdoutTask));
                AppendCmdOutput(DecodeConsoleText(await stderrTask));
            }
            catch (Exception ex)
            {
                AppendCmdOutput($"[error] {ex.Message}");
            }
            finally
            {
                _cmdRunning = false;
                CmdInput.IsEnabled = true;
                if (_cmdOpen)
                {
                    CmdInput.Focus(FocusState.Programmatic);
                }
            }
        }

        private static async Task<byte[]> ReadAllBytesAsync(Stream stream)
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            return buffer.ToArray();
        }

        // cmd's built-in commands ignore `chcp 65001` once stdout is redirected and keep
        // emitting OEM-encoded bytes, so decode strictly as UTF-8 first and fall back to OEM.
        private static string DecodeConsoleText(byte[] bytes)
        {
            if (bytes.Length == 0)
            {
                return string.Empty;
            }

            try
            {
                return StrictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return DecodeOemText(bytes);
            }
        }

        private static string DecodeOemText(byte[] bytes)
        {
            int length = MultiByteToWideChar(CpOem, 0, bytes, bytes.Length, null, 0);
            if (length <= 0)
            {
                return Encoding.UTF8.GetString(bytes);
            }

            var buffer = new char[length];
            MultiByteToWideChar(CpOem, 0, bytes, bytes.Length, buffer, length);
            return new string(buffer);
        }

        private bool TryChangeDirectory(string command)
        {
            if (!command.StartsWith("cd", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (command.Length > 2 && command[2] != ' ' && command[2] != '\t')
            {
                return false;
            }

            if (command.IndexOfAny(new[] { '&', '|', '>', '<', '^', '"' }) >= 0)
            {
                return false;
            }

            string argument = command.Length > 2 ? command.Substring(2).Trim() : string.Empty;
            if (argument.Length == 0 || argument == ".")
            {
                AppendCmdOutput(_cmdWorkingDir);
                return true;
            }

            try
            {
                string target = Path.GetFullPath(argument, _cmdWorkingDir);
                if (Directory.Exists(target))
                {
                    _cmdWorkingDir = target.TrimEnd(Path.DirectorySeparatorChar);
                    if (_cmdWorkingDir.EndsWith(":", StringComparison.Ordinal))
                    {
                        _cmdWorkingDir += Path.DirectorySeparatorChar;
                    }

                    AppendCmdOutput(_cmdWorkingDir);
                    return true;
                }
            }
            catch (Exception)
            {
            }

            AppendCmdOutput("The system cannot find the path specified.");
            return true;
        }

        private void AppendCmdOutput(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            if (_cmdOutput.Length > 0)
            {
                _cmdOutput.Append('\n');
            }

            _cmdOutput.Append(text.TrimEnd('\r', '\n'));
            if (_cmdOutput.Length > CmdOutputLimit)
            {
                _cmdOutput.Remove(0, _cmdOutput.Length - CmdOutputLimit);
            }

            CmdOutputText.Text = _cmdOutput.ToString();
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                CmdScroll.UpdateLayout();
                CmdScroll.ChangeView(null, CmdScroll.ScrollableHeight, null, true);
            });
        }

        private void UpdateWindowBounds(double widthDip, double heightDip, double radiusDip)
        {
            bool badgeVisible = RecentAppBadge.Visibility == Visibility.Visible;
            double windowWidthDip = badgeVisible ? Math.Max(widthDip, RecentAppWindowHalfWidth * 2) : widthDip;
            int w = Math.Max(1, (int)Math.Round(windowWidthDip * _scale));
            int h = Math.Max(1, (int)Math.Round(heightDip * _scale));

            if (w != _currentWindowWidth || h != _currentWindowHeight)
            {
                _currentWindowWidth = w;
                _currentWindowHeight = h;
                _appWindow.MoveAndResize(new RectInt32(_windowCenterX - w / 2, _windowTopY, w, h));
            }

            int radius = (int)Math.Round(radiusDip * _scale);
            int islandW = Math.Max(1, (int)Math.Round(widthDip * _scale));
            int islandH = Math.Max(1, (int)Math.Round(heightDip * _scale));
            int left = (w - islandW) / 2;
            int top = (h - islandH) / 2;
            IntPtr hRgn = CreateRoundRectRgn(left, top, left + islandW + 1, top + islandH + 1, radius * 2, radius * 2);
            if (hRgn == IntPtr.Zero)
            {
                return;
            }

            if (badgeVisible)
            {
                int badge = (int)Math.Round(RecentAppBadgeSize * _scale);
                int badgeLeft = (w / 2) + (int)Math.Round(RecentAppBadgeLeft * _scale);
                int badgeTop = (h - badge) / 2;
                IntPtr badgeRgn = CreateRoundRectRgn(badgeLeft, badgeTop, badgeLeft + badge + 1, badgeTop + badge + 1, badge, badge);
                if (badgeRgn != IntPtr.Zero)
                {
                    CombineRgn(hRgn, hRgn, badgeRgn, RGN_OR);
                    DeleteObject(badgeRgn);
                }
            }

            if (SetWindowRgn(_hwnd, hRgn, true) == 0)
            {
                DeleteObject(hRgn);
            }
        }

        private void ApplyBorderlessWindowStyle()
        {
            int style = GetWindowLong(_hwnd, GWL_STYLE);
            style &= ~(WS_CAPTION | WS_THICKFRAME | WS_BORDER | WS_DLGFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
            style |= WS_POPUP;
            SetWindowLong(_hwnd, GWL_STYLE, style);
            SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

            var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(_hwnd, ref margins);

            int corner = DWMWCP_DONOTROUND;
            DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
            int borderColor = DWMWA_COLOR_NONE;
            DwmSetWindowAttribute(_hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));
        }

        private void CollapsedContent_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            BeginDrag((UIElement)sender, e);
        }

        private void DragHeader_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            BeginDrag((UIElement)sender, e);
        }

        private void BeginDrag(UIElement element, PointerRoutedEventArgs e)
        {
            _dragElement = element;
            _dragMoved = false;
            _isDragging = true;
            GetCursorPos(out _dragStartCursor);
            _dragStartWindow = _appWindow.Position;
            _hoverTimer.Stop();
            _collapseTimer.Stop();
            element.CapturePointer(e.Pointer);
            e.Handled = true;
        }

        private void DragArea_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_dragElement is null)
            {
                return;
            }

            GetCursorPos(out POINT pt);
            int dx = pt.X - _dragStartCursor.X;
            int dy = pt.Y - _dragStartCursor.Y;
            if (!_dragMoved && Math.Abs(dx) + Math.Abs(dy) > 4)
            {
                _dragMoved = true;
            }

            if (_dragMoved)
            {
                int x = _dragStartWindow.X + dx;
                int y = _dragStartWindow.Y + dy;
                _appWindow.Move(new PointInt32(x, y));
                _windowCenterX = x + _currentWindowWidth / 2;
                _windowTopY = y;
            }
        }

        private void CollapsedContent_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            bool wasMoved = _dragMoved;
            EndDrag(e);
            if (!wasMoved)
            {
                Expand();
            }
        }

        private void DragHeader_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            EndDrag(e);
        }

        private void DragArea_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            EndDrag(e);
        }

        private void EndDrag(PointerRoutedEventArgs e)
        {
            var element = _dragElement;
            if (element is null)
            {
                return;
            }

            _dragElement = null;
            element.ReleasePointerCapture(e.Pointer);
            _dragMoved = false;
            _isDragging = false;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int Left;
            public int Right;
            public int Top;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint Low;
            public uint High;
            public ulong ToUInt64() => ((ulong)High << 32) | Low;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("gdi32.dll")]
        private static extern int CombineRgn(IntPtr hrgnDst, IntPtr hrgnSrc1, IntPtr hrgnSrc2, int iMode);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

        [DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int MultiByteToWideChar(uint codePage, uint flags, byte[] multiByteStr, int multiByteCount, char[]? wideCharStr, int wideCharCount);

        [StructLayout(LayoutKind.Sequential)]
        private struct PDH_FMT_COUNTERVALUE
        {
            public uint CStatus;
            public double DoubleValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PDH_FMT_COUNTERVALUE_ITEM
        {
            public IntPtr Name;
            public PDH_FMT_COUNTERVALUE Value;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")]
        private static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
        private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);

        [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterValue")]
        private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out PDH_FMT_COUNTERVALUE value);
    }
}
