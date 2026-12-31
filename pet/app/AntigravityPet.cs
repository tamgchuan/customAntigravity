using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AntigravityPet
{
    public enum PetState
    {
        Idle = 0,
        Running = 1,
        Ready = 2,
        Blocked = 3,
        NeedsInput = 4,
        BackgroundRunning = 5
    }

    public enum TransientAction
    {
        None,
        Wave,
        Jump,
        Walk
    }

    public class PetConfig
    {
        public bool Enabled { get; set; }
        public string Skin { get; set; }
        public double Left { get; set; }
        public double Top { get; set; }
        public bool Topmost { get; set; }
        public string BubbleMode { get; set; } // always | alerts | off
        public string BubbleStyle { get; set; } // simple | detailed
        public string PinnedConversationId { get; set; }
        public int ReadyTimeoutSec { get; set; } // 0 = never auto-hide, default 30s
        public bool SnapToAgy { get; set; }
        public bool AutoSwitchByModel { get; set; }
        public bool HideOnFullscreen { get; set; }
        public bool BubbleApproval { get; set; }
        public string Accessory { get; set; }    // none | slot1 | slot2 | slot3 | slot4 | surprise
        public bool AccessoriesStarUnlocked { get; set; }
        public List<string> SurpriseCurrentPair { get; set; }
        public int SurpriseCountdown { get; set; }
        public bool SurprisePackGenerated { get; set; }
        public List<string> UserStarterAccessories { get; set; }
        public double Scale { get; set; }       // 0.33 ~ 3.0 (default 1.0)
        public bool AutoWalk { get; set; }
        public bool EyeFollow { get; set; }
        public bool BoredomIdle { get; set; }
        public bool KeyMouseInteract { get; set; }
        public bool AutoStartOnBoot { get; set; }
        public bool CheckUpdatesOnStartup { get; set; }
        public bool SoundAlert { get; set; }
        public string Language { get; set; }           // auto | en | zh
        public string AgyDetectedLocale { get; set; }
        public int CompletedTasksCount { get; set; }
        public int ToolCallsCount { get; set; }

        public PetConfig()
        {
            Enabled = true;
            Skin = "cyber-fox";
            Left = -1;
            Top = -1;
            Topmost = true;
            BubbleMode = "always";
            BubbleStyle = "simple";
            PinnedConversationId = "";
            ReadyTimeoutSec = 30;
            SnapToAgy = false;
            AutoSwitchByModel = true;
            HideOnFullscreen = true;
            BubbleApproval = false;
            Accessory = "none";
            AccessoriesStarUnlocked = false;
            SurpriseCurrentPair = new List<string>();
            SurpriseCountdown = 0;
            SurprisePackGenerated = false;
            UserStarterAccessories = new List<string>();
            Scale = 1.0;
            AutoWalk = true;
            EyeFollow = true;
            BoredomIdle = true;
            KeyMouseInteract = true;
            AutoStartOnBoot = true;
            CheckUpdatesOnStartup = true;
            SoundAlert = false;
            Language = "auto";
            AgyDetectedLocale = "";
            CompletedTasksCount = 0;
            ToolCallsCount = 0;
        }
    }

    public class PetPack
    {
        public string Id;
        public string DisplayName;
        public string Description;
        public string FolderPath;
        public int SpriteVersion;
        public Color ThemeColor = Color.FromRgb(56, 189, 248);
        public Dictionary<string, string> Sounds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string SpritesheetPath;
        public string IdleImagePath;
        public bool HasFolderFrames;
        public bool AssetsLoaded;
        public bool IsCustom;

        public List<BitmapSource>[] Rows = new List<BitmapSource>[9];
        public List<BitmapSource> LookFrames = new List<BitmapSource>();

        public void UnloadAssets()
        {
            if (Rows != null)
            {
                for (int r = 0; r < Rows.Length; r++)
                {
                    if (Rows[r] != null) Rows[r].Clear();
                }
            }
            if (LookFrames != null) LookFrames.Clear();
            AssetsLoaded = false;
        }
    }

    public class PendingApproval
    {
        public string Id;
        public string ConversationId;
        public string ToolName;
        public string Summary;
        public string Decision = "ask";
        public ManualResetEventSlim WaitHandle = new ManualResetEventSlim(false);
    }

    public class TaskItem
    {
        public string ConversationId;
        public string ParentConversationId;
        public string Title;
        public PetState State;
        public bool IsBackground;
        public bool IsPersistentDaemon;
        public bool SeenParentStop;
        public int TtlSec;
        public string InputHash;
        public string Message;
        public string MessageEn;
        public string ToolPhase;
        public DateTime UpdatedAt;
    }

    public class RecentConversation
    {
        public string ConversationId;
        public string Title;
        public string State;
        public string UpdatedAt;
    }

    public class PetWindow : Window
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);
        [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT lpPoint);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
        [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int pquns);
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);
        [DllImport("shcore.dll")] private static extern int SetProcessDpiAwareness(int value);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, out RAWINPUTHEADER pData, ref uint pcbSize, uint cbSizeHeader);

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_FRAMECHANGED = 0x0020;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const int SW_RESTORE = 9;
        private const int SW_SHOW = 5;
        private const int PORT = 47821;
        private const int WM_DISPLAYCHANGE = 0x007E;
        private const int WM_DPICHANGED = 0x02E0;
        private const int WM_HOTKEY = 0x0312;
        private const int WM_INPUT = 0x00FF;
        private const uint RIDEV_REMOVE = 0x00000001;
        private const uint RIDEV_INPUTSINK = 0x00000100;
        private const uint RID_HEADER = 0x10000005;
        private const uint RIM_TYPEKEYBOARD = 1;
        private const int HOTKEY_ID = 0xA970;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_WIN = 0x0008;
        private const uint MOD_NOREPEAT = 0x4000;
        private const uint VK_P = 0x50;

        private const double BaseWidth = 236.0;
        private const double BaseHeight = 220.0;
        private const double BaseSpriteBox = 136.0;

        private readonly Grid _rootGrid;
        private readonly Grid _bubbleHost;
        private readonly Ellipse _bubbleTailDotBig;
        private readonly Ellipse _bubbleTailDotSmall;
        private readonly StackPanel _bubbleCloudPanel;
        private readonly Border _stackBack2;
        private readonly Border _stackBack1;
        private readonly Border _bubbleBorder;
        private readonly Image _bubbleAccIcon;
        private readonly TextBlock _bubbleText;
        private readonly Dictionary<string, BitmapSource> _accIconCache = new Dictionary<string, BitmapSource>();
        private string _unlockedBannerAcc = "";
        private DateTime _unlockedBannerShownAt = DateTime.MinValue;
        private readonly StackPanel _expandedStackPanel;
        private readonly DispatcherTimer _bubbleCollapseTimer;
        private bool _bubbleExpanded = false;
        private double _baseWindowHeight = BaseHeight;
        private readonly Grid _stageGrid;
        private readonly Ellipse _statusHalo;
        private readonly Ellipse _floorShadow;
        private readonly Image _spriteImage;
        private readonly Dictionary<string, BitmapSource> _composedFrameCache = new Dictionary<string, BitmapSource>();
        private readonly ScaleTransform _facingScale;
        private readonly ScaleTransform _animScale;
        private readonly ScaleTransform _dragScale;
        private readonly RotateTransform _animRotate;
        private readonly RotateTransform _dragRotate;
        private readonly TranslateTransform _animTranslate;
        private double _dragTargetAngle = 0;
        private double _dragCurrentAngle = 0;
        private double _lastDragScreenX = 0;
        private double _animTimeSec = 0;
        private double _bounceElapsedSec = -1.0;
        private bool _bounceWithHop = false;
        private bool _flipX = false;

        private double _overlayElapsedSec = -1.0;
        private double _overlayDurationSec = 1.6;
        private bool _overlayDriftUp = true;

        private enum BoredomTier { Normal = 0, MildBored = 1, Sleeping = 2, WakeUp = 3 }
        private BoredomTier _boredomTier = BoredomTier.Normal;
        private DateTime _idleActivityAt = DateTime.UtcNow;
        private DateTime _nextBoredActionAt = DateTime.UtcNow.AddSeconds(24);
        private DateTime _nextSleepZzzAt = DateTime.UtcNow;
        private DateTime _nextBgMoonAt = DateTime.UtcNow;
        private double _wakeUpLeftSec = 0.0;
        private double _lookAroundLeftSec = 0.0;
        private bool _boredLookFlipX = false;

        private bool _rawKeyboardRegistered = false;
        private readonly Queue<DateTime> _keyWindow = new Queue<DateTime>();
        private DateTime _lastKeyAt = DateTime.MinValue;
        private DateTime _lastStarAt = DateTime.MinValue;
        private double _typingTapPulse = 0.0;
        private int _typingTapSign = 1;
        private DateTime _lastMouseFlipAt = DateTime.MinValue;
        private bool _mouseFlipX = false;
        private readonly TextBlock _fallbackLabel;
        private readonly Border _badgeBorder;
        private readonly TextBlock _badgeText;
        private readonly Border _overlayBorder;
        private readonly TextBlock _overlayText;
        private readonly TranslateTransform _overlayTranslate;
        private readonly Canvas _dizzyCanvas;
        private readonly ScaleTransform _dizzyScale;
        private readonly Polygon[] _dizzyStars = new Polygon[3];
        private readonly TranslateTransform[] _dizzyStarPos = new TranslateTransform[3];
        private readonly ScaleTransform[] _dizzyStarScale = new ScaleTransform[3];
        private readonly RotateTransform[] _dizzyStarRot = new RotateTransform[3];
        private double _dizzyLeftSec = 0.0;
        private double _dizzyAngle = 0.0;

        // ================= 骑狗 60 FPS 分层骨骼系统 =================
        private Grid _ridingRigGrid;              // 分层容器（与 _spriteImage 共享整体变换）
        private readonly Dictionary<string, Image> _rigParts = new Dictionary<string, Image>();
        private readonly Dictionary<string, RotateTransform> _rigRot = new Dictionary<string, RotateTransform>();
        private readonly Dictionary<string, TranslateTransform> _rigTr = new Dictionary<string, TranslateTransform>();
        private bool _rigActive = false;           // 骨骼模式开关（骑狗皮肤 + parts 存在）
        private double _rigPhase = 0.0;            // 腿部摆动相位
        private double _blinkTimer = 2.0;          // 眨眼倒计时
        private double _blinkSec = 0.0;            // 眨眼持续时间
        private double _pettingHappySec = 0.0;     // 摸头开心剩余时间
        private double _zoomiesSec = 0.0;          // 撒欢剩余时间
        private double _jellyAmp = 0.0;            // Q 弹果冻挤压振幅
        private double _jellyPhase = 0.0;          // Q 弹果冻相位
        private double _interactTextSec = 0.0;     // 互动临时台词剩余秒数
        private string _interactText = null;       // 互动临时台词内容
        private DateTime _lastPetSpeechAt = DateTime.MinValue;
        private double _lastPetX = 0.0;            // 摸头追踪：上次鼠标 X
        private double _petDistance = 0.0;         // 摸头累积移动距离
        private int _petDirection = 0;             // 摸头方向（1 右 -1 左）
        private int _petStrokeCount = 0;           // 摸头来回次数
        private readonly List<TextBlock> _fxParticles = new List<TextBlock>();
        private readonly List<double> _fxVel = new List<double>();
        private readonly List<double> _fxLife = new List<double>();
        private readonly List<double> _fxSway = new List<double>();
        private readonly Random _fxRand = new Random();
        private Canvas _fxCanvas;                  // 粒子特效层

        private readonly DispatcherTimer _animTimer;
        private readonly DispatcherTimer _behaviorTimer;
        private readonly DispatcherTimer _autoIdleTimer;
        private readonly DispatcherTimer _mouseFollowTimer;
        private readonly DispatcherTimer _windowFollowTimer;
        private readonly DispatcherTimer _toolDebounceTimer;
        private readonly DispatcherTimer _toolIdleGapTimer;
        private DateTime _lastToolDisplayAt = DateTime.MinValue;
        private string _pendingToolConvId = "";
        private string _pendingToolMsg = "";
        private string _pendingToolMsgEn = "";
        private string _pendingToolTitle = "";
        private bool _pendingToolIsCall = false;
        private const int ToolMinDisplayMs = 350;
        private const int ToolIdleGapMs = 1200;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly Random _rng = new Random();
        private readonly DateTime _sessionStart = DateTime.Now;

        private readonly Dictionary<string, PetPack> _packs = new Dictionary<string, PetPack>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, TaskItem> _tasks = new Dictionary<string, TaskItem>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _lastTurnStartAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> _lastTurnIsWakeup = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _lastTurnInputHash = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<RecentConversation> _recentConversations = new List<RecentConversation>();
        private readonly List<PendingApproval> _pendingApprovals = new List<PendingApproval>();
        private readonly object _approvalLock = new object();
        private bool _hiddenByFullscreen = false;
        private bool _fullscreenPeekActive = false;
        private double _savedNormalLeft = -1;
        private double _savedNormalTop = -1;
        private string _dockSide = "";
        private bool _dockPeekOut = false;
        private DateTime _dockHoverLastSeen = DateTime.MinValue;
        private DateTime _dockIgnoreHoverUntil = DateTime.MinValue;
        private DispatcherTimer _singleClickTimer;
        private bool _isDoubleClickGesture = false;
        private string _pendingSingleConvId = "";
        private string _pendingSingleTitle = "";
        private Border _approvalBar;
        private TextBlock _btnAllowText;
        private TextBlock _btnDenyText;
        private StackPanel _bubbleWrapperPanel;

        // ================= 随模型切换形象 + 思考强度表情 + 伴生牵绳小宠 =================
        private string _lastDetectedModel = "";
        private DateTime _lastModelPollUtc = DateTime.MinValue;
        private string _companionSkin = "";          // 当前伴生小宠皮肤 id（空 = 无）
        private DateTime _executorSeenAtUtc = DateTime.MinValue; // 最后一次看到执行器模型的时间
        private Window _companionWindow;              // 伴生小宠窗口（含牵引绳）
        private System.Windows.Controls.Image _companionImage;
        private System.Windows.Shapes.Path _leashPath;
        private DispatcherTimer _companionTimer;      // 50ms 伴生动画/跟随定时器
        private double _companionPhase = 0.0;         // 弹跳相位
        private Border _effortBadge;                  // 思考强度徽章
        private TextBlock _effortBadgeText;
        private string _effortLevel = "medium";       // low|medium|high|max
        private Border _companionBubbleBorder;        // 伴生小宠云朵气泡
        private TextBlock _companionBubbleText;
        private StackPanel _companionBubblePanel;
        private Ellipse _companionTailDot1;
        private Ellipse _companionTailDot2;
        private StackPanel _companionTailPanel;
        private ScaleTransform _companionFacingScale;  // 小宠随主宠转身翻转
        private RotateTransform _companionWagRotate;   // 摇尾身体轻摆（尾巴动画由皮肤自带尾巴+身体轻摆呈现）
        private string _availableUpdateVersion = "";
        private string _availableUpdateUrl = "";
        private string _availableUpdateZipUrl = "";
        private DateTime _updatePromptShownAt = DateTime.MinValue;
        private bool _isUpdatingSelf = false;
        private string _selfUpdateStatusMsg = "";

        private HttpListener _listener;
        private Thread _httpThread;
        private string _httpToken = "";
        private volatile bool _isClosing = false;
        private bool _sawAntigravityProcess = false;
        private int _agyMissingTicks = 0;

        private HwndSource _hwndSource;

        private PetConfig _config;
        private readonly string _configPath;
        private readonly string _pluginPetsDir;
        private readonly string _userPetsDir;
        private readonly string _exePath;

        private PetPack _currentPack;
        private PetState _state = PetState.Idle;
        private string _statusMessage = "";
        private string _activeConversationId = "default";
        private string _lastConversationId = "default";
        private string _activeTitle = "";

        private TransientAction _transient = TransientAction.None;
        private int _transientFramesLeft = 0;
        private DateTime _lastWaveAt = DateTime.MinValue;
        private DateTime _nextWalkAt = DateTime.Now.AddSeconds(16);
        private double _walkTargetLeft = 0;
        private int _walkDir = 1;

        private int _animFrame = 0;
        private double _animTickAcc = 0;

        private bool _isDragging = false;
        private bool _movedDuringDrag = false;
        private bool _lastDragWasTouch = false;
        private bool _suppressDockedHoverUntilCursorMoves = false;
        private bool _requireHoverExitBeforePeek = false;
        private bool _dockHoverAnchorNeedsCapture = false;
        private Point _dockTouchReleaseCursorPos;
        private int _activeTouchId = -1;
        private DateTime _lastTouchTapAt = DateTime.MinValue;
        private Point _dragStartScreen;
        private Point _dragStartWindow;

        public PetWindow()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string cfgDir = System.IO.Path.Combine(appData, "AntigravityPet");
            Directory.CreateDirectory(cfgDir);
            _configPath = System.IO.Path.Combine(cfgDir, "config.json");
            _config = LoadConfig();
            _config.Enabled = true;

            _exePath = Process.GetCurrentProcess().MainModule.FileName;
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            _pluginPetsDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(exeDir, "..", "pets"));
            _userPetsDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".antigravity-pet", "pets");

            Title = "Antigravity Pet";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = _config.Topmost;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            SyncAutoStartRegistry(_config.AutoStartOnBoot);
            SaveConfig();

            _rootGrid = new Grid { Background = Brushes.Transparent };
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = _rootGrid;

            // 顶部可点击居中聊天框气泡（支持简易单气泡 & 详细堆叠展开模式）
            _bubbleHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = Brushes.Transparent,
                Margin = new Thickness(4, 4, 4, -2)
            };
            Grid.SetRow(_bubbleHost, 0);
            _rootGrid.Children.Add(_bubbleHost);

            _stackBack2 = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(228, 30, 41, 59)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(210, 148, 163, 184)),
                BorderThickness = new Thickness(2.0),
                CornerRadius = new CornerRadius(16),
                SnapsToDevicePixels = true,
                Height = 26,
                MinWidth = 100,
                Margin = new Thickness(0, 0, 0, 12),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _bubbleHost.Children.Add(_stackBack2);

            _stackBack1 = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(240, 23, 33, 52)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(230, 56, 189, 248)),
                BorderThickness = new Thickness(2.0),
                CornerRadius = new CornerRadius(16),
                SnapsToDevicePixels = true,
                Height = 26,
                MinWidth = 114,
                Margin = new Thickness(0, 0, 0, 6),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _bubbleHost.Children.Add(_stackBack1);

            _bubbleAccIcon = new Image
            {
                Width = 20,
                Height = 20,
                Margin = new Thickness(0, 0, 6, 0),
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            RenderOptions.SetBitmapScalingMode(_bubbleAccIcon, BitmapScalingMode.NearestNeighbor);

            _bubbleText = new TextBlock
            {
                Text = "",
                Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.None,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 208
            };
            var bubbleHeaderRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            bubbleHeaderRow.Children.Add(_bubbleAccIcon);
            bubbleHeaderRow.Children.Add(_bubbleText);
            _bubbleWrapperPanel = new StackPanel { Orientation = Orientation.Vertical };
            _bubbleWrapperPanel.Children.Add(bubbleHeaderRow);

            _approvalBar = new Border
            {
                Margin = new Thickness(0, 5, 0, 0),
                Visibility = Visibility.Collapsed
            };
            var appRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var btnAllow = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(230, 16, 185, 129)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(110, 231, 183)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                Child = (_btnAllowText = new TextBlock { Text = T("✓ 允许", "✓ Allow"), Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Consolas, Microsoft YaHei UI") })
            };
            var btnDeny = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(230, 239, 68, 68)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(252, 165, 165)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(8, 2, 8, 2),
                Cursor = Cursors.Hand,
                Child = (_btnDenyText = new TextBlock { Text = T("✕ 拒绝", "✕ Deny"), Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Consolas, Microsoft YaHei UI") })
            };
            btnAllow.MouseLeftButtonUp += (s, e) => { e.Handled = true; ResolveCurrentApproval("allow"); };
            btnDeny.MouseLeftButtonUp += (s, e) => { e.Handled = true; ResolveCurrentApproval("deny"); };
            appRow.Children.Add(btnAllow);
            appRow.Children.Add(btnDeny);
            _approvalBar.Child = appRow;
            _bubbleWrapperPanel.Children.Add(_approvalBar);

            _bubbleBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(245, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 56, 189, 248)),
                BorderThickness = new Thickness(1.8),
                CornerRadius = new CornerRadius(18),
                SnapsToDevicePixels = true,
                Padding = new Thickness(14, 7, 14, 7),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = _bubbleWrapperPanel,
                Visibility = Visibility.Hidden,
                IsHitTestVisible = true,
                Cursor = Cursors.Hand,
                ToolTip = T("点击打开对应 Antigravity 对话", "Click to open active Antigravity chat"),
                Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Direction = 270, Color = Color.FromRgb(139, 92, 246), Opacity = 0.45 }
            };

            // 云朵思考泡尾巴：两颗渐小圆点指向下方宠物（绑定主气泡显隐与配色，自动同步）
            _bubbleTailDotBig = new Ellipse
            {
                Width = 9, Height = 9, StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 3, 0, 0),
                IsHitTestVisible = false
            };
            _bubbleTailDotSmall = new Ellipse
            {
                Width = 5.5, Height = 5.5, StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(8, 2, 0, 2),
                IsHitTestVisible = false
            };
            var tailPanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false
            };
            tailPanel.Children.Add(_bubbleTailDotBig);
            tailPanel.Children.Add(_bubbleTailDotSmall);
            _bubbleTailDotBig.SetBinding(Ellipse.FillProperty, new System.Windows.Data.Binding("Background") { Source = _bubbleBorder });
            _bubbleTailDotBig.SetBinding(Ellipse.StrokeProperty, new System.Windows.Data.Binding("BorderBrush") { Source = _bubbleBorder });
            _bubbleTailDotBig.SetBinding(Ellipse.VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = _bubbleBorder });
            _bubbleTailDotSmall.SetBinding(Ellipse.FillProperty, new System.Windows.Data.Binding("Fill") { Source = _bubbleTailDotBig });
            _bubbleTailDotSmall.SetBinding(Ellipse.StrokeProperty, new System.Windows.Data.Binding("Stroke") { Source = _bubbleTailDotBig });
            _bubbleTailDotSmall.SetBinding(Ellipse.VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = _bubbleTailDotBig });

            // 云朵气泡容器：主气泡 + 尾巴整体垂直排列
            _bubbleCloudPanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false
            };
            _bubbleCloudPanel.Children.Add(_bubbleBorder);
            _bubbleCloudPanel.Children.Add(tailPanel);
            _bubbleHost.Children.Add(_bubbleCloudPanel);

            _expandedStackPanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Visibility = Visibility.Collapsed
            };
            _bubbleHost.Children.Add(_expandedStackPanel);

            _bubbleCollapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            _bubbleCollapseTimer.Tick += (s, e) =>
            {
                _bubbleCollapseTimer.Stop();
                if (_bubbleExpanded && !_bubbleHost.IsMouseOver)
                {
                    _bubbleExpanded = false;
                    UpdateVisualState();
                }
            };
            _bubbleHost.MouseEnter += (s, e) =>
            {
                _bubbleCollapseTimer.Stop();
                if (IsDetailedStyle() && _tasks.Count > 0 && !_bubbleExpanded)
                {
                    _bubbleExpanded = true;
                    UpdateVisualState();
                }
            };
            _bubbleHost.MouseLeave += (s, e) =>
            {
                if (_bubbleExpanded)
                {
                    _bubbleCollapseTimer.Stop();
                    _bubbleCollapseTimer.Start();
                }
            };

            // 下方角色舞台
            _stageGrid = new Grid
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 6),
                ClipToBounds = false
            };
            Grid.SetRow(_stageGrid, 1);
            _rootGrid.Children.Add(_stageGrid);

            _statusHalo = new Ellipse
            {
                Width = 116,
                Height = 116,
                Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _stageGrid.Children.Add(_statusHalo);

            _floorShadow = new Ellipse
            {
                Width = 74,
                Height = 14,
                Fill = new SolidColorBrush(Color.FromArgb(65, 15, 23, 42)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 4),
                IsHitTestVisible = false
            };
            _stageGrid.Children.Add(_floorShadow);

            _facingScale = new ScaleTransform(1.0, 1.0);
            _animScale = new ScaleTransform(1.0, 1.0);
            _dragScale = new ScaleTransform(1.0, 1.0);
            _animRotate = new RotateTransform(0.0);
            _dragRotate = new RotateTransform(0.0);
            _animTranslate = new TranslateTransform(0.0, 0.0);

            var spriteTransforms = new TransformGroup();
            spriteTransforms.Children.Add(_facingScale);
            spriteTransforms.Children.Add(_animScale);
            spriteTransforms.Children.Add(_dragScale);
            spriteTransforms.Children.Add(_animRotate);
            spriteTransforms.Children.Add(_dragRotate);
            spriteTransforms.Children.Add(_animTranslate);

            _spriteImage = new Image
            {
                Width = BaseSpriteBox,
                Height = BaseSpriteBox,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = false,
                UseLayoutRounding = false,
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = spriteTransforms
            };
            // 使用硬件加速高质量重采样抗锯齿（兼顾极低性能开销与旋转/缩放平滑度）
            RenderOptions.SetBitmapScalingMode(_spriteImage, BitmapScalingMode.HighQuality);
            RenderOptions.SetEdgeMode(_spriteImage, EdgeMode.Unspecified);
            _stageGrid.Children.Add(_spriteImage);

            // ============ 骑狗 60 FPS 分层骨骼容器（与 _spriteImage 共享整体变换） ============
            BuildRidingRig(spriteTransforms);

            // ============ 粒子特效层（最顶层，不拦截鼠标） ============
            _fxCanvas = new Canvas { IsHitTestVisible = false };
            _stageGrid.Children.Add(_fxCanvas);

            _fallbackLabel = new TextBlock
            {
                Text = "🐾",
                FontSize = 48,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _stageGrid.Children.Add(_fallbackLabel);

            _badgeBorder = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = Brushes.DodgerBlue,
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8, 8, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = 0.4 }
            };
            _badgeText = new TextBlock
            {
                Text = "⚡",
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _badgeBorder.Child = _badgeText;
            _stageGrid.Children.Add(_badgeBorder);

            _overlayTranslate = new TranslateTransform(0, 0);
            _overlayBorder = new Border
            {
                Padding = new Thickness(5, 1, 5, 2),
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromArgb(225, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(200, 148, 163, 184)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 0, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                RenderTransform = _overlayTranslate
            };
            _overlayText = new TextBlock
            {
                Text = "Zzz",
                Foreground = new SolidColorBrush(Color.FromRgb(186, 230, 253)),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _overlayBorder.Child = _overlayText;
            _stageGrid.Children.Add(_overlayBorder);

            _dizzyScale = new ScaleTransform(1.0, 1.0);
            _dizzyCanvas = new Canvas
            {
                Width = 84,
                Height = 30,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -4, 0, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _dizzyScale
            };
            var dizzyRing = new Ellipse
            {
                Width = 64,
                Height = 16,
                Stroke = new SolidColorBrush(Color.FromArgb(165, 250, 204, 21)),
                StrokeThickness = 1.6,
                StrokeDashArray = new DoubleCollection { 3.0, 2.5 },
                IsHitTestVisible = false
            };
            Canvas.SetLeft(dizzyRing, 10);
            Canvas.SetTop(dizzyRing, 7);
            _dizzyCanvas.Children.Add(dizzyRing);

            var starPts = new PointCollection
            {
                new Point(0, -7.5), new Point(2.1, -2.1),
                new Point(7.5, 0), new Point(2.1, 2.1),
                new Point(0, 7.5), new Point(-2.1, 2.1),
                new Point(-7.5, 0), new Point(-2.1, -2.1)
            };
            for (int i = 0; i < 3; i++)
            {
                _dizzyStarScale[i] = new ScaleTransform(1.0, 1.0);
                _dizzyStarRot[i] = new RotateTransform(0.0);
                _dizzyStarPos[i] = new TranslateTransform(42, 15);
                var tg = new TransformGroup();
                tg.Children.Add(_dizzyStarScale[i]);
                tg.Children.Add(_dizzyStarRot[i]);
                tg.Children.Add(_dizzyStarPos[i]);

                var star = new Polygon
                {
                    Points = starPts,
                    Fill = new SolidColorBrush(Color.FromRgb(250, 204, 21)),
                    Stroke = new SolidColorBrush(Color.FromRgb(254, 249, 195)),
                    StrokeThickness = 1.1,
                    RenderTransform = tg,
                    IsHitTestVisible = false,
                    Effect = new DropShadowEffect { Color = Color.FromRgb(245, 158, 11), BlurRadius = 6, ShadowDepth = 0, Opacity = 0.85 }
                };
                _dizzyStars[i] = star;
                _dizzyCanvas.Children.Add(star);
            }
            _stageGrid.Children.Add(_dizzyCanvas);

            ReloadPetPacks();
            ApplyScale(_config.Scale, false);
            RestoreWindowPosition();

            try { HideCompanion(); } catch { }

            SetupMouseEvents();
            EnsureEffortBadge();
            RebuildContextMenu();

            SourceInitialized += OnSourceInitialized;
            Closing += OnWindowClosing;

            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _animTimer.Tick += OnAnimTick;
            _animTimer.Start();

            _behaviorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _behaviorTimer.Tick += OnBehaviorTick;
            _behaviorTimer.Start();

            _mouseFollowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _mouseFollowTimer.Tick += OnMouseFollowTick;
            if (_config.EyeFollow) _mouseFollowTimer.Start();

            // 窗口跟随：200ms 平滑跟随 Antigravity 主窗口
            _windowFollowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _windowFollowTimer.Tick += OnWindowFollowTick;
            _windowFollowTimer.Start();

            // 任务完成后气泡保留 5 分钟，确保用户随时点击聊天框跳转对话
            _autoIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(300) };
            _autoIdleTimer.Tick += (s, e) =>
            {
                if (_state == PetState.Ready)
                {
                    ClearReminderTasks();
                }
            };

            _toolDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ToolMinDisplayMs) };
            _toolDebounceTimer.Tick += (s, e) =>
            {
                _toolDebounceTimer.Stop();
                if (!string.IsNullOrEmpty(_pendingToolConvId))
                {
                    string cid = _pendingToolConvId;
                    string pMsg = _pendingToolMsg;
                    string pMsgEn = _pendingToolMsgEn;
                    string pTitle = _pendingToolTitle;
                    bool pIsCall = _pendingToolIsCall;
                    _pendingToolConvId = "";
                    _lastToolDisplayAt = DateTime.Now;
                    TaskItem existingBg;
                    bool isBg = _tasks.TryGetValue(cid, out existingBg) && existingBg.IsBackground;
                    string pCid = existingBg != null ? existingBg.ParentConversationId : "";
                    ApplyTaskStateCore(cid, isBg ? PetState.BackgroundRunning : PetState.Running, pMsg, pTitle, pIsCall, pMsgEn, "start", isBg, pCid);
                }
            };

            _toolIdleGapTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ToolIdleGapMs) };
            _toolIdleGapTimer.Tick += (s, e) =>
            {
                _toolIdleGapTimer.Stop();
                bool updated = false;
                foreach (var kv in _tasks)
                {
                    if ((kv.Value.State == PetState.Running || kv.Value.State == PetState.BackgroundRunning) && kv.Value.ToolPhase == "end")
                    {
                        kv.Value.Message = "正在思考";
                        kv.Value.MessageEn = "Thinking";
                        kv.Value.ToolPhase = "thinking";
                        updated = true;
                    }
                }
                if (updated) RecomputeEffectiveState();
            };

            StartHttpServer();
            UpdateVisualState();
            RenderCurrentFrame();
            UpdateAccessoryVisual();
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
                ApplyTopmost(_config.Topmost, true);
            }
            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
                if (!RegisterHotKey(hwnd, HOTKEY_ID, MOD_WIN | MOD_ALT | MOD_NOREPEAT, VK_P))
                {
                    RegisterHotKey(hwnd, HOTKEY_ID, MOD_WIN | MOD_ALT, VK_P);
                }
            }
            try { SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged; } catch { }
            SyncKeyMouseListeners();
            SyncEyeFollowListener();
            ApplyScale(_config.Scale, false);
            EnsureInsideScreenBounds(false);
            if (_config.CheckUpdatesOnStartup) CheckGitHubReleaseAsync();
        }

        private void SyncKeyMouseListeners()
        {
            if (_config.KeyMouseInteract)
            {
                RegisterRawKeyboard();
            }
            else
            {
                UnregisterRawKeyboard();
                _keyWindow.Clear();
                _lastKeyAt = DateTime.MinValue;
            }
        }

        private void SyncEyeFollowListener()
        {
            if (_config.EyeFollow)
            {
                if (_mouseFollowTimer != null && !_mouseFollowTimer.IsEnabled) _mouseFollowTimer.Start();
            }
            else
            {
                if (_mouseFollowTimer != null && _mouseFollowTimer.IsEnabled) _mouseFollowTimer.Stop();
                _mouseFlipX = false;
            }
        }

        private void RegisterRawKeyboard()
        {
            if (_rawKeyboardRegistered) return;
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;
                var rid = new RAWINPUTDEVICE[]
                {
                    new RAWINPUTDEVICE
                    {
                        usUsagePage = 0x01,
                        usUsage = 0x06,
                        dwFlags = RIDEV_INPUTSINK,
                        hwndTarget = hwnd
                    }
                };
                if (RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))))
                {
                    _rawKeyboardRegistered = true;
                }
            }
            catch { }
        }

        private void UnregisterRawKeyboard()
        {
            if (!_rawKeyboardRegistered) return;
            try
            {
                var rid = new RAWINPUTDEVICE[]
                {
                    new RAWINPUTDEVICE
                    {
                        usUsagePage = 0x01,
                        usUsage = 0x06,
                        dwFlags = RIDEV_REMOVE,
                        hwndTarget = IntPtr.Zero
                    }
                };
                RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
            }
            catch { }
            _rawKeyboardRegistered = false;
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (_isClosing) return;
            try
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ApplyScale(_config.Scale, false);
                    EnsureInsideScreenBounds(true);
                }));
            }
            catch { }
        }

        private void ApplyTopmost(bool topmost, bool frameChanged = false)
        {
            _config.Topmost = topmost;
            if (topmost && Topmost)
            {
                Topmost = false;
            }
            Topmost = topmost;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE;
                if (frameChanged) flags |= SWP_FRAMECHANGED;
                if (IsVisible) flags |= SWP_SHOWWINDOW;
                SetWindowPos(hwnd, topmost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, flags);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID)
            {
                ToggleVisibility();
                handled = true;
            }
            else if (msg == WM_INPUT && _config.KeyMouseInteract && !_isClosing)
            {
                try
                {
                    uint headerSize = (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER));
                    uint size = headerSize;
                    RAWINPUTHEADER hdr;
                    // 仅读取 RAWINPUTHEADER 验证设备类型，绝不解析或记录具体按键内容
                    if (GetRawInputData(lParam, RID_HEADER, out hdr, ref size, headerSize) != unchecked((uint)-1) &&
                        hdr.dwType == RIM_TYPEKEYBOARD)
                    {
                        OnGlobalKeyPressed();
                    }
                }
                catch { }
            }
            else if (msg == WM_DISPLAYCHANGE || msg == WM_DPICHANGED)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    ApplyScale(_config.Scale, false);
                    EnsureInsideScreenBounds(true);
                }));
            }
            return IntPtr.Zero;
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _isClosing = true;
            try { HideCompanion(); } catch { }
            try { if (_companionWindow != null) _companionWindow.Close(); } catch { }
            SaveConfig();
            try { UnregisterRawKeyboard(); } catch { }
            try { if (_mouseFollowTimer != null) _mouseFollowTimer.Stop(); } catch { }
            try { SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero) UnregisterHotKey(hwnd, HOTKEY_ID);
                if (_hwndSource != null) _hwndSource.RemoveHook(WndProc);
            }
            catch { }
            try { if (_listener != null) _listener.Stop(); } catch { }
            try
            {
                lock (_approvalLock)
                {
                    foreach (var pa in _pendingApprovals)
                    {
                        try
                        {
                            pa.Decision = "deny";
                            pa.WaitHandle.Set();
                        }
                        catch { }
                    }
                    _pendingApprovals.Clear();
                }
            }
            catch { }
        }

        private void SyncAutoStartRegistry(bool enable)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", true))
                {
                    if (key == null) return;
                    if (enable && !string.IsNullOrEmpty(_exePath) && File.Exists(_exePath))
                    {
                        key.SetValue("AntigravityPet", "\"" + _exePath + "\"");
                    }
                    else if (key.GetValue("AntigravityPet") != null)
                    {
                        key.DeleteValue("AntigravityPet", false);
                    }
                }
            }
            catch { }
        }

        private void RestoreWindowPosition()
        {
            double vsLeft = SystemParameters.VirtualScreenLeft;
            double vsTop = SystemParameters.VirtualScreenTop;
            double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
            double vsBottom = vsTop + SystemParameters.VirtualScreenHeight;
            if (_config.Left >= vsLeft && _config.Top >= vsTop &&
                _config.Left < vsRight - 40 && _config.Top < vsBottom - 40)
            {
                Left = _config.Left;
                Top = _config.Top;
            }
            else
            {
                ResetToCorner(false);
            }
        }

        private void ResetToCorner(bool save)
        {
            _dockSide = "";
            _dockPeekOut = false;
            _bubbleHost.HorizontalAlignment = HorizontalAlignment.Center;
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 28;
            Top = wa.Bottom - Height - 24;
            UpdateVisualState();
            if (save) SaveConfig();
        }

        private double GetDpiScale()
        {
            try
            {
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    double m11 = src.CompositionTarget.TransformToDevice.M11;
                    if (m11 > 0.1) return m11;
                }
            }
            catch { }
            try
            {
                using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    if (g.DpiX > 10) return g.DpiX / 96.0;
                }
            }
            catch { }
            return 1.0;
        }

        private void ApplyScale(double scale, bool save)
        {
            if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0) scale = 1.0;
            if (scale < 0.33) scale = 0.33;
            if (scale > 3.0) scale = 3.0;
            _config.Scale = Math.Round(scale, 2);
            if (_rootGrid != null)
            {
                _rootGrid.LayoutTransform = Transform.Identity;
            }
            _baseWindowHeight = Math.Round(BaseHeight * _config.Scale);
            Width = Math.Round(BaseWidth * _config.Scale);
            if (!_bubbleExpanded)
            {
                Height = Math.Round(_baseWindowHeight);
            }
            _stageGrid.Width = Math.Round(BaseSpriteBox * _config.Scale);
            _stageGrid.Height = Math.Round(BaseSpriteBox * _config.Scale);
            _spriteImage.Width = Math.Round(BaseSpriteBox * _config.Scale);
            _spriteImage.Height = Math.Round(BaseSpriteBox * _config.Scale);
            // 骑狗骨骼层与主图保持一致尺寸（去掉负 Margin，避免挡住头顶气泡）
            if (_ridingRigGrid != null)
            {
                double rigSize = Math.Round(BaseSpriteBox * _config.Scale);
                _ridingRigGrid.Width = rigSize;
                _ridingRigGrid.Height = rigSize;
                _ridingRigGrid.Margin = new Thickness(0);
            }
            _statusHalo.Width = Math.Round(132 * _config.Scale);
            _statusHalo.Height = Math.Round(132 * _config.Scale);
            _floorShadow.Width = Math.Round(74 * _config.Scale);
            _floorShadow.Height = Math.Round(14 * _config.Scale);
            _bubbleText.MaxWidth = Math.Round((BaseWidth - 28) * _config.Scale);
            _bubbleHost.Margin = new Thickness(4, 4, 4, Math.Round(-2 * _config.Scale));
            double badgeSize = Math.Round(22 * _config.Scale);
            _badgeBorder.Width = badgeSize;
            _badgeBorder.Height = badgeSize;
            _badgeBorder.CornerRadius = new CornerRadius(badgeSize / 2.0);
            _badgeBorder.Margin = new Thickness(0, Math.Round(12 * _config.Scale), Math.Round(8 * _config.Scale), 0);
            _badgeText.FontSize = Math.Max(9.0, Math.Round(11 * _config.Scale));
            _overlayBorder.Padding = new Thickness(Math.Round(5 * _config.Scale), Math.Round(1 * _config.Scale), Math.Round(5 * _config.Scale), Math.Round(2 * _config.Scale));
            _overlayBorder.CornerRadius = new CornerRadius(Math.Round(5 * _config.Scale));
            _overlayBorder.Margin = new Thickness(0, Math.Round(2 * _config.Scale), 0, 0);
            _overlayText.FontSize = Math.Max(9.0, Math.Round(11 * _config.Scale));
            _dizzyScale.ScaleX = _config.Scale;
            _dizzyScale.ScaleY = _config.Scale;
            _dizzyCanvas.Margin = new Thickness(0, Math.Round(-4 * _config.Scale), 0, 0);
            if (IsLoaded) UpdateVisualState();
            ClampToWorkArea();
            if (save) SaveConfig();
        }

        private void ClampToWorkArea()
        {
            var wa = GetCurrentMonitorWorkArea();
            if (_fullscreenPeekActive)
            {
                if (Top < wa.Top) Top = wa.Top;
                if (Top > wa.Bottom - Height) Top = Math.Max(wa.Top, wa.Bottom - Height);
                return;
            }

            if (!string.IsNullOrEmpty(_dockSide))
            {
                Left = GetDockedTargetLeft(_dockSide, _dockPeekOut);
            }
            else
            {
                if (Left < wa.Left) Left = wa.Left;
                if (Left > wa.Right - Width) Left = Math.Max(wa.Left, wa.Right - Width);
            }
            if (Top < wa.Top) Top = wa.Top;
            if (Top > wa.Bottom - Height) Top = Math.Max(wa.Top, wa.Bottom - Height);
        }

        private void EnsureInsideScreenBounds(bool saveIfChanged)
        {
            if (_isClosing || _isDragging) return;
            double oldLeft = Left;
            double oldTop = Top;
            ClampToWorkArea();
            if (Math.Abs(Left - oldLeft) > 0.5 || Math.Abs(Top - oldTop) > 0.5)
            {
                if (_transient == TransientAction.Walk)
                {
                    CancelWalk();
                }
                if (saveIfChanged)
                {
                    SaveConfig();
                }
            }
        }

        private void ReloadPetPacks()
        {
            _spriteImage.Source = null;
            _composedFrameCache.Clear();
            if (_currentPack != null)
            {
                _currentPack.UnloadAssets();
                _currentPack = null;
            }
            foreach (var oldPack in _packs.Values)
            {
                oldPack.UnloadAssets();
            }
            _packs.Clear();

            LoadPacksFromDir(_pluginPetsDir, false);
            LoadPacksFromDir(_userPetsDir, true);

            string desired = ResolveSkinAlias(_config.Skin);
            if (_packs.ContainsKey(desired) && EnsurePackLoaded(_packs[desired]))
            {
                _currentPack = _packs[desired];
            }
            else
            {
                foreach (var candidate in _packs.Values)
                {
                    if (EnsurePackLoaded(candidate))
                    {
                        _currentPack = candidate;
                        _config.Skin = _currentPack.Id;
                        break;
                    }
                }
            }

            if (_currentPack == null)
            {
                _spriteImage.Visibility = Visibility.Collapsed;
                _fallbackLabel.Visibility = Visibility.Visible;
            }
            else
            {
                _spriteImage.Visibility = Visibility.Visible;
                _fallbackLabel.Visibility = Visibility.Collapsed;
            }
        }

        private void LoadPacksFromDir(string rootDir, bool isCustom = false)
        {
            try
            {
                if (!Directory.Exists(rootDir)) return;
                foreach (var dir in Directory.GetDirectories(rootDir))
                {
                    var pack = TryLoadPack(dir);
                    if (pack != null)
                    {
                        pack.IsCustom = isCustom;
                        _packs[pack.Id] = pack;
                    }
                }
            }
            catch { }
        }

        private PetPack TryLoadPack(string dir)
        {
            try
            {
                string manifestPath = System.IO.Path.Combine(dir, "pet.json");
                if (!File.Exists(manifestPath)) return null;

                var meta = _json.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifestPath, Encoding.UTF8));
                if (meta == null) return null;

                string id = GetStr(meta, "id", System.IO.Path.GetFileName(dir));
                string displayName = GetStr(meta, "displayName", id);
                string desc = GetStr(meta, "description", "");
                int ver = 2;
                if (meta.ContainsKey("spriteVersionNumber") && meta["spriteVersionNumber"] != null)
                {
                    int.TryParse(meta["spriteVersionNumber"].ToString(), out ver);
                }
                if (ver < 1 || ver > 3) ver = 2;

                Color themeColor = ParseHexColor(GetStr(meta, "themeColor", ""), Color.FromRgb(56, 189, 248));
                var soundsMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (meta.ContainsKey("sounds") && meta["sounds"] is Dictionary<string, object>)
                {
                    var sDict = (Dictionary<string, object>)meta["sounds"];
                    foreach (var kv in sDict)
                    {
                        if (kv.Value != null)
                        {
                            string sp = System.IO.Path.Combine(dir, kv.Value.ToString());
                            if (File.Exists(sp)) soundsMap[kv.Key] = sp;
                        }
                    }
                }

                var pack = new PetPack
                {
                    Id = id,
                    DisplayName = displayName,
                    Description = desc,
                    FolderPath = dir,
                    SpriteVersion = ver,
                    ThemeColor = themeColor,
                    Sounds = soundsMap
                };
                for (int r = 0; r < 9; r++) pack.Rows[r] = new List<BitmapSource>();

                // 1. 探测 spritesheet 图集
                string sheetRel = GetStr(meta, "spritesheetPath", "spritesheet.png");
                string sheetPath = System.IO.Path.Combine(dir, sheetRel);
                if (!File.Exists(sheetPath))
                {
                    string altPng = System.IO.Path.Combine(dir, "spritesheet.png");
                    string altWebp = System.IO.Path.Combine(dir, "spritesheet.webp");
                    if (File.Exists(altPng)) sheetPath = altPng;
                    else if (File.Exists(altWebp)) sheetPath = altWebp;
                    else sheetPath = null;
                }
                pack.SpritesheetPath = sheetPath;

                // 2. 探测序列帧目录（idle/ 等）
                if (sheetPath == null)
                {
                    string idleSubDir = System.IO.Path.Combine(dir, "idle");
                    if (Directory.Exists(idleSubDir) &&
                        (Directory.GetFiles(idleSubDir, "*.png").Length > 0 || Directory.GetFiles(idleSubDir, "*.webp").Length > 0))
                    {
                        pack.HasFolderFrames = true;
                    }
                }

                // 3. 探测极简单张基础图（idleImage / image / idle.png / pet.png / avatar.png / 根目录首张图片）
                if (sheetPath == null && !pack.HasFolderFrames)
                {
                    string idleRel = GetStr(meta, "idleImage", "");
                    if (string.IsNullOrEmpty(idleRel)) idleRel = GetStr(meta, "image", "");
                    string[] candidates = new string[]
                    {
                        string.IsNullOrEmpty(idleRel) ? null : System.IO.Path.Combine(dir, idleRel),
                        System.IO.Path.Combine(dir, "idle.png"),
                        System.IO.Path.Combine(dir, "idle.webp"),
                        System.IO.Path.Combine(dir, "pet.png"),
                        System.IO.Path.Combine(dir, "pet.webp"),
                        System.IO.Path.Combine(dir, "avatar.png"),
                        System.IO.Path.Combine(dir, "avatar.webp")
                    };
                    foreach (string c in candidates)
                    {
                        if (!string.IsNullOrEmpty(c) && File.Exists(c))
                        {
                            pack.IdleImagePath = c;
                            break;
                        }
                    }
                    if (string.IsNullOrEmpty(pack.IdleImagePath))
                    {
                        var rootImgs = Directory.GetFiles(dir, "*.png")
                            .Concat(Directory.GetFiles(dir, "*.webp"))
                            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                            .FirstOrDefault();
                        if (!string.IsNullOrEmpty(rootImgs))
                        {
                            pack.IdleImagePath = rootImgs;
                        }
                    }
                }

                if (string.IsNullOrEmpty(pack.SpritesheetPath) && !pack.HasFolderFrames && string.IsNullOrEmpty(pack.IdleImagePath))
                {
                    return null;
                }

                return pack;
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource LoadFrozenBitmap(string filePath)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(filePath)))
            {
                var bmp = BitmapFrame.Create(ms, BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
                bmp.Freeze();
                return bmp;
            }
        }

        private bool EnsurePackLoaded(PetPack pack)
        {
            if (pack == null) return false;
            if (pack.AssetsLoaded && pack.Rows[0] != null && pack.Rows[0].Count > 0) return true;

            try
            {
                pack.UnloadAssets();

                // 模式 A: 精灵图集 (8x9 / 8x11)
                if (!string.IsNullOrEmpty(pack.SpritesheetPath) && File.Exists(pack.SpritesheetPath))
                {
                    BitmapSource raw = LoadFrozenBitmap(pack.SpritesheetPath);
                    FormatConvertedBitmap bgra = new FormatConvertedBitmap(raw, PixelFormats.Bgra32, null, 0);
                    bgra.Freeze();

                    int cols = 8;
                    int rows = (pack.SpriteVersion == 1) ? 9 : 11;
                    int cellW = bgra.PixelWidth / cols;
                    int cellH = bgra.PixelHeight / rows;
                    if (cellW > 0 && cellH > 0)
                    {
                        byte[] buf = new byte[cellW * cellH * 4];
                        int stride = cellW * 4;

                        for (int r = 0; r < rows; r++)
                        {
                            for (int c = 0; c < cols; c++)
                            {
                                var rect = new Int32Rect(c * cellW, r * cellH, cellW, cellH);
                                var crop = new CroppedBitmap(bgra, rect);
                                crop.Freeze();

                                crop.CopyPixels(buf, stride, 0);
                                if (!HasVisiblePixels(buf)) continue;

                                if (r < 9) pack.Rows[r].Add(crop);
                                else pack.LookFrames.Add(crop);
                            }
                        }
                    }

                    if (pack.Rows[0].Count > 0)
                    {
                        pack.AssetsLoaded = true;
                        return true;
                    }
                    pack.UnloadAssets();
                }

                // 模式 B: 序列帧子目录（仅 idle/ 为必需，其他状态缺失时由程序动画自动回退）
                if (pack.HasFolderFrames)
                {
                    string[] rowFolders = { "idle", "running-right", "running-left", "waving", "jumping", "failed", "waiting", "running", "review" };
                    for (int r = 0; r < rowFolders.Length; r++)
                    {
                        string subDir = System.IO.Path.Combine(pack.FolderPath, rowFolders[r]);
                        if (!Directory.Exists(subDir)) continue;
                        var files = Directory.GetFiles(subDir, "*.png")
                            .Concat(Directory.GetFiles(subDir, "*.webp"))
                            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase);
                        foreach (string imgPath in files)
                        {
                            pack.Rows[r].Add(LoadFrozenBitmap(imgPath));
                        }
                    }
                    if (pack.Rows[0].Count > 0)
                    {
                        pack.AssetsLoaded = true;
                        return true;
                    }
                    pack.UnloadAssets();
                }

                // 模式 C: 极简单图模式（仅靠 1 张基础待机图即可运行）
                if (!string.IsNullOrEmpty(pack.IdleImagePath) && File.Exists(pack.IdleImagePath))
                {
                    pack.Rows[0].Add(LoadFrozenBitmap(pack.IdleImagePath));
                    pack.AssetsLoaded = true;
                    return true;
                }

                return false;
            }
            catch
            {
                pack.UnloadAssets();
                return false;
            }
        }

        private static bool HasVisiblePixels(byte[] bgra)
        {
            for (int i = 3; i < bgra.Length; i += 4)
            {
                if (bgra[i] > 8) return true;
            }
            return false;
        }

        private static string ResolveSkinAlias(string skin)
        {
            switch ((skin ?? "").Trim().ToLowerInvariant())
            {
                case "fox": return "cyber-fox";
                case "astro": return "astro-bot";
                case "cat": return "shadow-cat";
                case "ghost": return "byte-ghost";
                case "shiba": return "shiba-dog";
                case "dragon": return "pixel-dragon";
                case "android":
                case "bugdroid": return "android-bugdroid";
                case "dash":
                case "flutter": return "flutter-dash";
                case "": return "cyber-fox";
                default: return skin.Trim();
            }
        }

        private bool _isTransitioningSkin = false; // 骑狗/不骑狗过渡动画防重入

        private void SwitchSkin(string skinId)
        {
            string resolved = ResolveSkinAlias(skinId);
            PetPack target;
            if (_packs.TryGetValue(resolved, out target))
            {
                if (!EnsurePackLoaded(target)) return;

                // 骑狗 <-> 不骑狗 过渡动画：跳跃 + 淡出切换 + 淡入
                bool isRiding = (resolved == "starry-catgirl-riding");
                bool wasRiding = (_currentPack != null && _currentPack.Id == "starry-catgirl-riding");
                bool ridingTransition = (isRiding != wasRiding) &&
                    (isRiding ? (resolved == "starry-catgirl-riding" && _currentPack != null) : (resolved == "starry-catgirl" || resolved == "starry-catgirl-sleepy"));
                if (ridingTransition && !_isTransitioningSkin && _spriteImage != null)
                {
                    _isTransitioningSkin = true;
                    try { StartTransient(TransientAction.Jump, 5); } catch { }
                    var fadeOut = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.15, System.TimeSpan.FromMilliseconds(160));
                    fadeOut.Completed += (s2, e2) =>
                    {
                        try
                        {
                            ApplySkinNow(target);
                            var fadeIn = new System.Windows.Media.Animation.DoubleAnimation(0.15, 1.0, System.TimeSpan.FromMilliseconds(200));
                            fadeIn.Completed += (s3, e3) => { _isTransitioningSkin = false; };
                            _spriteImage.BeginAnimation(System.Windows.Controls.Image.OpacityProperty, fadeIn);
                        }
                        catch { _isTransitioningSkin = false; }
                    };
                    _spriteImage.BeginAnimation(System.Windows.Controls.Image.OpacityProperty, fadeOut);
                    return;
                }

                ApplySkinNow(target);
            }
        }

        private void ApplySkinNow(PetPack target)
        {
            {
                if (_currentPack != null && !ReferenceEquals(_currentPack, target))
                {
                    _spriteImage.Source = null;
                    _currentPack.UnloadAssets();
                }

                _currentPack = target;
                _config.Skin = _currentPack.Id;
                _animFrame = 0;
                _composedFrameCache.Clear();
                UpdateRigActivation();
                SaveConfig();
                RebuildContextMenu();
                RenderCurrentFrame();
            }
        }

        // ================= 骑狗 60 FPS 分层骨骼系统 =================

        // 构建分层容器：tail -> 后腿 -> body -> 前腿 -> eyes_happy（共享整体变换）
        private void BuildRidingRig(TransformGroup sharedTransforms)
        {
            _ridingRigGrid = new Grid
            {
                Width = Math.Round(BaseSpriteBox * _config.Scale),
                Height = Math.Round(BaseSpriteBox * _config.Scale),
                Margin = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = sharedTransforms,
                Visibility = Visibility.Collapsed
            };

            // 层次：tail（最底） -> 四条腿（趴狗模式下为空透明图） -> body -> eyes_happy（原画级闭眼微笑）
            AddRigPart("tail", new Point(0.78, 0.61));
            AddRigPart("leg_fl", new Point(115.0 / 679.0, 815.0 / 961.0));
            AddRigPart("leg_fr", new Point(258.0 / 679.0, 825.0 / 961.0));
            AddRigPart("leg_bl", new Point(418.0 / 679.0, 818.0 / 961.0));
            AddRigPart("leg_br", new Point(562.0 / 679.0, 810.0 / 961.0));
            AddRigPart("body", new Point(0.5, 0.5));
            AddRigPart("eyes_happy", new Point(0.5, 0.5));

            _stageGrid.Children.Add(_ridingRigGrid);
        }

        private void AddRigPart(string name, Point origin)
        {
            var rotate = new RotateTransform(0);
            var translate = new TranslateTransform(0, 0);
            var tg = new TransformGroup();
            tg.Children.Add(rotate);
            tg.Children.Add(translate);
            var img = new Image
            {
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = false,
                UseLayoutRounding = false,
                RenderTransformOrigin = origin,
                RenderTransform = tg,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            _rigParts[name] = img;
            _rigRot[name] = rotate;
            _rigTr[name] = translate;
            _ridingRigGrid.Children.Add(img);
        }

        // 骨骼模式激活判断：骑狗皮肤且 parts 目录存在则加载部件并接管渲染
        private void UpdateRigActivation()
        {
            try
            {
                bool shouldRig = (_currentPack != null && _currentPack.Id == "starry-catgirl-riding");
                string partsDir = null;
                if (shouldRig && _currentPack != null)
                {
                    partsDir = System.IO.Path.Combine(_currentPack.FolderPath, "parts");
                    if (!Directory.Exists(partsDir)) shouldRig = false;
                }
                if (shouldRig && !_rigActive)
                {
                    bool allLoaded = true;
                    foreach (var kv in _rigParts)
                    {
                        string p = System.IO.Path.Combine(partsDir, kv.Key + ".png");
                        if (!File.Exists(p)) { allLoaded = false; break; }
                        kv.Value.Source = LoadFrozenBitmap(p);
                    }
                    if (allLoaded)
                    {
                        _rigActive = true;
                        _rigPhase = 0;
                        _spriteImage.Visibility = Visibility.Collapsed;
                        _ridingRigGrid.Visibility = Visibility.Visible;
                    }
                }
                else if (!shouldRig && _rigActive)
                {
                    _rigActive = false;
                    foreach (var kv in _rigParts) kv.Value.Source = null;
                    _ridingRigGrid.Visibility = Visibility.Collapsed;
                    _spriteImage.Visibility = Visibility.Visible;
                }
                // 同步 eyes_happy 可见性默认隐藏
                if (_rigParts.ContainsKey("eyes_happy")) _rigParts["eyes_happy"].Opacity = 0.0;
            }
            catch { }
        }

        // 60 FPS 骨骼驱动：四腿对角步态 + 尾巴摇摆 + 眨眼/笑眼 + 摸头/撒欢
        private void UpdateRidingRig(double dt)
        {
            if (!_rigActive || _ridingRigGrid == null) return;

            try
            {
                bool isRunning = (_state == PetState.Running || _state == PetState.BackgroundRunning);
                bool isZoomies = _zoomiesSec > 0;
                bool isHappy = _pettingHappySec > 0 || isZoomies;

                // ---- 整体 Q 弹轻快颠簸 + 大尾巴猛摇 + 星光粒子（四腿与身体同步，零穿帮） ----
                double bodyLift = 0.0;
                double bodyPitch = 0.0;
                if (isRunning || isZoomies)
                {
                    double speed = isZoomies ? 15.5 : 10.5;
                    _rigPhase += dt * speed;
                    double hop = Math.Abs(Math.Sin(_rigPhase));
                    bodyLift = -hop * (isZoomies ? 8.5 : 5.5);
                    bodyPitch = Math.Sin(_rigPhase) * (isZoomies ? 3.5 : 2.2);
                    SetLeg("body", bodyPitch, bodyLift, 0.0);
                    SetLeg("eyes_happy", bodyPitch, bodyLift, 0.0);
                    SetLeg("leg_fl", bodyPitch, bodyLift, 0.0);
                    SetLeg("leg_fr", bodyPitch, bodyLift, 0.0);
                    SetLeg("leg_bl", bodyPitch, bodyLift, 0.0);
                    SetLeg("leg_br", bodyPitch, bodyLift, 0.0);
                }
                else
                {
                    LerpLeg("leg_fl", dt); LerpLeg("leg_fr", dt);
                    LerpLeg("leg_bl", dt); LerpLeg("leg_br", dt);
                    LerpLeg("body", dt); LerpLeg("eyes_happy", dt);
                }

                // ---- 大尾巴：悠闲慢摇 / 奔跑与开心猛摇（随身体起伏） ----
                double wagSpeed = isHappy ? 15.0 : (isRunning ? 12.0 : 3.2);
                double wagAmp = isHappy ? 16.0 : (isRunning ? 12.0 : 6.0);
                if (_rigRot.ContainsKey("tail"))
                {
                    double target = Math.Sin(_animTimeSec * wagSpeed) * wagAmp;
                    _rigRot["tail"].Angle += (target - _rigRot["tail"].Angle) * Math.Min(1.0, dt * 10.0);
                    if (_rigTr.ContainsKey("tail")) _rigTr["tail"].Y = bodyLift;
                }

                // ---- 奔跑时持续冒星光粒子 ----
                if (isRunning && _fxRand.NextDouble() < dt * 4.5)
                {
                    SpawnFxParticle(_fxRand.Next(2) == 0 ? "✦" : "★",
                        _fxRand.Next(2) == 0 ? Color.FromRgb(165, 180, 252) : Color.FromRgb(250, 204, 21));
                }

                // ---- 眼睛：原画级闭眼微笑贴片（自然眨眼 + 摸头/撒欢弯月笑眼） ----
                if (!isHappy)
                {
                    _blinkTimer -= dt;
                    if (_blinkTimer <= 0 && _blinkSec <= 0)
                    {
                        _blinkSec = 0.16;
                        _blinkTimer = 2.5 + _fxRand.NextDouble() * 2.5;
                    }
                }
                if (_blinkSec > 0) _blinkSec -= dt;
                if (_rigParts.ContainsKey("eyes_happy"))
                {
                    double targetOpacity = (isHappy || _blinkSec > 0) ? 1.0 : 0.0;
                    double speedLerp = _blinkSec > 0 ? 32.0 : 14.0;
                    _rigParts["eyes_happy"].Opacity += (targetOpacity - _rigParts["eyes_happy"].Opacity) * Math.Min(1.0, dt * speedLerp);
                }
            }
            catch { }
        }

        private void SetLeg(string name, double angleDeg, double liftPx, double shiftX = 0.0)
        {
            RotateTransform rot;
            TranslateTransform tr;
            if (!_rigRot.TryGetValue(name, out rot) || !_rigTr.TryGetValue(name, out tr)) return;
            rot.Angle = angleDeg;
            tr.X = shiftX;
            tr.Y = liftPx;
        }

        private void LerpLeg(string name, double dt)
        {
            RotateTransform rot;
            TranslateTransform tr;
            if (!_rigRot.TryGetValue(name, out rot) || !_rigTr.TryGetValue(name, out tr)) return;
            rot.Angle += (0.0 - rot.Angle) * Math.Min(1.0, dt * 6.0);
            tr.X += (0.0 - tr.X) * Math.Min(1.0, dt * 6.0);
            tr.Y += (0.0 - tr.Y) * Math.Min(1.0, dt * 6.0);
        }

        // ================= 粒子特效系统 =================

        private void SpawnFxParticle(string symbol, Color color)
        {
            if (_fxCanvas == null || _fxParticles.Count >= 24) return;
            var tb = new TextBlock
            {
                Text = symbol,
                FontSize = 13 + _fxRand.NextDouble() * 8,
                Foreground = new SolidColorBrush(Color.FromArgb(230, color.R, color.G, color.B)),
                IsHitTestVisible = false
            };
            double x = 30 + _fxRand.NextDouble() * (BaseSpriteBox - 60);
            double y = BaseSpriteBox * 0.55 + _fxRand.NextDouble() * 20;
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            _fxCanvas.Children.Add(tb);
            _fxParticles.Add(tb);
            _fxVel.Add(-26 - _fxRand.NextDouble() * 18); // 上浮速度
            _fxLife.Add(1.1 + _fxRand.NextDouble() * 0.5);
            _fxSway.Add(_fxRand.NextDouble() * Math.PI * 2);
        }

        private void UpdateFxParticles(double dt)
        {
            if (_fxCanvas == null || _fxParticles.Count == 0) return;
            for (int i = _fxParticles.Count - 1; i >= 0; i--)
            {
                try
                {
                    double vy = _fxVel[i];
                    double life = _fxLife[i] - dt;
                    double sway = _fxSway[i] + dt * 3.0;
                    if (life <= 0)
                    {
                        _fxCanvas.Children.Remove(_fxParticles[i]);
                        _fxParticles.RemoveAt(i);
                        _fxVel.RemoveAt(i);
                        _fxLife.RemoveAt(i);
                        _fxSway.RemoveAt(i);
                        continue;
                    }
                    _fxLife[i] = life;
                    _fxSway[i] = sway;
                    var tb = _fxParticles[i];
                    Canvas.SetTop(tb, Canvas.GetTop(tb) + vy * dt);
                    Canvas.SetLeft(tb, Canvas.GetLeft(tb) + Math.Sin(sway) * 0.8);
                    tb.Opacity = Math.Min(1.0, life / 0.5);
                }
                catch { }
            }
        }

        // 通用 Q 弹果冻挤压效果
        private void TriggerJelly(double amp)
        {
            _jellyAmp = Math.Max(_jellyAmp, amp);
            _jellyPhase = 0.0;
        }

        // 互动临时台词（优先于普通空闲提示显示，倒计时结束自动恢复）
        private void ShowInteractSpeech(string text, double sec = 2.4)
        {
            _interactText = text;
            _interactTextSec = sec;
            UpdateVisualState();
        }

        // 单击戳一戳
        private void TriggerPoke()
        {
            TriggerJelly(0.18);
            for (int i = 0; i < 3; i++)
            {
                SpawnFxParticle(i % 2 == 0 ? "✦" : "♪",
                    i % 2 == 0 ? Color.FromRgb(196, 181, 253) : Color.FromRgb(251, 191, 36));
            }
            string[] lines = { "喵？叫我吗~", "别戳啦会痒的♪", "干嘛呀主人~", "在呢在呢✨" };
            ShowInteractSpeech(lines[_fxRand.Next(lines.Length)], 2.2);
        }

        // 右键投喂小鱼干
        private void TriggerFeed()
        {
            TriggerJelly(0.22);
            _pettingHappySec = 3.0;
            StartTransient(TransientAction.Jump, 5);
            for (int i = 0; i < 8; i++)
            {
                SpawnFxParticle(i % 3 == 0 ? "🐟" : (i % 3 == 1 ? "♥" : "♪"),
                    i % 3 == 1 ? Color.FromRgb(244, 114, 182) : Color.FromRgb(250, 204, 21));
            }
            ShowInteractSpeech(_rigActive ? "小鱼干和肉骨头都归我们啦♪" : "真香！谢谢主人♪", 2.8);
        }

        // 双击/右键撒欢玩耍
        private void TriggerPlay()
        {
            _zoomiesSec = 2.8;
            TriggerJelly(0.24);
            StartTransient(TransientAction.Jump, 6);
            for (int i = 0; i < 12; i++)
            {
                SpawnFxParticle(i % 4 == 0 ? "★" : (i % 4 == 1 ? "✦" : (i % 4 == 2 ? "♥" : "♪")),
                    i % 4 == 0 ? Color.FromRgb(250, 204, 21) : (i % 4 == 1 ? Color.FromRgb(165, 180, 252) : Color.FromRgb(244, 114, 182)));
            }
            ShowInteractSpeech("冲鸭！接住啦✨", 2.6);
        }

        // 全形态互动状态与粒子驱动（每帧执行）
        private void UpdateInteractEffects(double dt)
        {
            try
            {
                if (_pettingHappySec > 0)
                {
                    _pettingHappySec -= dt;
                    if (_fxRand.NextDouble() < dt * 3.8)
                    {
                        SpawnFxParticle("♥", Color.FromRgb(244, 114, 182));
                    }
                }
                if (_zoomiesSec > 0)
                {
                    _zoomiesSec -= dt;
                    if (_fxRand.NextDouble() < dt * 6.5)
                    {
                        SpawnFxParticle(_fxRand.Next(2) == 0 ? "✦" : "★",
                            _fxRand.Next(2) == 0 ? Color.FromRgb(165, 180, 252) : Color.FromRgb(250, 204, 21));
                    }
                }
                if (_interactTextSec > 0)
                {
                    _interactTextSec -= dt;
                    if (_interactTextSec <= 0)
                    {
                        _interactTextSec = 0;
                        _interactText = null;
                        UpdateVisualState();
                    }
                }
            }
            catch { }
        }

        // 摸头检测（全形态生效）：相对 _stageGrid 的上半部区域来回摩擦
        private void HandlePettingMove(Point stagePos)
        {
            try
            {
                double maxW = Math.Max(60.0, _stageGrid.ActualWidth);
                double maxH = Math.Max(60.0, _stageGrid.ActualHeight * 0.65);
                if (stagePos.Y >= 0 && stagePos.Y <= maxH && stagePos.X >= 0 && stagePos.X <= maxW)
                {
                    double dx = stagePos.X - _lastPetX;
                    if (Math.Abs(dx) > 0.8)
                    {
                        int dir = dx > 0 ? 1 : -1;
                        if (dir != _petDirection && _petDirection != 0)
                        {
                            _petStrokeCount++;
                            if (_petStrokeCount >= 2)
                            {
                                _pettingHappySec = 2.8;
                                _petStrokeCount = 0;
                                TriggerJelly(0.13);
                                SpawnFxParticle("♥", Color.FromRgb(244, 114, 182));
                                SpawnFxParticle("♥", Color.FromRgb(244, 114, 182));
                                if ((DateTime.Now - _lastPetSpeechAt).TotalSeconds >= 2.5)
                                {
                                    _lastPetSpeechAt = DateTime.Now;
                                    string[] petLines = { "喵呜~好舒服♪", "再摸摸头嘛♥", "呼噜呼噜~" };
                                    ShowInteractSpeech(petLines[_fxRand.Next(petLines.Length)], 2.2);
                                }
                            }
                        }
                        _petDirection = dir;
                    }
                    _petDistance += Math.Abs(dx);
                    _lastPetX = stagePos.X;
                }
                else
                {
                    _petDirection = 0;
                    _petStrokeCount = 0;
                }
            }
            catch { }
        }

        // ================= 随模型切换形象 + 思考强度表情 + 伴生牵绳小宠（模型感知系统） =================

        private void PollActiveModelAndSwitchSkin()
        {
            try
            {
                if (_isClosing) return;
                DateTime nowUtc = DateTime.UtcNow;
                if ((nowUtc - _lastModelPollUtc).TotalSeconds < 2) return;
                _lastModelPollUtc = nowUtc;

                string model = DetectActiveModel();
                if (string.IsNullOrEmpty(model)) return;
                bool modelChanged = (model != _lastDetectedModel);
                _lastDetectedModel = model;
                string m = model.ToLowerInvariant();

                // 思考强度解析（叠加在 model 字符串上，如 gemini-4-neon-low / byom/glm-5.3-high）
                if (modelChanged)
                {
                    string effort = "medium";
                    if (m.Contains("xhigh") || m.Contains("max")) effort = "max";
                    else if (m.Contains("high")) effort = "high";
                    else if (m.Contains("medium") || m.Contains("mid")) effort = "medium";
                    else if (m.Contains("low")) effort = "low";
                    ApplyEffortLevel(effort);
                }

                bool isExecutor = m.Contains("glm") || m.Contains("5.3") || m.Contains("helium");
                bool isRunningNow = (_state == PetState.Running || _state == PetState.BackgroundRunning);
                if (isExecutor && isRunningNow)
                {
                    _executorSeenAtUtc = nowUtc;
                    // 执行器形态：主宠切换为“骑狗”合体皮肤（猫娘骑在狗子背上）
                    if (_config.Skin != "starry-catgirl-riding") SwitchSkin("starry-catgirl-riding");
                    // 狗子头顶云朵对话框：复用伴生窗口，隐藏独立小宠本体与牵引绳
                    if (_companionSkin != "starry-puppy") ShowCompanion("starry-puppy");
                }
                else if (_config.AutoSwitchByModel)
                {
                    // 其它模型或未在执行：切回星夜猫娘本体；气泡/小宠延迟 2 秒收起防频繁闪烁
                    if (_config.Skin != "starry-catgirl" && _config.Skin != "starry-catgirl-sleepy") SwitchSkin("starry-catgirl");
                    if (_companionSkin.Length > 0 && (nowUtc - _executorSeenAtUtc).TotalSeconds > 2) HideCompanion();
                }
            }
            catch { }
        }

        private string DetectActiveModel()
        {
            try
            {
                string brainRoot = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".gemini", "antigravity", "brain");
                if (!Directory.Exists(brainRoot)) return "";
                string best = null; DateTime bestUtc = DateTime.MinValue;
                foreach (string logDir in Directory.GetDirectories(brainRoot))
                {
                    string tj = System.IO.Path.Combine(logDir, ".system_generated", "logs", "transcript.jsonl");
                    if (!File.Exists(tj)) continue;
                    DateTime wt = File.GetLastWriteTimeUtc(tj);
                    if (wt > bestUtc && (DateTime.UtcNow - wt).TotalMinutes <= 10) { bestUtc = wt; best = tj; }
                }
                if (best == null) return "";
                using (var fs = new FileStream(best, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long len = fs.Length; long take = Math.Min(len, 8192);
                    fs.Seek(len - take, SeekOrigin.Begin);
                    byte[] buf = new byte[take];
                    int read = fs.Read(buf, 0, (int)take);
                    string tail = Encoding.UTF8.GetString(buf, 0, read);
                    var matches = System.Text.RegularExpressions.Regex.Matches(tail, "\"model\"\\s*:\\s*\"([^\"]+)\"");
                    if (matches.Count == 0) return "";
                    return matches[matches.Count - 1].Groups[1].Value;
                }
            }
            catch { return ""; }
        }

        private void ApplyEffortLevel(string effort)
        {
            if (_effortLevel == effort) return;
            _effortLevel = effort;
            if (_effortBadge == null) return;
            Dispatcher.BeginInvoke((Action)(() =>
            {
                try
                {
                    string label; Color badgeBg; Color labelColor; Color glow;
                    switch (effort)
                    {
                        case "low":
                            label = T("♪ 轻松", "♪ Relaxed");
                            badgeBg = Color.FromArgb(185, 66, 53, 110); labelColor = Color.FromRgb(196, 181, 253); glow = Color.FromRgb(157, 140, 255);
                            break;
                        case "high":
                            label = T("⚡ 高能", "⚡ High");
                            badgeBg = Color.FromArgb(205, 88, 28, 128); labelColor = Color.FromRgb(240, 202, 255); glow = Color.FromRgb(192, 132, 252);
                            break;
                        case "max":
                            label = T("🔥 烧脑", "🔥 Max");
                            badgeBg = Color.FromArgb(215, 112, 45, 140); labelColor = Color.FromRgb(251, 207, 232); glow = Color.FromRgb(244, 114, 182);
                            break;
                        default:
                            label = T("✦ 专注", "✦ Focus");
                            badgeBg = Color.FromArgb(195, 55, 48, 95); labelColor = Color.FromRgb(199, 210, 254); glow = Color.FromRgb(129, 140, 248);
                            break;
                    }
                    _effortBadge.Background = new SolidColorBrush(badgeBg);
                    _effortBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(230, glow.R, glow.G, glow.B));
                    _effortBadgeText.Text = label;
                    _effortBadgeText.Foreground = new SolidColorBrush(labelColor);
                    _effortBadge.Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 0, Color = glow, Opacity = effort == "max" ? 0.9 : (effort == "high" ? 0.55 : 0.3) };
                    _effortBadge.Visibility = Visibility.Collapsed; // 用户要求移除思考强度徽章
                }
                catch { }
            }));
        }

        private void EnsureEffortBadge()
        {
            if (_effortBadge != null) return;
            try
            {
                _effortBadgeText = new TextBlock { Text = "", FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(199, 210, 254)) };
                _effortBadge = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(195, 55, 48, 95)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(230, 129, 140, 248)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(6, 2, 6, 2.5),
                    Child = _effortBadgeText,
                    Visibility = Visibility.Collapsed,
                    IsHitTestVisible = false
                };
                // 挂到宠物舞台：紧贴角色右上角
                if (_stageGrid != null)
                {
                    _stageGrid.Children.Add(_effortBadge);
                    _effortBadge.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
                    _effortBadge.VerticalAlignment = VerticalAlignment.Top;
                    _effortBadge.Margin = new Thickness(0, 4, 4, 0);
                }
                ApplyEffortLevel(_effortLevel);
            }
            catch { }
        }

        private void ShowCompanion(string skinId)
        {
            if (_isClosing) return;
            string packDir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "config", "plugins", "antigravity-pet", "pets", skinId);
            string idlePng = System.IO.Path.Combine(packDir, "idle.png");
            if (!File.Exists(idlePng)) return;
            _companionSkin = skinId;

            if (_companionWindow == null)
            {
                var canvas = new Canvas();
                _leashPath = new System.Windows.Shapes.Path
                {
                    Stroke = new SolidColorBrush(Color.FromRgb(196, 181, 253)),
                    StrokeThickness = 1.8,
                    StrokeDashArray = new DoubleCollection { 1, 0 }
                };
                _leashPath.Effect = new DropShadowEffect { BlurRadius = 6, ShadowDepth = 0, Color = Color.FromRgb(253, 230, 138), Opacity = 0.35 };
                canvas.Children.Add(_leashPath);

                _companionImage = new System.Windows.Controls.Image { Width = 82, Height = 90, Stretch = Stretch.Uniform };
                _companionFacingScale = new ScaleTransform(1.0, 1.0);
                _companionWagRotate = new RotateTransform(0);
                var compTfGroup = new TransformGroup();
                compTfGroup.Children.Add(_companionFacingScale);
                compTfGroup.Children.Add(_companionWagRotate);
                _companionImage.RenderTransform = compTfGroup;
                _companionImage.RenderTransformOrigin = new System.Windows.Point(0.5, 0.72);
                canvas.Children.Add(_companionImage);

                // 伴生小宠头顶云朵气泡（显示执行器正在做什么）
                _companionBubbleText = new TextBlock
                {
                    Text = "", FontSize = 10.5, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                    FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                    MaxWidth = 145, TextTrimming = TextTrimming.CharacterEllipsis
                };
                _companionBubbleBorder = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(235, 15, 23, 42)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(230, 167, 139, 250)),
                    BorderThickness = new Thickness(1.5),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(10, 4, 10, 4),
                    Child = _companionBubbleText,
                    Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Direction = 270, Color = Color.FromRgb(167, 139, 250), Opacity = 0.45 }
                };
                var bubbleTail1 = new Ellipse { Width = 6, Height = 6, StrokeThickness = 1.2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 2, 0, 0), IsHitTestVisible = false };
                var bubbleTail2 = new Ellipse { Width = 4, Height = 4, StrokeThickness = 1.2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 1, 0, 1), IsHitTestVisible = false };
                bubbleTail1.SetBinding(Ellipse.FillProperty, new System.Windows.Data.Binding("Background") { Source = _companionBubbleBorder });
                bubbleTail1.SetBinding(Ellipse.StrokeProperty, new System.Windows.Data.Binding("BorderBrush") { Source = _companionBubbleBorder });
                bubbleTail2.SetBinding(Ellipse.FillProperty, new System.Windows.Data.Binding("Fill") { Source = bubbleTail1 });
                bubbleTail2.SetBinding(Ellipse.StrokeProperty, new System.Windows.Data.Binding("Stroke") { Source = bubbleTail1 });
                var compBubbleTail = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
                compBubbleTail.Children.Add(bubbleTail1);
                compBubbleTail.Children.Add(bubbleTail2);
                _companionTailDot1 = bubbleTail1;
                _companionTailDot2 = bubbleTail2;
                _companionTailPanel = compBubbleTail;
                _companionBubblePanel = new StackPanel { Orientation = Orientation.Vertical, IsHitTestVisible = false };
                _companionBubblePanel.Children.Add(_companionBubbleBorder);
                _companionBubblePanel.Children.Add(compBubbleTail);
                canvas.Children.Add(_companionBubblePanel);

                _companionWindow = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    ResizeMode = ResizeMode.NoResize,
                    Width = 165,
                    Height = 165,
                    ShowInTaskbar = false,
                    Topmost = true,
                    IsHitTestVisible = false,
                    ShowActivated = false,
                    Content = canvas
                };
                _companionWindow.SourceInitialized += (s, e) =>
                {
                    try
                    {
                        var hwnd = new System.Windows.Interop.WindowInteropHelper(_companionWindow).Handle;
                        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW);
                    }
                    catch { }
                };
                // 初始位置直接落在主宠旁，避免从屏幕左上角飞入
                bool initLeft = Left > 260;
                _companionWindow.Left = initLeft ? Math.Max(0, Left - 200) : Left + Width - 20;
                _companionWindow.Top = Math.Max(0, Top + Height * 0.55 - 60);
                _companionWindow.Show();
            }

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(idlePng);
                bmp.EndInit();
                _companionImage.Source = bmp;
            }
            catch { }

            if (_companionTimer == null)
            {
                _companionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                _companionTimer.Tick += OnCompanionTick;
            }
            _companionTimer.Start();
        }

        private void HideCompanion()
        {
            _companionSkin = "";
            if (_companionTimer != null) _companionTimer.Stop();
            if (_companionWindow != null) { try { _companionWindow.Hide(); } catch { } }
        }

        private void OnCompanionTick(object sender, EventArgs e)
        {
            if (_isClosing || string.IsNullOrEmpty(_companionSkin) || _companionWindow == null) { if (_companionTimer != null) _companionTimer.Stop(); return; }
            if (!IsVisible) { try { _companionWindow.Hide(); } catch { } return; }
            try
            {
                if (_companionWindow.WindowState == WindowState.Minimized) _companionWindow.WindowState = WindowState.Normal;
                if (_companionWindow.Visibility != Visibility.Visible) _companionWindow.Show();
                _companionPhase += 0.12;
                double bounce = Math.Sin(_companionPhase) * 5.0;
                double sway = Math.Sin(_companionPhase * 0.5) * 3.0;

                // 伴生小宠跟在主宠「身后」：主宠朝右时小宠在左侧身后，朝左时在右侧身后；靠屏边放不下才换边
                bool leftSide = !_flipX;
                double screenRight = SystemParameters.VirtualScreenWidth;
                if (leftSide && Left < 180) leftSide = false;
                else if (!leftSide && Left + Width + 180 > screenRight) leftSide = true;

                // 小宠随主宠同步转身（puppy/kitten 原图默认朝左：主宠朝左时 ScaleX=1，朝右时翻转 -1）
                if (_companionFacingScale != null) _companionFacingScale.ScaleX = _flipX ? 1.0 : -1.0;

                // 层级：伴生窗口排在主宠窗口紧后面（人物后边，不遮挡主宠本体）
                try
                {
                    var mainHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    var compHwnd = new System.Windows.Interop.WindowInteropHelper(_companionWindow).Handle;
                    if (mainHwnd != IntPtr.Zero && compHwnd != IntPtr.Zero)
                        SetWindowPos(compHwnd, mainHwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
                catch { }

                double cw = _companionWindow.Width, chh = _companionWindow.Height;

                // 骑狗形态：主宠已是“猫娘骑狗”合体图，伴生窗口仅作狗子头顶云朵对话框载体
                bool ridingMode = (_config.Skin == "starry-catgirl-riding");
                if (ridingMode)
                {
                    // 隐藏独立小宠本体与牵引绳（狗子已在主宠图里）
                    if (_companionImage != null) _companionImage.Visibility = Visibility.Collapsed;
                    if (_leashPath != null && _leashPath.Visibility != Visibility.Collapsed) _leashPath.Visibility = Visibility.Collapsed;

                    // 对话框窗口定位：狗头在合体图左下（未翻转时）；翻转时在右下。置于狗头上方，不遮挡猫娘头顶主气泡
                    double rideMainCx = Left + Width / 2.0;
                    double dogHeadX = _flipX ? (rideMainCx + 58.0 * _config.Scale) : (rideMainCx - 58.0 * _config.Scale);
                    double dogHeadY = Top + Height - 84.0 * _config.Scale;
                    if (_companionTailPanel != null && _companionTailDot1 != null && _companionTailDot2 != null)
                    {
                        if (_flipX)
                        {
                            // 朝右：狗头在右，云朵在右上方，小圆点朝左下指向狗头
                            _companionTailPanel.HorizontalAlignment = HorizontalAlignment.Left;
                            _companionTailDot1.Margin = new Thickness(18, 2, 0, 0);
                            _companionTailDot2.Margin = new Thickness(10, 1, 0, 1);
                        }
                        else
                        {
                            // 朝左：狗头在左，云朵在左上方，小圆点朝右下指向狗头
                            _companionTailPanel.HorizontalAlignment = HorizontalAlignment.Right;
                            _companionTailDot1.Margin = new Thickness(0, 2, 18, 0);
                            _companionTailDot2.Margin = new Thickness(0, 1, 10, 1);
                        }
                    }
                    double targetTopR = Math.Max(2.0, dogHeadY - chh);
                    double targetLeftR = dogHeadX - cw / 2.0;
                    double kR = 0.35;
                    _companionWindow.Left += (targetLeftR - _companionWindow.Left) * kR;
                    _companionWindow.Top += (targetTopR - _companionWindow.Top) * kR;

                    // 云朵气泡居中显示：仅执行器正在运行时显示，文案为“xxx 执行中”
                    if (_companionBubblePanel != null && _companionBubbleText != null)
                    {
                        bool isRunning = (_state == PetState.Running || _state == PetState.BackgroundRunning);
                        if (!isRunning)
                        {
                            // 没执行时狗子头顶不显示任何文字
                            _companionBubblePanel.Visibility = Visibility.Collapsed;
                        }
                        else
                        {
                            _companionBubblePanel.Visibility = Visibility.Visible;
                            string lm = (_lastDetectedModel ?? "").ToLowerInvariant();
                            string txt;
                            if (lm.Contains("glm") || lm.Contains("5.3")) txt = T("GLM-5.3 执行中", "GLM-5.3 Running");
                            else if (lm.Contains("helium")) txt = T("Helium 执行中", "Helium Running");
                            else txt = T("执行器运行中", "Executor Running");
                            if (_companionBubbleText.Text != txt) _companionBubbleText.Text = txt;
                            _companionBubblePanel.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                            double bw = _companionBubblePanel.DesiredSize.Width;
                            double bh = _companionBubblePanel.DesiredSize.Height;
                            Canvas.SetLeft(_companionBubblePanel, Math.Max(2, (cw - bw) / 2.0));
                            Canvas.SetTop(_companionBubblePanel, Math.Max(2, chh - bh - 2));
                        }
                    }
                    return;
                }

                // 非骑狗形态：恢复独立小宠本体与牵引绳
                if (_companionImage != null && _companionImage.Visibility != Visibility.Visible) _companionImage.Visibility = Visibility.Visible;
                if (_leashPath != null && _leashPath.Visibility != Visibility.Visible) _leashPath.Visibility = Visibility.Visible;

                // 主宠手部锚点（身体中心偏外 24px、离地 58px）
                double mainCx = Left + Width / 2.0;
                double mainHandX = leftSide ? (mainCx - 24.0 * _config.Scale) : (mainCx + 24.0 * _config.Scale);
                double mainHandY = Top + Height - 58.0 * _config.Scale;

                // 窗口对齐：脚底与主宠脚底同地面线（下移齐地），绳起点夹在主宠手高度
                double targetTop = Top + Height - chh + 14.0;
                double handAnchorY = Math.Max(20.0, Math.Min(chh - 20.0, mainHandY - targetTop));
                double targetLeft = leftSide ? (mainHandX - cw + 12.0) : (mainHandX - 12.0);
                // 平滑跟随（弹簧）
                double k = 0.35;
                _companionWindow.Left += (targetLeft - _companionWindow.Left) * k;
                _companionWindow.Top += (targetTop - _companionWindow.Top) * k;

                // 小宠左右对称定位（窗口外侧，身后位）
                double petX = leftSide ? (10.0 + sway) : (cw - 92.0 + sway);
                double petY = chh - 94.0 + bounce;
                Canvas.SetLeft(_companionImage, petX);
                Canvas.SetTop(_companionImage, petY);

                // 工作时欢快摇尾：由皮肤自带尾巴 + 身体轻摆呈现（已按用户要求移除硬画尾巴）
                double wag = Math.Sin(_companionPhase * 2.8);
                if (_companionWagRotate != null) _companionWagRotate.Angle = wag * 5.0;

                // 牵引绳：猫娘手（窗口内侧边） -> 小宠项圈（小宠头顶中点）
                if (_leashPath != null)
                {
                    double ax = leftSide ? (cw - 12.0) : 12.0;
                    double ay = handAnchorY;
                    double bx = leftSide ? (petX + 52.0) : (petX + 30.0);
                    double by = petY + 30.0;
                    double cx1 = (ax + bx) / 2;
                    double cy1 = Math.Max(ay, by) + 10.0 + Math.Sin(_companionPhase * 0.8) * 3.0;
                    var fig = new System.Windows.Media.PathFigure { StartPoint = new System.Windows.Point(ax, ay), IsClosed = false };
                    fig.Segments.Add(new System.Windows.Media.QuadraticBezierSegment(new System.Windows.Point(cx1, cy1), new System.Windows.Point(bx, by), true));
                    var geo = new System.Windows.Media.PathGeometry();
                    geo.Figures.Add(fig);
                    _leashPath.Data = geo;
                }

                // 小宠头顶云朵气泡：仅执行器正在运行时显示“xxx 执行中”
                if (_companionBubblePanel != null && _companionBubbleText != null)
                {
                    bool isRunning2 = (_state == PetState.Running || _state == PetState.BackgroundRunning);
                    if (!isRunning2)
                    {
                        _companionBubblePanel.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        _companionBubblePanel.Visibility = Visibility.Visible;
                        string lm2 = (_lastDetectedModel ?? "").ToLowerInvariant();
                        string txt;
                        if (lm2.Contains("glm") || lm2.Contains("5.3")) txt = T("GLM-5.3 执行中", "GLM-5.3 Running");
                        else if (lm2.Contains("helium")) txt = T("Helium 执行中", "Helium Running");
                        else txt = T("执行器运行中", "Executor Running");
                        if (_companionBubbleText.Text != txt) _companionBubbleText.Text = txt;
                    _companionBubblePanel.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                    double bw = _companionBubblePanel.DesiredSize.Width;
                    double bubbleX = Math.Max(2, Math.Min(cw - bw - 2, petX + 41.0 - bw / 2.0));
                    double bubbleY = Math.Max(2, petY - 38.0);
                    Canvas.SetLeft(_companionBubblePanel, bubbleX);
                    Canvas.SetTop(_companionBubblePanel, bubbleY);
                    }
                }
            }
            catch { }
        }

        private void OnCompanionClosedGuard()
        {
        }

        private void SetupMouseEvents()
        {
            // 气泡聊天框可点击：若有新版本提示则新建对话让 Antigravity 安装，否则打开对应对话
            _bubbleBorder.MouseEnter += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_availableUpdateVersion))
                {
                    _bubbleBorder.Background = new SolidColorBrush(Color.FromArgb(250, 59, 22, 128));
                }
                else
                {
                    _bubbleBorder.Background = new SolidColorBrush(Color.FromArgb(248, 30, 41, 59));
                }
                _bubbleBorder.BorderThickness = new Thickness(1.8);
            };
            _bubbleBorder.MouseLeave += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_availableUpdateVersion))
                {
                    _bubbleBorder.Background = new SolidColorBrush(Color.FromArgb(245, 46, 16, 101));
                }
                else
                {
                    _bubbleBorder.Background = new SolidColorBrush(Color.FromArgb(236, 15, 23, 42));
                }
                _bubbleBorder.BorderThickness = new Thickness(1.2);
            };
            _bubbleBorder.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (!string.IsNullOrEmpty(_unlockedBannerAcc))
                {
                    _unlockedBannerAcc = "";
                    UpdateVisualState();
                    SyncFullscreenAndEdgeState();
                    return;
                }
                if (!string.IsNullOrEmpty(_availableUpdateVersion) && !_isUpdatingSelf)
                {
                    StartTransient(TransientAction.Jump, 5);
                    PerformSelfUpdateAsync(_availableUpdateVersion, _availableUpdateZipUrl);
                    return;
                }
                if (_isUpdatingSelf) return;

                if (_state == PetState.BackgroundRunning && _tasks.Values.Count(t => t.State == PetState.BackgroundRunning) >= 2)
                {
                    _bubbleExpanded = !_bubbleExpanded;
                    UpdateVisualState();
                    return;
                }

                string convId = !string.IsNullOrWhiteSpace(_activeConversationId) ? _activeConversationId : _lastConversationId;
                string title = _activeTitle;
                TaskItem activeTask;
                if (!string.IsNullOrWhiteSpace(convId) && _tasks.TryGetValue(convId, out activeTask) && !string.IsNullOrWhiteSpace(activeTask.ParentConversationId))
                {
                    convId = activeTask.ParentConversationId;
                }

                // 若当前在结束或提醒状态，点击后消除未读高亮；若在运行中，保持进度条继续工作
                if (_state == PetState.Ready || _state == PetState.NeedsInput || _state == PetState.Blocked)
                {
                    ClearReminderTasks();
                }

                StartTransient(TransientAction.Jump, 5);
                OpenAntigravityConversation(convId, title);
            };

            _stageGrid.MouseEnter += (s, e) =>
            {
                if (!_isDragging && _state == PetState.Idle &&
                    (DateTime.Now - _lastWaveAt).TotalSeconds > 3.5)
                {
                    if (_transient == TransientAction.Walk) CancelWalk();
                    StartTransient(TransientAction.Wave, 8);
                    _lastWaveAt = DateTime.Now;
                }
            };

            _singleClickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(240) };
            _singleClickTimer.Tick += (ts, te) =>
            {
                _singleClickTimer.Stop();
                if (_transient == TransientAction.Walk) CancelWalk();
                if (_rng.Next(0, 2) == 0) StartTransient(TransientAction.Jump, 5);
                else StartTransient(TransientAction.Wave, 8);
                TriggerPoke();
            };

            Stylus.SetIsPressAndHoldEnabled(_stageGrid, false);
            Stylus.SetIsFlicksEnabled(_stageGrid, false);
            Stylus.SetIsTapFeedbackEnabled(_stageGrid, false);
            Stylus.SetIsTouchFeedbackEnabled(_stageGrid, false);

            _stageGrid.MouseLeftButtonDown += (s, e) =>
            {
                if (_activeTouchId != -1) return;
                _suppressDockedHoverUntilCursorMoves = false;
                BeginDrag(GetCursorLogicalPos(e), e.ClickCount >= 2, false);
                _stageGrid.CaptureMouse();
            };

            _stageGrid.MouseMove += (s, e) =>
            {
                // 摸头检测（全形态生效）：鼠标在宠物上半部来回摩擦触发开心
                if (!_isDragging)
                {
                    HandlePettingMove(e.GetPosition(_stageGrid));
                }
                if (!_isDragging || _activeTouchId != -1) return;
                UpdateDrag(GetCursorLogicalPos(e), 4.0);
            };

            _stageGrid.MouseLeftButtonUp += (s, e) =>
            {
                if (!_isDragging || _activeTouchId != -1) return;
                _stageGrid.ReleaseMouseCapture();
                EndDrag(_isDoubleClickGesture || e.ClickCount >= 2);
            };

            _stageGrid.TouchDown += (s, e) =>
            {
                if (_activeTouchId != -1 && _activeTouchId != e.TouchDevice.Id) return;
                _activeTouchId = e.TouchDevice.Id;
                var now = DateTime.Now;
                bool isDoubleTap = (now - _lastTouchTapAt).TotalMilliseconds <= 350.0;
                _lastTouchTapAt = isDoubleTap ? DateTime.MinValue : now;
                BeginDrag(WindowPosToLogicalScreen(e.GetTouchPoint(this).Position), isDoubleTap, true);
                _stageGrid.CaptureTouch(e.TouchDevice);
                e.Handled = true;
            };

            _stageGrid.TouchMove += (s, e) =>
            {
                if (!_isDragging || e.TouchDevice.Id != _activeTouchId) return;
                UpdateDrag(WindowPosToLogicalScreen(e.GetTouchPoint(this).Position), 6.0);
                if (_movedDuringDrag) _lastTouchTapAt = DateTime.MinValue;
                e.Handled = true;
            };

            _stageGrid.TouchUp += (s, e) =>
            {
                if (e.TouchDevice.Id != _activeTouchId) return;
                _activeTouchId = -1;
                if (_stageGrid.TouchesCaptured.Contains(e.TouchDevice))
                {
                    _stageGrid.ReleaseTouchCapture(e.TouchDevice);
                }
                if (_isDragging)
                {
                    EndDrag(_isDoubleClickGesture);
                }
                e.Handled = true;
            };

            _stageGrid.LostTouchCapture += (s, e) =>
            {
                if (e.TouchDevice.Id != _activeTouchId) return;
                _activeTouchId = -1;
                if (_isDragging)
                {
                    EndDrag(false);
                }
            };
        }

        private void BeginDrag(Point startScreenPos, bool isDoubleClick, bool isTouch)
        {
            InterruptBoredom(true);
            if (_transient == TransientAction.Walk) CancelWalk();
            _lastDragWasTouch = isTouch;
            _isDoubleClickGesture = isDoubleClick;
            if (_isDoubleClickGesture) _singleClickTimer.Stop();
            _isDragging = true;
            _movedDuringDrag = false;
            _dragStartScreen = startScreenPos;
            _lastDragScreenX = startScreenPos.X;
            _dragTargetAngle = 0;
            _dragStartWindow = new Point(Left, Top);
        }

        private void UpdateDrag(Point currentScreenPos, double threshold)
        {
            double dx = currentScreenPos.X - _dragStartScreen.X;
            double dy = currentScreenPos.Y - _dragStartScreen.Y;
            double vx = currentScreenPos.X - _lastDragScreenX;
            _lastDragScreenX = currentScreenPos.X;

            if (_movedDuringDrag || Math.Abs(dx) > threshold || Math.Abs(dy) > threshold)
            {
                _movedDuringDrag = true;
                _singleClickTimer.Stop();
                Left = _dragStartWindow.X + dx;
                Top = _dragStartWindow.Y + dy;
                _dragTargetAngle = Math.Max(-22.0, Math.Min(22.0, -vx * 0.85));
                _floorShadow.Opacity = 0.08;
                RenderCurrentFrame();
            }
        }

        private void EndDrag(bool isDoubleClick)
        {
            if (!_isDragging) return;
            _isDragging = false;
            _dragTargetAngle = 0;
            _floorShadow.Opacity = 0.22;

            if (_movedDuringDrag)
            {
                _singleClickTimer.Stop();
                SnapToScreenEdgeIfNear();
                ClampToWorkArea();
                SaveConfig();
                StartTransient(TransientAction.Jump, 5);
            }
            else if (isDoubleClick)
            {
                _isDoubleClickGesture = false;
                _singleClickTimer.Stop();
                // 双击：既触发撒欢，又照常唤醒 Antigravity 对话窗口
                TriggerPlay();
                OpenAntigravityConversation(null, null);
                return;
            }
            else
            {
                _singleClickTimer.Stop();
                _singleClickTimer.Start();
            }
        }

        private Point WindowPosToLogicalScreen(Point localPos)
        {
            Point devicePt = PointToScreen(localPos);
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                return src.CompositionTarget.TransformFromDevice.Transform(devicePt);
            }
            return devicePt;
        }

        private Point GetCursorLogicalPos(MouseEventArgs fallbackArgs)
        {
            POINT pt;
            if (GetCursorPos(out pt))
            {
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    return src.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y));
                }
                return new Point(pt.X, pt.Y);
            }
            return WindowPosToLogicalScreen(fallbackArgs.GetPosition(this));
        }

        private void TriggerSquashBounce(bool withHop)
        {
            _bounceElapsedSec = 0.0;
            _bounceWithHop = withHop;
        }

        private void StartTransient(TransientAction action, int frameCount)
        {
            _transient = action;
            _transientFramesLeft = frameCount;
            _animFrame = 0;
            _animTickAcc = 0;
            if (action == TransientAction.Jump || action == TransientAction.Wave)
            {
                TriggerSquashBounce(action == TransientAction.Jump);
            }
            RenderCurrentFrame();
        }

        private void CancelWalk()
        {
            if (_transient == TransientAction.Walk)
            {
                _transient = TransientAction.None;
                _transientFramesLeft = 0;
                SaveConfig();
            }
        }

        private void ShowHeadOverlay(string text, Color bg, Color fg, double durationSec, bool driftUp)
        {
            bool isDockedCompact = !string.IsNullOrEmpty(_dockSide) && !_dockPeekOut && !_fullscreenPeekActive && !_bubbleExpanded;
            if (isDockedCompact || !IsVisible) return;
            _overlayText.Text = text;
            _overlayBorder.Background = new SolidColorBrush(bg);
            _overlayText.Foreground = new SolidColorBrush(fg);
            _overlayElapsedSec = 0.0;
            _overlayDurationSec = Math.Max(0.4, durationSec);
            _overlayDriftUp = driftUp;
            _overlayBorder.Opacity = 0.0;
            _overlayTranslate.Y = 0.0;
            _overlayBorder.Visibility = Visibility.Collapsed; // 用户要求移除月亮状态小框
        }

        private void TriggerDizzyEffect(double durationSec)
        {
            bool isDockedCompact = !string.IsNullOrEmpty(_dockSide) && !_dockPeekOut && !_fullscreenPeekActive && !_bubbleExpanded;
            if (isDockedCompact || !IsVisible) return;
            _dizzyLeftSec = Math.Max(_dizzyLeftSec, durationSec);
            _dizzyCanvas.Visibility = Visibility.Visible;
        }

        private void UpdateDizzyEffect(double dt)
        {
            if (_dizzyLeftSec <= 0.0)
            {
                if (_dizzyCanvas.Visibility != Visibility.Collapsed)
                {
                    _dizzyCanvas.Visibility = Visibility.Collapsed;
                }
                return;
            }
            _dizzyLeftSec -= dt;
            if (_dizzyLeftSec <= 0.0)
            {
                _dizzyLeftSec = 0.0;
                _dizzyCanvas.Visibility = Visibility.Collapsed;
                return;
            }

            _dizzyCanvas.Opacity = (_dizzyLeftSec < 0.35) ? Math.Max(0.0, _dizzyLeftSec / 0.35) : 1.0;
            _dizzyAngle += dt * 7.2;
            const double cx = 42.0;
            const double cy = 15.0;
            const double rx = 30.0;
            const double ry = 7.5;
            for (int i = 0; i < 3; i++)
            {
                double a = _dizzyAngle + i * (Math.PI * 2.0 / 3.0);
                double sx = cx + Math.Cos(a) * rx;
                double sy = cy + Math.Sin(a) * ry;
                double depth = 0.5 + 0.5 * Math.Sin(a); // 0=后方, 1=前方
                double s = 0.72 + depth * 0.42;
                _dizzyStarPos[i].X = sx;
                _dizzyStarPos[i].Y = sy;
                _dizzyStarScale[i].ScaleX = s;
                _dizzyStarScale[i].ScaleY = s;
                _dizzyStarRot[i].Angle = (a * 180.0 / Math.PI) * 1.4;
                _dizzyStars[i].Opacity = 0.52 + depth * 0.48;
            }
        }

        private void UpdateHeadOverlay(double dt)
        {
            UpdateDizzyEffect(dt);
            if (_overlayElapsedSec < 0.0) return;
            _overlayElapsedSec += dt;
            double p = _overlayElapsedSec / _overlayDurationSec;
            if (p >= 1.0)
            {
                _overlayElapsedSec = -1.0;
                _overlayBorder.Visibility = Visibility.Collapsed;
                return;
            }
            double alpha = (p < 0.15) ? (p / 0.15) : ((p > 0.7) ? Math.Max(0.0, (1.0 - p) / 0.3) : 1.0);
            _overlayBorder.Opacity = alpha;
            _overlayTranslate.Y = _overlayDriftUp
                ? (-p * 16.0 * _config.Scale)
                : (-Math.Sin(Math.Min(1.0, p * 2.5) * Math.PI * 0.5) * 6.0 * _config.Scale);
        }

        private void InterruptBoredom(bool withWakeUpAnim)
        {
            _idleActivityAt = DateTime.UtcNow;
            _lookAroundLeftSec = 0.0;
            if (_boredomTier == BoredomTier.Sleeping)
            {
                _boredomTier = withWakeUpAnim ? BoredomTier.WakeUp : BoredomTier.Normal;
                if (withWakeUpAnim)
                {
                    _wakeUpLeftSec = 0.32;
                    TriggerSquashBounce(true);
                    ShowHeadOverlay("!", Color.FromArgb(230, 15, 23, 42), Color.FromRgb(251, 191, 36), 0.7, false);
                }
            }
            else if (_boredomTier == BoredomTier.MildBored)
            {
                _boredomTier = BoredomTier.Normal;
            }
        }

        private void OnGlobalKeyPressed()
        {
            DateTime now = DateTime.UtcNow;
            while (_keyWindow.Count > 0 && (now - _keyWindow.Peek()).TotalSeconds > 1.5)
            {
                _keyWindow.Dequeue();
            }
            _keyWindow.Enqueue(now);
            _lastKeyAt = now;
            _typingTapPulse = 1.0;
            _typingTapSign = -_typingTapSign;

            InterruptBoredom(true);

            bool isDockedCompact = !string.IsNullOrEmpty(_dockSide) && !_dockPeekOut && !_fullscreenPeekActive;
            if (_state == PetState.Idle && !HasPendingApproval() && !_isDragging && !isDockedCompact && IsVisible)
            {
                if (_keyWindow.Count >= 8)
                {
                    // 高频连击触发/续期头顶独立旋转金星眩晕特效
                    TriggerDizzyEffect(1.5);
                }
            }
        }

        private void OnMouseFollowTick(object sender, EventArgs e)
        {
            if (!_config.EyeFollow || !IsVisible || _isClosing || _isDragging || _transient == TransientAction.Walk) return;
            bool isDockedCompact = !string.IsNullOrEmpty(_dockSide) && !_dockPeekOut && !_fullscreenPeekActive;
            if (isDockedCompact || _boredomTier == BoredomTier.Sleeping) return;

            try
            {
                POINT pt;
                if (!GetCursorPos(out pt)) return;
                double mx = pt.X;
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    mx = src.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y)).X;
                }

                double cx = Left + Width * 0.5;
                double deadZone = BaseSpriteBox * 0.42 * _config.Scale;
                if (Math.Abs(mx - cx) <= deadZone) return;

                bool wantFlipLeft = (mx < cx);
                if (wantFlipLeft != _mouseFlipX && (DateTime.UtcNow - _lastMouseFlipAt).TotalSeconds >= 0.5)
                {
                    _mouseFlipX = wantFlipLeft;
                    _lastMouseFlipAt = DateTime.UtcNow;
                }
            }
            catch { }
        }

        private void UpdateBoredomStateMachine(double dt, bool isDockedCompact)
        {
            UpdateHeadOverlay(dt);

            if (_lookAroundLeftSec > 0.0)
            {
                _lookAroundLeftSec = Math.Max(0.0, _lookAroundLeftSec - dt);
            }

            if (!_config.BoredomIdle || !IsVisible || _state != PetState.Idle || HasPendingApproval() || _isDragging || isDockedCompact || _fullscreenPeekActive)
            {
                if (_boredomTier != BoredomTier.Normal && _state != PetState.Idle)
                {
                    _boredomTier = BoredomTier.Normal;
                }
                return;
            }

            if (_boredomTier == BoredomTier.WakeUp)
            {
                _wakeUpLeftSec -= dt;
                if (_wakeUpLeftSec <= 0.0) _boredomTier = BoredomTier.Normal;
                return;
            }

            if (_transient != TransientAction.None) return;

            DateTime now = DateTime.UtcNow;
            if (_config.KeyMouseInteract && (now - _lastKeyAt).TotalSeconds < 2.0)
            {
                _boredomTier = BoredomTier.Normal;
                return;
            }

            double idleSec = (now - _idleActivityAt).TotalSeconds;
            if (idleSec < 120.0)
            {
                _boredomTier = BoredomTier.Normal;
            }
            else if (idleSec < 600.0)
            {
                if (_boredomTier != BoredomTier.MildBored)
                {
                    _boredomTier = BoredomTier.MildBored;
                    _nextBoredActionAt = now.AddSeconds(_rng.Next(6, 16));
                }
                else if (now >= _nextBoredActionAt)
                {
                    _nextBoredActionAt = now.AddSeconds(_rng.Next(20, 41));
                    int roll = _rng.Next(0, 4);
                    if (roll == 0)
                    {
                        TriggerSquashBounce(true);
                    }
                    else if (roll == 1)
                    {
                        _boredLookFlipX = !_flipX;
                        _lookAroundLeftSec = 1.6;
                    }
                    else if (roll == 2 && _config.AutoWalk && !_config.SnapToAgy)
                    {
                        StartRandomWalk(true);
                    }
                    else
                    {
                        string[] cues = { "...", "?", "♪" };
                        string cue = cues[_rng.Next(0, cues.Length)];
                        ShowHeadOverlay(cue, Color.FromArgb(225, 15, 23, 42), Color.FromRgb(226, 232, 240), 1.6, true);
                    }
                }
            }
            else
            {
                _boredomTier = BoredomTier.Sleeping;
                if (now >= _nextSleepZzzAt)
                {
                    _nextSleepZzzAt = now.AddSeconds(2.3);
                    ShowHeadOverlay("Zzz", Color.FromArgb(215, 15, 23, 42), Color.FromRgb(147, 197, 253), 1.8, true);
                }
            }
        }

        private void StartRandomWalk(bool shortRange = false)
        {
            if (_currentPack == null) return;
            var wa = GetCurrentMonitorWorkArea();
            double minLeft = wa.Left + 16;
            double maxLeft = wa.Right - Width - 16;
            if (maxLeft - minLeft < 120) return;

            double dist = shortRange ? _rng.Next(55, 115) : _rng.Next(110, 260);
            int dir = _rng.Next(0, 2) == 0 ? -1 : 1;
            double candidate = Left + dir * dist;
            if (candidate < minLeft || candidate > maxLeft)
            {
                dir = -dir;
                candidate = Math.Max(minLeft, Math.Min(maxLeft, Left + dir * dist));
            }
            if (Math.Abs(candidate - Left) < 40) return;

            _walkDir = dir;
            _walkTargetLeft = candidate;
            _transient = TransientAction.Walk;
            _animFrame = 0;
        }

        private void OnBehaviorTick(object sender, EventArgs e)
        {
            if (!_isClosing) PollActiveModelAndSwitchSkin();
            // 编辑器最小化到任务栏/显示桌面后宠物常驻：窗口若被系统连带最小化则立即还原置顶
            if (_config.Enabled && !_isClosing && WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
                if (!IsVisible) Show();
                if (_config.Topmost) ApplyTopmost(true);
            }
            if (_config.AutoStartOnBoot && !_isClosing)
            {
                bool agyAlive = false;
                try
                {
                    agyAlive = GetAntigravityProcessIds().Count > 0;
                }
                catch { }

                if (agyAlive)
                {
                    _sawAntigravityProcess = true;
                    _agyMissingTicks = 0;
                }
                else if (_sawAntigravityProcess)
                {
                    _agyMissingTicks++;
                    if (_agyMissingTicks >= 2)
                    {
                        _config.Enabled = true;
                        SaveConfig();
                        Close();
                        return;
                    }
                }
            }
            else
            {
                _agyMissingTicks = 0;
            }

            if (_config.Topmost && IsVisible && !_isClosing)
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
            }

            // 全屏游戏/视频避让 & 全屏关键提醒贴边出现状态机
            SyncFullscreenAndEdgeState();

            // 兜底校验：分辨率切换/拔掉副屏/DPI变更后确保宠物仍在当前有效屏幕工作区内
            if (!_isDragging && !_fullscreenPeekActive && IsVisible)
            {
                EnsureInsideScreenBounds(false);
            }


            var now = DateTime.Now;
            var stale = _tasks.Values
                .Where(t =>
                    (t.State == PetState.Running && (now - t.UpdatedAt).TotalMinutes > 10) ||
                    (t.State == PetState.BackgroundRunning && (
                        (t.TtlSec > 0 && (now - t.UpdatedAt).TotalSeconds >= t.TtlSec) ||
                        (!t.IsPersistentDaemon && t.TtlSec <= 0 && (now - t.UpdatedAt).TotalMinutes > 15) ||
                        (now - t.UpdatedAt).TotalMinutes > 60
                    )) ||
                    (t.State == PetState.Ready && _config.ReadyTimeoutSec > 0 && (now - t.UpdatedAt).TotalSeconds >= _config.ReadyTimeoutSec))
                .Select(t => t.ConversationId)
                .ToList();
            if (stale.Count > 0)
            {
                foreach (var k in stale) _tasks.Remove(k);
                RecomputeEffectiveState();
            }

            if (!string.IsNullOrEmpty(_unlockedBannerAcc) && _config.ReadyTimeoutSec > 0 &&
                (now - _unlockedBannerShownAt).TotalSeconds >= _config.ReadyTimeoutSec)
            {
                _unlockedBannerAcc = "";
                UpdateVisualState();
                SyncFullscreenAndEdgeState();
            }

            if (!string.IsNullOrEmpty(_availableUpdateVersion) && !_isUpdatingSelf &&
                _config.ReadyTimeoutSec > 0 && (now - _updatePromptShownAt).TotalSeconds >= _config.ReadyTimeoutSec)
            {
                _availableUpdateVersion = "";
                _availableUpdateUrl = "";
                _availableUpdateZipUrl = "";
                UpdateVisualState();
                SyncFullscreenAndEdgeState();
            }

            if (_config.AutoWalk && !_config.SnapToAgy && IsVisible && _state == PetState.Idle &&
                _transient == TransientAction.None && !_isDragging && !_stageGrid.IsMouseOver && !_fullscreenPeekActive && string.IsNullOrEmpty(_dockSide))
            {
                if (now >= _nextWalkAt)
                {
                    StartRandomWalk();
                    _nextWalkAt = now.AddSeconds(_rng.Next(16, 28));
                }
            }
        }

        // 窗口跟随：普通窗口贴右上外侧；最大化/右侧无空间贴右上内侧（标题栏按钮下方）；
        // 窗口最小化或关闭时不动作，宠物在原地独立展示
        private void OnWindowFollowTick(object sender, EventArgs e)
        {
            if (_isClosing || _isDragging || !IsVisible) return;
            if (_bubbleExpanded || _fullscreenPeekActive || !string.IsNullOrEmpty(_dockSide)) return;

            RECT agyRect;
            IntPtr agyHwnd;
            if (!TryGetAntigravityWindowRect(out agyRect, out agyHwnd)) return;

            var src = PresentationSource.FromVisual(this);
            double scaleX = 1.0, scaleY = 1.0;
            if (src != null && src.CompositionTarget != null)
            {
                scaleX = src.CompositionTarget.TransformToDevice.M11;
                scaleY = src.CompositionTarget.TransformToDevice.M22;
            }
            double winLeft = agyRect.Left / scaleX;
            double winRight = agyRect.Right / scaleX;
            double winTop = agyRect.Top / scaleY;
            double winBottom = agyRect.Bottom / scaleY;

            if (!_config.SnapToAgy)
            {
                // 自由活动模式：宠物身体矩形与编辑器窗口相交（挨着/重合）才吸附右上角；完全拖离则放任自由
                double bodyLeft = Left + 48.0 * _config.Scale;
                double bodyRight = Left + Width - 48.0 * _config.Scale;
                double bodyTop = Top + 60.0 * _config.Scale;
                double bodyBottom = Top + Height - 10.0 * _config.Scale;
                bool overlapsEditor = bodyRight > winLeft && bodyLeft < winRight && bodyBottom > winTop && bodyTop < winBottom;
                if (!overlapsEditor) return;
                if (_transient == TransientAction.Walk) CancelWalk();
            }
            else if (_transient == TransientAction.Walk)
            {
                return;
            }

            var wa = GetCurrentMonitorWorkArea();
            bool maximized = IsZoomed(agyHwnd);
            double targetLeft;
            double targetTop;
            if (!maximized && (wa.Right - winRight) >= (Width + 12))
            {
                // 普通窗口：右上外侧
                targetLeft = Math.Round(winRight + 6);
                targetTop = Math.Round(winTop + 10);
            }
            else
            {
                // 最大化或右侧无空间：右上内侧（标题栏按钮下方）
                targetLeft = Math.Round(winRight - Width - 20);
                targetTop = Math.Round(winTop + 44);
            }
            if (targetTop < wa.Top) targetTop = wa.Top;
            if (targetLeft > wa.Right - Width) targetLeft = wa.Right - Width;
            if (targetLeft < wa.Left) targetLeft = wa.Left;

            // 距目标足够近（<24px）则视为已到位，避免原地抖动；重合回位时平滑趋近目标
            if (Math.Abs(Left - targetLeft) < 24 && Math.Abs(Top - targetTop) < 24)
            {
                return;
            }
            double k = _config.SnapToAgy ? 1.0 : 0.28;
            Left += (targetLeft - Left) * k;
            Top += (targetTop - Top) * k;
        }

        private void UpdateProceduralAnimation(double dt)
        {
            _animTimeSec += dt;
            _typingTapPulse = Math.Max(0.0, _typingTapPulse - dt * 5.8);

            double targetScaleX = 1.0;
            double targetScaleY = 1.0;
            double targetRot = 0.0;
            double targetY = 0.0;
            bool isTypingNow = false;

            bool isDockedCompact = !string.IsNullOrEmpty(_dockSide) && !_dockPeekOut && !_fullscreenPeekActive;
            UpdateBoredomStateMachine(dt, isDockedCompact);

            if (!(_isDragging && _movedDuringDrag) && !isDockedCompact)
            {
                DateTime now = DateTime.UtcNow;
                while (_keyWindow.Count > 0 && (now - _keyWindow.Peek()).TotalSeconds > 1.5)
                {
                    _keyWindow.Dequeue();
                }
                bool isTypingActive = _config.KeyMouseInteract &&
                                      _state == PetState.Idle &&
                                      !HasPendingApproval() &&
                                      _transient == TransientAction.None &&
                                      (now - _lastKeyAt).TotalSeconds < 2.0;

                if (_transient == TransientAction.Walk)
                {
                    double wPhase = _animTimeSec * 9.5;
                    double hop = Math.Abs(Math.Sin(wPhase));
                    targetY = -hop * (7.5 * _config.Scale);
                    targetRot = Math.Sin(wPhase) * 5.5;
                    targetScaleY = 0.96 + hop * 0.07;
                    targetScaleX = 1.0 / Math.Sqrt(targetScaleY);
                }
                else if (isTypingActive)
                {
                    isTypingNow = true;
                    int kCount = _keyWindow.Count;
                    if (kCount >= 8)
                    {
                        // 高频打字（> 5 次/秒）：大幅度欢快弹跳抖动 + 头顶眩晕金星
                        double tPhase = _animTimeSec * 22.0;
                        double jump = Math.Abs(Math.Sin(tPhase));
                        targetY = -jump * (9.5 * _config.Scale);
                        targetRot = Math.Sin(tPhase) * 9.5 + _typingTapSign * _typingTapPulse * 4.0;
                        targetScaleY = 0.88 + jump * 0.22;
                        targetScaleX = 1.0 / Math.Sqrt(targetScaleY);
                    }
                    else if (kCount >= 4)
                    {
                        // 中频打字：节奏加快，敲击压扁与跳跃感更强
                        double mPhase = _animTimeSec * 14.0;
                        double hop = Math.Abs(Math.Sin(mPhase));
                        targetY = -(hop * 6.5 + _typingTapPulse * 3.0) * _config.Scale;
                        targetRot = _typingTapSign * _typingTapPulse * 9.5 + Math.Sin(mPhase) * 4.5;
                        targetScaleY = 1.0 - _typingTapPulse * 0.18 + hop * 0.06;
                        targetScaleX = 1.0 / Math.Sqrt(Math.Max(0.72, targetScaleY));
                    }
                    else
                    {
                        // 低频打字：每次敲击干脆果冻下压 + 左右交替点头 + 微弹
                        targetY = -Math.Sin(_typingTapPulse * Math.PI) * (4.0 * _config.Scale);
                        targetRot = _typingTapSign * _typingTapPulse * 7.0;
                        targetScaleY = 1.0 - _typingTapPulse * 0.14;
                        targetScaleX = 1.0 + _typingTapPulse * 0.12;
                    }
                }
                else if (_transient == TransientAction.None)
                {
                    switch (_state)
                    {
                        case PetState.Running:
                        {
                            double rPhase = _animTimeSec * 3.4;
                            targetY = -Math.Max(0.0, Math.Sin(rPhase)) * (2.0 * _config.Scale);
                            targetRot = Math.Sin(rPhase * 0.5) * 1.8;
                            targetScaleY = 1.0 + Math.Sin(rPhase) * 0.022;
                            targetScaleX = 1.0 - Math.Sin(rPhase) * 0.015;
                            break;
                        }
                        case PetState.BackgroundRunning:
                        {
                            double bgPhase = _animTimeSec * 1.8;
                            double breath = Math.Sin(bgPhase);
                            targetY = breath * (0.7 * _config.Scale);
                            targetScaleY = 1.0 + breath * 0.016;
                            targetScaleX = 1.0 - breath * 0.01;
                            if (now >= _nextBgMoonAt)
                            {
                                _nextBgMoonAt = now.AddSeconds(2.5);
                                ShowHeadOverlay("🌙", Color.FromArgb(215, 30, 27, 75), Color.FromRgb(199, 210, 254), 1.9, true);
                            }
                            break;
                        }
                        case PetState.NeedsInput:
                        {
                            double nPhase = _animTimeSec * 4.5;
                            targetY = -Math.Abs(Math.Sin(nPhase)) * (2.5 * _config.Scale);
                            targetScaleY = 1.0 + Math.Sin(nPhase * 2.0) * 0.025;
                            break;
                        }
                        case PetState.Ready:
                        {
                            double readyPhase = _animTimeSec * 6.0;
                            targetY = -Math.Abs(Math.Sin(readyPhase)) * (5.5 * _config.Scale);
                            targetRot = Math.Sin(readyPhase) * 4.0;
                            break;
                        }
                        case PetState.Blocked:
                        {
                            targetRot = Math.Sin(_animTimeSec * 14.0) * 2.5;
                            break;
                        }
                        default:
                        {
                            if (_boredomTier == BoredomTier.Sleeping)
                            {
                                // 睡觉：微压扁身体、放慢呼吸频率
                                double sleepBreath = Math.Sin(_animTimeSec * 1.1);
                                targetScaleY = 0.90 + sleepBreath * 0.015;
                                targetScaleX = 1.07 - sleepBreath * 0.010;
                                targetRot = 3.0;
                            }
                            else
                            {
                                // 待机：脚底固定，轻微周期性呼吸缩放
                                double breath = Math.Sin(_animTimeSec * 2.3);
                                targetScaleY = 1.0 + breath * 0.022;
                                targetScaleX = 1.0 - breath * 0.012;
                            }
                            break;
                        }
                    }
                }

                // 点击/互动果冻弹性缩放（Squash & Stretch）阻尼回弹
                if (_bounceElapsedSec >= 0.0)
                {
                    _bounceElapsedSec += dt;
                    const double duration = 0.48;
                    double p = _bounceElapsedSec / duration;
                    if (p >= 1.0)
                    {
                        _bounceElapsedSec = -1.0;
                        _bounceWithHop = false;
                    }
                    else
                    {
                        double env = Math.Exp(-5.5 * p);
                        double osc = Math.Cos(p * Math.PI * 3.5);
                        double squash = -0.22 * env * osc;
                        targetScaleY += squash;
                        targetScaleX -= squash * 0.85;
                        if (_bounceWithHop && p <= 0.65)
                        {
                            targetY += -Math.Sin((p / 0.65) * Math.PI) * (13.0 * _config.Scale);
                        }
                    }
                }
            }

            if (_transient != TransientAction.Walk)
            {
                if (_isDragging || isDockedCompact || _boredomTier == BoredomTier.Sleeping)
                {
                    _flipX = false;
                }
                else if (_lookAroundLeftSec > 0.0)
                {
                    _flipX = _boredLookFlipX;
                }
                else if (_config.EyeFollow)
                {
                    _flipX = _mouseFlipX;
                }
                else
                {
                    _flipX = false;
                }
            }

            if (_zoomiesSec > 0 && !isDockedCompact && !(_isDragging && _movedDuringDrag))
            {
                double zp = _animTimeSec * 16.0;
                targetY += -Math.Abs(Math.Sin(zp)) * (9.0 * _config.Scale);
                targetRot += Math.Sin(zp) * 6.0;
            }
            if (_jellyAmp > 0.002)
            {
                double j = Math.Sin(_jellyPhase) * _jellyAmp;
                targetScaleX *= (1.0 + j);
                targetScaleY *= (1.0 - j);
                _jellyAmp *= 0.90;
                _jellyPhase += dt * 24.0;
            }
            double lerp = isTypingNow ? 0.58 : 0.35;
            _animScale.ScaleX += (targetScaleX - _animScale.ScaleX) * lerp;
            _animScale.ScaleY += (targetScaleY - _animScale.ScaleY) * lerp;
            _animRotate.Angle += (targetRot - _animRotate.Angle) * lerp;
            _animTranslate.Y += (targetY - _animTranslate.Y) * (isTypingNow ? 0.62 : 0.42);
            _facingScale.ScaleX = _flipX ? -1.0 : 1.0;
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            if (_transient == TransientAction.Walk)
            {
                double step = 3.2 * _config.Scale;
                double diff = _walkTargetLeft - Left;
                if (Math.Abs(diff) <= step)
                {
                    Left = _walkTargetLeft;
                    CancelWalk();
                }
                else
                {
                    Left += Math.Sign(diff) * step;
                }
            }

            double restAngle = 0.0;
            if (!_isDragging && !string.IsNullOrEmpty(_dockSide) && !_fullscreenPeekActive)
            {
                bool hoverAllowed = DateTime.Now >= _dockIgnoreHoverUntil;
                bool activeHover = (hoverAllowed && IsCursorInDockedZone(_dockSide)) || _bubbleExpanded || HasUrgentNotification();
                bool prevPeek = _dockPeekOut;
                if (activeHover)
                {
                    _dockPeekOut = true;
                    _dockHoverLastSeen = DateTime.Now;
                }
                else if (_dockPeekOut && (DateTime.Now - _dockHoverLastSeen).TotalMilliseconds > 260)
                {
                    _dockPeekOut = false;
                }
                if (prevPeek != _dockPeekOut)
                {
                    UpdateVisualState();
                }

                double targetLeft = GetDockedTargetLeft(_dockSide, _dockPeekOut);
                if (Math.Abs(Left - targetLeft) > 0.8)
                {
                    Left += (targetLeft - Left) * 0.25;
                }
                restAngle = _dockPeekOut ? 0.0 : (_dockSide == "right" ? -14.0 : 14.0);
                _bubbleHost.HorizontalAlignment = _dockPeekOut
                    ? ((_dockSide == "right") ? HorizontalAlignment.Left : HorizontalAlignment.Right)
                    : HorizontalAlignment.Center;
                _floorShadow.Opacity = _dockPeekOut ? 0.16 : 0.0;
            }
            else if (!_isDragging && !_fullscreenPeekActive)
            {
                if (_bubbleHost.HorizontalAlignment != HorizontalAlignment.Center)
                {
                    _bubbleHost.HorizontalAlignment = HorizontalAlignment.Center;
                }
                _floorShadow.Opacity = 0.22;
            }

            if (_isDragging && _movedDuringDrag)
            {
                double dangle = Math.Sin(Environment.TickCount / 140.0) * 3.5;
                double target = _dragTargetAngle + dangle;
                _dragCurrentAngle += (target - _dragCurrentAngle) * 0.35;
                _dragTargetAngle *= 0.78;
                _dragRotate.Angle = _dragCurrentAngle;
                _dragScale.ScaleX += (0.94 - _dragScale.ScaleX) * 0.35;
                _dragScale.ScaleY += (1.07 - _dragScale.ScaleY) * 0.35;
            }
            else if (Math.Abs(_dragCurrentAngle - restAngle) > 0.1 || Math.Abs(_dragScale.ScaleX - 1.0) > 0.005)
            {
                _dragCurrentAngle += (restAngle - _dragCurrentAngle) * 0.32;
                if (Math.Abs(_dragCurrentAngle - restAngle) < 0.1) _dragCurrentAngle = restAngle;
                _dragRotate.Angle = _dragCurrentAngle;
                _dragScale.ScaleX += (1.0 - _dragScale.ScaleX) * 0.35;
                _dragScale.ScaleY += (1.0 - _dragScale.ScaleY) * 0.35;
            }

            UpdateProceduralAnimation(0.016);

            // 全形态互动效果 + 骑狗 60 FPS 骨骼驱动 + 粒子特效更新（每帧执行）
            try { UpdateInteractEffects(0.016); UpdateRidingRig(0.016); UpdateFxParticles(0.016); } catch { }

            double frameInterval = (_isDragging && _movedDuringDrag) ? 0.09
                : ((_state == PetState.Idle && _transient == TransientAction.None) ? 0.22 : 0.14);
            _animTickAcc += 0.016;
            if (_animTickAcc >= frameInterval)
            {
                _animTickAcc = 0;
                _animFrame++;

                if (_transient == TransientAction.Wave || _transient == TransientAction.Jump)
                {
                    _transientFramesLeft--;
                    if (_transientFramesLeft <= 0)
                    {
                        _transient = TransientAction.None;
                        _animFrame = 0;
                    }
                }
                RenderCurrentFrame();
            }
            else if (_state == PetState.Idle && _transient == TransientAction.None && _config.EyeFollow)
            {
                RenderCurrentFrame();
            }
            else if (_rigActive)
            {
                // 骨骼模式下序列帧不轮播，但仍需状态切换时重绘
                RenderCurrentFrame();
            }

            if (!string.IsNullOrEmpty(_unlockedBannerAcc) && _config.ReadyTimeoutSec > 0 && DateTime.Now >= _unlockedBannerShownAt.AddSeconds(_config.ReadyTimeoutSec))
            {
                _unlockedBannerAcc = "";
                UpdateVisualState();
            }

            bool showHalo = _state != PetState.Idle || HasPendingApproval() || !string.IsNullOrEmpty(_availableUpdateVersion) || !string.IsNullOrEmpty(_unlockedBannerAcc);
            if (showHalo)
            {
                double t = Environment.TickCount / 260.0;
                _statusHalo.Opacity = 0.55 + Math.Sin(t) * 0.20;
            }
            else
            {
                _statusHalo.Opacity = 0;
            }
        }

        private void RenderCurrentFrame()
        {
            if (_currentPack == null || !EnsurePackLoaded(_currentPack)) return;

            if (_isDragging && _movedDuringDrag) { SetRowFrame(4); return; }
            if (_transient == TransientAction.Wave) { SetRowFrame(3); return; }
            if (_transient == TransientAction.Jump) { SetRowFrame(4); return; }
            if (_transient == TransientAction.Walk)
            {
                if (_walkDir < 0)
                {
                    if (_currentPack.Rows[2].Count > 0)
                    {
                        _flipX = false;
                        SetRowFrame(2);
                    }
                    else
                    {
                        _flipX = true;
                        SetRowFrame(_currentPack.Rows[1].Count > 0 ? 1 : 0);
                    }
                }
                else
                {
                    _flipX = false;
                    SetRowFrame(1);
                }
                _facingScale.ScaleX = _flipX ? -1.0 : 1.0;
                return;
            }

            switch (_state)
            {
                case PetState.Running:
                    SetRowFrame((_currentPack.Id == "starry-catgirl" || _currentPack.Id == "starry-catgirl-sleepy") ? 0 : 7);
                    break;
                case PetState.BackgroundRunning: SetRowFrame(0); break;
                case PetState.NeedsInput: SetRowFrame(6); break;
                case PetState.Blocked: SetRowFrame(5); break;
                case PetState.Ready: SetRowFrame(8); break;
                default:
                    BitmapSource lookFrame;
                    int lookIdx;
                    if (_config.EyeFollow && TryGetMouseLookFrame(out lookFrame, out lookIdx))
                    {
                        _spriteImage.Source = ComposeFrameWithAccessory(lookFrame, _currentPack.Id, GetEffectiveAccessoryId(), 9, lookIdx);
                    }
                    else
                    {
                        SetRowFrame(0);
                    }
                    break;
            }
        }

        private void SetRowFrame(int rowIdx)
        {
            if (_currentPack == null) return;
            int actualRow = (rowIdx >= 0 && rowIdx < _currentPack.Rows.Length && _currentPack.Rows[rowIdx].Count > 0)
                ? rowIdx
                : 0;
            var list = _currentPack.Rows[actualRow];
            if (list.Count == 0) return;
            int frameIdx = _animFrame % list.Count;
            _spriteImage.Source = ComposeFrameWithAccessory(list[frameIdx], _currentPack.Id, GetEffectiveAccessoryId(), actualRow, frameIdx);
        }

        private bool TryGetMouseLookFrame(out BitmapSource frame, out int lookIdx)
        {
            frame = null;
            lookIdx = 0;
            if (_currentPack == null || _currentPack.LookFrames.Count < 8 || !IsVisible) return false;

            try
            {
                POINT pt;
                if (!GetCursorPos(out pt)) return false;

                double mx = pt.X;
                double my = pt.Y;
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    Point logical = src.CompositionTarget.TransformFromDevice.Transform(new Point(mx, my));
                    mx = logical.X;
                    my = logical.Y;
                }

                double cx = Left + Width * 0.5;
                double cy = Top + Height * 0.62;
                double dx = mx - cx;
                if (_flipX) dx = -dx;
                double dy = my - cy;
                double dist = Math.Sqrt(dx * dx + dy * dy);

                if (dist > 420.0 || dist < 26.0) return false;

                double deg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                if (deg < 0) deg += 360.0;
                int count = _currentPack.LookFrames.Count;
                int idx = (int)Math.Round(deg / (360.0 / count)) % count;
                lookIdx = idx;
                frame = _currentPack.LookFrames[idx];
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void ReportTaskState(string conversationId, PetState newState, string message, string title, bool isToolCall, string messageEn = "", string toolPhase = "", bool isBackground = false, string parentConversationId = "", bool isPersistentDaemon = false, int bgTtlSec = 0, bool isSystemWakeup = false, string inputHash = "")
        {
            if (string.IsNullOrWhiteSpace(conversationId)) conversationId = "default";
            bool isActiveRun = newState == PetState.Running || newState == PetState.BackgroundRunning;

            if (!isActiveRun)
            {
                _toolDebounceTimer.Stop();
                _toolIdleGapTimer.Stop();
                _pendingToolConvId = "";
                ApplyTaskStateCore(conversationId, newState, message, title, isToolCall, messageEn, toolPhase, isBackground, parentConversationId, isPersistentDaemon, bgTtlSec, isSystemWakeup, inputHash);
                return;
            }

            if (toolPhase == "start")
            {
                _toolIdleGapTimer.Stop();
                TaskItem curTask;
                bool prevWasToolStart = _tasks.TryGetValue(conversationId, out curTask) &&
                    (curTask.State == PetState.Running || curTask.State == PetState.BackgroundRunning) &&
                    curTask.ToolPhase == "start";
                double elapsedMs = (DateTime.Now - _lastToolDisplayAt).TotalMilliseconds;

                if (prevWasToolStart && elapsedMs < ToolMinDisplayMs)
                {
                    _pendingToolConvId = conversationId;
                    _pendingToolMsg = message ?? "";
                    _pendingToolMsgEn = messageEn ?? "";
                    _pendingToolTitle = title ?? "";
                    _pendingToolIsCall = isToolCall;
                    if (!_toolDebounceTimer.IsEnabled)
                    {
                        _toolDebounceTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, ToolMinDisplayMs - elapsedMs));
                        _toolDebounceTimer.Start();
                    }
                    return;
                }

                _toolDebounceTimer.Stop();
                _pendingToolConvId = "";
                _lastToolDisplayAt = DateTime.Now;
                ApplyTaskStateCore(conversationId, newState, message, title, isToolCall, messageEn, "start", isBackground, parentConversationId, isPersistentDaemon, bgTtlSec, isSystemWakeup, inputHash);
                return;
            }

            if (toolPhase == "end")
            {
                _toolDebounceTimer.Stop();
                _pendingToolConvId = "";
                // 工具结束立刻清除上一条工具文案，进入空档过渡态并启动 1.2s 回退计时
                ApplyTaskStateCore(conversationId, newState, "⚡", title, false, "⚡", "end", isBackground, parentConversationId, isPersistentDaemon, bgTtlSec, isSystemWakeup, inputHash);
                _toolIdleGapTimer.Stop();
                _toolIdleGapTimer.Interval = TimeSpan.FromMilliseconds(ToolIdleGapMs);
                _toolIdleGapTimer.Start();
                return;
            }

            _toolDebounceTimer.Stop();
            _toolIdleGapTimer.Stop();
            _pendingToolConvId = "";
            ApplyTaskStateCore(conversationId, newState, message, title, isToolCall, messageEn, toolPhase, isBackground, parentConversationId, isPersistentDaemon, bgTtlSec, isSystemWakeup, inputHash);
        }

        private void ApplyTaskStateCore(string conversationId, PetState newState, string message, string title, bool isToolCall, string messageEn, string toolPhase, bool isBackground, string parentConversationId, bool isPersistentDaemon = false, int bgTtlSec = 0, bool isSystemWakeup = false, string inputHash = "")
        {
            bool isPreview = conversationId.Equals("preview", StringComparison.OrdinalIgnoreCase);
            if (!isPreview && !isBackground && newState == PetState.Running && toolPhase == "thinking")
            {
                _lastTurnStartAt[conversationId] = DateTime.Now;
                _lastTurnIsWakeup[conversationId] = isSystemWakeup;
                _lastTurnInputHash[conversationId] = inputHash ?? "";
            }
            if (!isPreview && !isBackground && (newState == PetState.Ready || newState == PetState.Idle))
            {
                string curHash = "";
                _lastTurnInputHash.TryGetValue(conversationId, out curHash);
                var bgChildren = _tasks.Values
                    .Where(t => t.State == PetState.BackgroundRunning && !t.IsPersistentDaemon &&
                        string.Equals(t.ParentConversationId, conversationId, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                foreach (var bgItem in bgChildren)
                {
                    if (!bgItem.SeenParentStop)
                    {
                        // 首次遇到父会话 Stop：说明主回合暂停等待后台任务，标记并保留
                        bgItem.SeenParentStop = true;
                    }
                    else if (string.IsNullOrEmpty(curHash) || string.IsNullOrEmpty(bgItem.InputHash) ||
                             string.Equals(bgItem.InputHash, curHash, StringComparison.Ordinal))
                    {
                        // 第二次遇到同输入（或系统唤醒）父会话 Stop：后台任务已完成并收尾，自动摘除
                        _tasks.Remove(bgItem.ConversationId);
                    }
                }
            }
            if (!isPreview)
            {
                _lastConversationId = conversationId;
                if (!string.IsNullOrWhiteSpace(title)) _activeTitle = title;
                UpdateRecentConversation(conversationId, title, StateToApiString(newState));
            }

            if (isToolCall && (newState == PetState.Running || newState == PetState.BackgroundRunning))
            {
                _config.ToolCallsCount++;
            }

            PetState prevState = _state;
            if (newState == PetState.Idle)
            {
                _tasks.Remove(conversationId);
            }
            else
            {
                string existingTitle = _tasks.ContainsKey(conversationId) ? _tasks[conversationId].Title : "";
                string existingParent = _tasks.ContainsKey(conversationId) ? _tasks[conversationId].ParentConversationId : "";
                string useTitle = !string.IsNullOrWhiteSpace(title) ? title : existingTitle;
                string useParent = !string.IsNullOrWhiteSpace(parentConversationId) ? parentConversationId : existingParent;
                if (newState == PetState.Ready && prevState != PetState.Ready && !isPreview)
                {
                    int prevDone = _config.CompletedTasksCount;
                    _config.CompletedTasksCount = prevDone + 1;
                    string newly = GetNewlyUnlockedAccessory(prevDone, _config.CompletedTasksCount);
                    if (!string.IsNullOrEmpty(newly))
                    {
                        _unlockedBannerAcc = newly;
                        _unlockedBannerShownAt = DateTime.Now;
                    }
                    if (string.Equals(_config.Accessory, "surprise", StringComparison.OrdinalIgnoreCase) && IsAccessorySupportedForCurrentSkin())
                    {
                        AdvanceSurprisePairOnTaskComplete();
                    }
                }
                _tasks[conversationId] = new TaskItem
                {
                    ConversationId = conversationId,
                    ParentConversationId = useParent,
                    Title = useTitle,
                    State = newState,
                    IsBackground = isBackground || newState == PetState.BackgroundRunning,
                    IsPersistentDaemon = isPersistentDaemon,
                    TtlSec = bgTtlSec,
                    InputHash = inputHash ?? "",
                    Message = message ?? "",
                    MessageEn = messageEn ?? "",
                    ToolPhase = toolPhase ?? "",
                    UpdatedAt = DateTime.Now
                };
                if (_transient == TransientAction.Walk) CancelWalk();
                InterruptBoredom(true);
            }

            RecomputeEffectiveState();

            if (_config.SoundAlert && !isPreview && newState != prevState &&
                (newState == PetState.Ready || newState == PetState.NeedsInput))
            {
                PlayPetSound(StateToApiString(newState));
            }
            UpdateAccessoryVisual();
            SyncFullscreenAndEdgeState();
        }

        private void PlayPetSound(string stateKey)
        {
            try
            {
                string wavPath;
                if (_currentPack != null && _currentPack.Sounds != null &&
                    _currentPack.Sounds.TryGetValue(stateKey, out wavPath) && File.Exists(wavPath))
                {
                    using (var sp = new SoundPlayer(wavPath))
                    {
                        sp.Play();
                    }
                    return;
                }
                if (stateKey == "ready" || stateKey == "needs_input") SystemSounds.Asterisk.Play();
            }
            catch { }
        }

        private static Color ParseHexColor(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            try
            {
                object parsed = ColorConverter.ConvertFromString(hex.Trim());
                if (parsed is Color) return (Color)parsed;
            }
            catch { }
            return fallback;
        }

        private static string GetNewlyUnlockedAccessory(int prevDone, int newDone)
        {
            if (prevDone < 200 && newDone >= 200) return "surprise";
            if (prevDone < 150 && newDone >= 150) return "slot4";
            if (prevDone < 100 && newDone >= 100) return "slot3";
            if (prevDone < 50 && newDone >= 50) return "slot2";
            if (prevDone < 20 && newDone >= 20) return "slot1";
            return "";
        }

        private string GetAccessoryDisplayName(string acc)
        {
            string norm = (acc ?? "").ToLowerInvariant();
            if (norm == "surprise") return T("惊喜模式", "Surprise Mode");
            SurpriseItem starter = GetStarterAccessoryItem(norm);
            if (starter != null) return T(starter.NameZh, starter.NameEn);
            switch (norm)
            {
                case "slot1": return T("神秘配饰 1", "Starter #1");
                case "slot2": return T("神秘配饰 2", "Starter #2");
                case "slot3": return T("神秘配饰 3", "Starter #3");
                case "slot4": return T("神秘配饰 4", "Starter #4");
                default: return acc ?? "";
            }
        }

        private static void DrawAccessoryPixels(string acc, int cx, int cy, int ey, int headY, int frame, Action<int, int, byte, byte, byte, byte> px)
        {
            if (acc == "glasses")
            {
                int gy = ey + 1;
                px(cx - 8, gy, 30, 41, 59, 255);
                px(cx + 7, gy, 30, 41, 59, 255);
                for (int x = cx - 2; x <= cx + 1; x++) px(x, gy, 15, 23, 42, 255);
                for (int x = cx - 7; x <= cx - 2; x++) px(x, gy, 15, 23, 42, 255);
                for (int x = cx - 6; x <= cx - 3; x++) for (int y = gy + 1; y <= gy + 2; y++) px(x, y, 30, 41, 59, 240);
                px(cx - 6, gy + 1, 56, 189, 248, 255);
                px(cx - 5, gy + 1, 224, 242, 254, 255);
                px(cx - 5, gy + 2, 56, 189, 248, 255);
                for (int x = cx + 1; x <= cx + 6; x++) px(x, gy, 15, 23, 42, 255);
                for (int x = cx + 2; x <= cx + 5; x++) for (int y = gy + 1; y <= gy + 2; y++) px(x, y, 30, 41, 59, 240);
                px(cx + 2, gy + 1, 56, 189, 248, 255);
                px(cx + 3, gy + 1, 224, 242, 254, 255);
                px(cx + 3, gy + 2, 56, 189, 248, 255);
            }
            else if (acc == "cap")
            {
                for (int x = cx - 4; x <= cx + 3; x++) px(x, headY - 4, 56, 189, 248, 255);
                for (int x = cx - 6; x <= cx + 5; x++) px(x, headY - 3, 14, 165, 233, 255);
                for (int x = cx - 7; x <= cx + 5; x++) for (int y = headY - 2; y <= headY - 1; y++) px(x, y, 2, 132, 199, 255);
                px(cx - 1, headY - 2, 248, 250, 252, 255);
                px(cx, headY - 2, 250, 204, 21, 255);
                for (int x = cx - 5; x <= cx + 8; x++) px(x, headY, 3, 105, 161, 255);
                for (int x = cx + 2; x <= cx + 9; x++) px(x, headY + 1, 7, 89, 133, 255);
            }
            else if (acc == "crown")
            {
                for (int x = cx - 5; x <= cx + 4; x++) { px(x, headY - 1, 250, 204, 21, 255); px(x, headY, 217, 119, 6, 255); }
                px(cx - 5, headY - 2, 250, 204, 21, 255); px(cx - 5, headY - 3, 253, 224, 71, 255); px(cx - 5, headY - 4, 254, 249, 195, 255);
                px(cx + 4, headY - 2, 250, 204, 21, 255); px(cx + 4, headY - 3, 253, 224, 71, 255); px(cx + 4, headY - 4, 254, 249, 195, 255);
                for (int x = cx - 2; x <= cx + 1; x++) px(x, headY - 2, 250, 204, 21, 255);
                px(cx - 1, headY - 3, 253, 224, 71, 255); px(cx, headY - 3, 253, 224, 71, 255);
                px(cx - 1, headY - 4, 253, 224, 71, 255); px(cx, headY - 4, 253, 224, 71, 255);
                px(cx - 1, headY - 5, 254, 249, 195, 255); px(cx, headY - 5, 254, 249, 195, 255);
                px(cx - 1, headY - 2, 56, 189, 248, 255); px(cx, headY - 2, 186, 230, 253, 255);
                px(cx - 4, headY - 1, 244, 63, 94, 255);
                px(cx + 3, headY - 1, 244, 63, 94, 255);
            }
            else if (acc == "coffee")
            {
                int cupX = cx + 8;
                int cupY = cy + 1;
                for (int x = cupX; x <= cupX + 3; x++) for (int y = cupY + 1; y <= cupY + 5; y++) px(x, y, 248, 250, 252, 255);
                for (int y = cupY + 1; y <= cupY + 5; y++) px(cupX + 4, y, 203, 213, 225, 255);
                px(cupX, cupY, 248, 250, 252, 255); px(cupX + 4, cupY, 226, 232, 240, 255);
                px(cupX + 1, cupY, 120, 53, 15, 255); px(cupX + 2, cupY, 146, 64, 14, 255); px(cupX + 3, cupY, 120, 53, 15, 255);
                for (int x = cupX + 1; x <= cupX + 3; x++) px(x, cupY + 3, 217, 119, 6, 255);
                px(cupX + 5, cupY + 1, 226, 232, 240, 255);
                px(cupX + 6, cupY + 2, 226, 232, 240, 255);
                px(cupX + 6, cupY + 3, 203, 213, 225, 255);
                px(cupX + 5, cupY + 4, 203, 213, 225, 255);
                int steamOff = frame % 2;
                px(cupX + 1, cupY - 2 - steamOff, 226, 232, 240, 220);
                px(cupX + 2, cupY - 3 - steamOff, 203, 213, 225, 170);
                px(cupX + 3, cupY - 2 + steamOff, 226, 232, 240, 220);
                px(cupX + 4, cupY - 3 + steamOff, 203, 213, 225, 170);
            }
            else if (acc == "surprise")
            {
                // 惊喜模式礼盒像素图标（供 20x20 解锁气泡预览）
                for (int x = 5; x <= 14; x++) for (int y = 7; y <= 15; y++) px(x, y, 244, 63, 94, 255);
                for (int x = 4; x <= 15; x++) for (int y = 5; y <= 7; y++) px(x, y, 251, 113, 133, 255);
                for (int y = 5; y <= 15; y++) { px(9, y, 250, 204, 21, 255); px(10, y, 250, 204, 21, 255); }
                for (int x = 5; x <= 14; x++) px(x, 10, 250, 204, 21, 255);
                px(7, 3, 250, 204, 21, 255); px(8, 4, 253, 224, 71, 255);
                px(12, 3, 250, 204, 21, 255); px(11, 4, 253, 224, 71, 255);
            }
        }

        private BitmapSource CreateAccessoryIconBitmap(string acc)
        {
            if (string.IsNullOrEmpty(acc)) return null;
            BitmapSource cached;
            if (_accIconCache.TryGetValue(acc, out cached)) return cached;

            const int gw = 20;
            const int gh = 20;
            byte[] ovR = new byte[gw * gh];
            byte[] ovG = new byte[gw * gh];
            byte[] ovB = new byte[gw * gh];
            byte[] ovA = new byte[gw * gh];

            Action<int, int, byte, byte, byte, byte> px = (x, y, r, g, b, a) =>
            {
                if (x < 0 || x >= gw || y < 0 || y >= gh) return;
                int idx = y * gw + x;
                ovR[idx] = r; ovG[idx] = g; ovB[idx] = b; ovA[idx] = a;
            };

            SurpriseItem starter = GetStarterAccessoryItem(acc);
            if (starter != null && starter.Pixels != null && starter.Pixels.Count > 0)
            {
                int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
                foreach (var pt in starter.Pixels)
                {
                    if (pt[0] < minX) minX = pt[0];
                    if (pt[0] > maxX) maxX = pt[0];
                    if (pt[1] < minY) minY = pt[1];
                    if (pt[1] > maxY) maxY = pt[1];
                }
                int ox = 10 - (minX + maxX) / 2;
                int oy = 10 - (minY + maxY) / 2;
                foreach (var pt in starter.Pixels)
                {
                    px(ox + pt[0], oy + pt[1], (byte)pt[2], (byte)pt[3], (byte)pt[4], (byte)pt[5]);
                }
            }
            else if (acc == "surprise") DrawAccessoryPixels(acc, 0, 0, 0, 0, 0, px);
            else if (acc == "glasses") DrawAccessoryPixels(acc, 10, 0, 7, 0, 0, px);
            else if (acc == "cap") DrawAccessoryPixels(acc, 9, 0, 0, 12, 0, px);
            else if (acc == "crown") DrawAccessoryPixels(acc, 10, 0, 0, 12, 0, px);
            else if (acc == "coffee") DrawAccessoryPixels(acc, -2, 8, 0, 0, 0, px);

            byte[] bgra = new byte[gw * gh * 4];
            int[] odx = new int[] { 1, -1, 0, 0 };
            int[] ody = new int[] { 0, 0, 1, -1 };
            for (int y = 0; y < gh; y++)
            {
                for (int x = 0; x < gw; x++)
                {
                    int i = y * gw + x;
                    byte a = ovA[i];
                    byte r = ovR[i], g = ovG[i], b = ovB[i];
                    if (a == 0)
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = x + odx[k], ny = y + ody[k];
                            if (nx >= 0 && nx < gw && ny >= 0 && ny < gh && ovA[ny * gw + nx] >= 220)
                            {
                                r = 15; g = 23; b = 42; a = 255;
                                break;
                            }
                        }
                    }
                    int bi = i * 4;
                    bgra[bi] = (byte)((b * a + 127) / 255);
                    bgra[bi + 1] = (byte)((g * a + 127) / 255);
                    bgra[bi + 2] = (byte)((r * a + 127) / 255);
                    bgra[bi + 3] = a;
                }
            }
            var bmp = BitmapSource.Create(gw, gh, 96, 96, PixelFormats.Pbgra32, null, bgra, gw * 4);
            bmp.Freeze();
            _accIconCache[acc] = bmp;
            return bmp;
        }

        private class SurpriseItem
        {
            public string Id;
            public string Slot;
            public string NameZh;
            public string NameEn;
            public List<int[]> Pixels;
        }

        private Dictionary<string, SurpriseItem> _surpriseCatalog;
        private readonly Random _surpriseRng = new Random();
        private string _debugAccessoryOverride = null;

        private void EnsureSurpriseCatalogLoaded(bool forceReload = false)
        {
            if (_surpriseCatalog != null && !forceReload) return;
            var map = new Dictionary<string, SurpriseItem>(StringComparer.OrdinalIgnoreCase);
            string baseFile = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "scripts", "surprise-base.json"));
            string userFile = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".antigravity-pet", "surprise-accessories", "manifest.json");
            var ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            foreach (string path in new[] { baseFile, userFile })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    var root = ser.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                    if (root == null || !root.ContainsKey("items")) continue;
                    var arr = root["items"] as object[];
                    if (arr == null) continue;
                    foreach (var obj in arr)
                    {
                        var d = obj as Dictionary<string, object>;
                        if (d == null) continue;
                        string id = d.ContainsKey("id") ? Convert.ToString(d["id"]) : "";
                        string slot = d.ContainsKey("slot") ? Convert.ToString(d["slot"]).ToLowerInvariant() : "";
                        string nameZh = d.ContainsKey("nameZh") ? Convert.ToString(d["nameZh"]) : id;
                        string nameEn = d.ContainsKey("nameEn") ? Convert.ToString(d["nameEn"]) : id;
                        var pxArr = d.ContainsKey("pixels") ? d["pixels"] as object[] : null;
                        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(slot) || pxArr == null) continue;
                        var pxList = new List<int[]>(pxArr.Length);
                        foreach (var pObj in pxArr)
                        {
                            var coords = pObj as object[];
                            if (coords == null || coords.Length < 5) continue;
                            int dx = Convert.ToInt32(coords[0]);
                            int dy = Convert.ToInt32(coords[1]);
                            int r = Convert.ToInt32(coords[2]);
                            int g = Convert.ToInt32(coords[3]);
                            int b = Convert.ToInt32(coords[4]);
                            int a = coords.Length >= 6 ? Convert.ToInt32(coords[5]) : 255;
                            pxList.Add(new[] { dx, dy, r, g, b, a });
                        }
                        map[id] = new SurpriseItem { Id = id, Slot = slot, NameZh = nameZh, NameEn = nameEn, Pixels = pxList };
                    }
                }
                catch { }
            }
            _surpriseCatalog = map;
        }

        private List<string> PickTwoDistinctSurpriseAccessories()
        {
            EnsureSurpriseCatalogLoaded(false);
            if (_surpriseCatalog == null || _surpriseCatalog.Count < 2) return new List<string>();
            var bySlot = new Dictionary<string, List<SurpriseItem>>();
            foreach (var it in _surpriseCatalog.Values)
            {
                if (!bySlot.ContainsKey(it.Slot)) bySlot[it.Slot] = new List<SurpriseItem>();
                bySlot[it.Slot].Add(it);
            }
            var slots = bySlot.Keys.ToList();
            if (slots.Count < 2) return new List<string>();
            string s1 = slots[_surpriseRng.Next(slots.Count)];
            var rest = slots.Where(s => s != s1).ToList();
            string s2 = rest[_surpriseRng.Next(rest.Count)];
            var l1 = bySlot[s1];
            var l2 = bySlot[s2];
            return new List<string> { l1[_surpriseRng.Next(l1.Count)].Id, l2[_surpriseRng.Next(l2.Count)].Id };
        }

        private void AdvanceSurprisePairOnTaskComplete()
        {
            EnsureSurpriseCatalogLoaded(false);
            if (_config.SurpriseCurrentPair == null || _config.SurpriseCurrentPair.Count < 2)
            {
                _config.SurpriseCurrentPair = PickTwoDistinctSurpriseAccessories();
                _config.SurpriseCountdown = _surpriseRng.Next(1, 6);
                SaveConfig();
                return;
            }
            _config.SurpriseCountdown--;
            if (_config.SurpriseCountdown <= 0)
            {
                _config.SurpriseCurrentPair = PickTwoDistinctSurpriseAccessories();
                _config.SurpriseCountdown = _surpriseRng.Next(1, 6);
                _composedFrameCache.Clear();
                SaveConfig();
            }
        }

        private void EnsureUserStarterAccessoriesLoaded()
        {
            EnsureSurpriseCatalogLoaded(false);
            if (_surpriseCatalog == null || _surpriseCatalog.Count == 0) return;
            bool valid = _config.UserStarterAccessories != null && _config.UserStarterAccessories.Count == 4 &&
                         _config.UserStarterAccessories.All(id => !string.IsNullOrEmpty(id) && _surpriseCatalog.ContainsKey(id));
            if (valid) return;
            var bySlot = new Dictionary<string, List<SurpriseItem>>();
            foreach (var it in _surpriseCatalog.Values)
            {
                if (it.Id != null && it.Id.StartsWith("base_", StringComparison.OrdinalIgnoreCase))
                {
                    if (!bySlot.ContainsKey(it.Slot)) bySlot[it.Slot] = new List<SurpriseItem>();
                    bySlot[it.Slot].Add(it);
                }
            }
            var slots = bySlot.Keys.OrderBy(_ => _surpriseRng.Next()).Take(4).ToList();
            if (slots.Count == 4)
            {
                _config.UserStarterAccessories = slots.Select(s => bySlot[s][_surpriseRng.Next(bySlot[s].Count)].Id).ToList();
                SaveConfig();
            }
        }

        private SurpriseItem GetStarterAccessoryItem(string acc)
        {
            EnsureUserStarterAccessoriesLoaded();
            if (_config.UserStarterAccessories == null || _config.UserStarterAccessories.Count < 4) return null;
            int idx = -1;
            if (acc == "slot1") idx = 0;
            else if (acc == "slot2") idx = 1;
            else if (acc == "slot3") idx = 2;
            else if (acc == "slot4") idx = 3;
            if (idx < 0) return null;
            SurpriseItem found;
            return _surpriseCatalog != null && _surpriseCatalog.TryGetValue(_config.UserStarterAccessories[idx], out found) ? found : null;
        }

        private static int GetAccessoryUnlockMilestone(string acc)
        {
            switch ((acc ?? "").Trim().ToLowerInvariant())
            {
                case "slot1": return 20;
                case "slot2": return 50;
                case "slot3": return 100;
                case "slot4": return 150;
                case "surprise": return 200;
                default: return 0;
            }
        }

        private static bool IsAccessoryUnlocked(string acc, int done, bool starUnlocked = false)
        {
            string norm = (acc ?? "").Trim().ToLowerInvariant();
            if (norm == "none" || string.IsNullOrEmpty(norm)) return true;
            if (starUnlocked) return true;
            int req = GetAccessoryUnlockMilestone(norm);
            return req > 0 && done >= req;
        }

        private bool IsAccessorySupportedForCurrentSkin()
        {
            return _currentPack == null || !_currentPack.IsCustom;
        }

        private string GetEffectiveAccessoryId()
        {
            if (!IsAccessorySupportedForCurrentSkin()) return "none";
            if (!string.IsNullOrEmpty(_debugAccessoryOverride)) return _debugAccessoryOverride;
            string pref = (_config.Accessory ?? "none").Trim().ToLowerInvariant();
            if (pref == "none" || pref == "auto" || string.IsNullOrEmpty(pref)) return "none";
            if (GetAccessoryUnlockMilestone(pref) <= 0) return "none";
            return IsAccessoryUnlocked(pref, _config.CompletedTasksCount, _config.AccessoriesStarUnlocked) ? pref : "none";
        }

        private void UpdateAccessoryVisual()
        {
            _composedFrameCache.Clear();
            RenderCurrentFrame();
        }

        private static void GetFrameMotionOffset(int row, int frame, out int bodyX, out int bodyY, out bool flipX)
        {
            bodyX = 0;
            bodyY = 0;
            flipX = false;
            switch (row)
            {
                case 0:
                    if (frame == 2 || frame == 3) bodyY = 1;
                    break;
                case 1:
                    if ((frame % 4) == 1 || (frame % 4) == 3) bodyY = -1;
                    break;
                case 2:
                    flipX = true;
                    if ((frame % 4) == 1 || (frame % 4) == 3) bodyY = -1;
                    break;
                case 3:
                    if ((frame % 2) == 1) bodyY = -1;
                    break;
                case 4:
                    int[] jOff = new int[] { 1, -2, -5, -2, 0 };
                    bodyY = jOff[frame % jOff.Length];
                    break;
                case 5:
                    bodyX = ((frame % 2) == 0) ? -1 : 1;
                    break;
                case 6:
                    if ((frame % 2) == 1) bodyY = -1;
                    break;
                case 7:
                    int[] wOff = new int[] { 0, 1, 0, -1, 0, 1 };
                    bodyY = wOff[frame % wOff.Length];
                    break;
                case 8:
                    int[] rOff = new int[] { 0, -2, -4, -1, 0, -2 };
                    bodyY = rOff[frame % rOff.Length];
                    break;
                default:
                    break;
            }
        }

        private static int GetSkinAccessoryHeadOffset(string skinId)
        {
            if (skinId == "flutter-dash") return -1;
            if (skinId == "android-bugdroid") return 1;
            return 0;
        }

        private BitmapSource ComposeFrameWithAccessory(BitmapSource baseFrame, string skinId, string acc, int row, int frame)
        {
            if (baseFrame == null || string.IsNullOrEmpty(acc) || acc == "none") return baseFrame;
            string cacheTag = acc;
            List<SurpriseItem> surpriseItems = null;
            if (acc == "slot1" || acc == "slot2" || acc == "slot3" || acc == "slot4")
            {
                SurpriseItem starter = GetStarterAccessoryItem(acc);
                if (starter == null) return baseFrame;
                surpriseItems = new List<SurpriseItem> { starter };
                cacheTag = acc + ":" + starter.Id;
            }
            else if (acc == "surprise")
            {
                EnsureSurpriseCatalogLoaded(false);
                if (_config.SurpriseCurrentPair == null || _config.SurpriseCurrentPair.Count < 2)
                {
                    _config.SurpriseCurrentPair = PickTwoDistinctSurpriseAccessories();
                    if (_config.SurpriseCountdown <= 0) _config.SurpriseCountdown = _surpriseRng.Next(1, 6);
                }
                if (_config.SurpriseCurrentPair == null || _config.SurpriseCurrentPair.Count == 0) return baseFrame;
                surpriseItems = new List<SurpriseItem>();
                foreach (string sid in _config.SurpriseCurrentPair.Take(2))
                {
                    SurpriseItem found;
                    if (_surpriseCatalog != null && _surpriseCatalog.TryGetValue(sid, out found)) surpriseItems.Add(found);
                }
                if (surpriseItems.Count == 0) return baseFrame;
                cacheTag = "surprise:" + string.Join("+", surpriseItems.Select(x => x.Id));
            }
            string key = skinId + "|" + cacheTag + "|" + row + "|" + frame;
            BitmapSource cached;
            if (_composedFrameCache.TryGetValue(key, out cached)) return cached;

            try
            {
                BitmapSource src = baseFrame;
                if (src.Format != PixelFormats.Bgra32)
                {
                    var converted = new FormatConvertedBitmap();
                    converted.BeginInit();
                    converted.Source = src;
                    converted.DestinationFormat = PixelFormats.Bgra32;
                    converted.EndInit();
                    src = converted;
                }

                int pw = src.PixelWidth;
                int ph = src.PixelHeight;
                int stride = pw * 4;
                byte[] pixels = new byte[stride * ph];
                src.CopyPixels(pixels, stride, 0);

                int bodyX, bodyY;
                bool flipX;
                GetFrameMotionOffset(row, frame, out bodyX, out bodyY, out flipX);
                int cx = 18 + bodyX;
                int cy = 22 + bodyY;
                int ey = cy - 7;
                int headY = cy - 11 + GetSkinAccessoryHeadOffset(skinId);

                const int gw = 36;
                const int gh = 39;

                Action<Action<Action<int, int, byte, byte, byte, byte>>, bool> blendLayer = (drawLayer, behindBodyOnly) =>
                {
                    byte[] ovR = new byte[gw * gh];
                    byte[] ovG = new byte[gw * gh];
                    byte[] ovB = new byte[gw * gh];
                    byte[] ovA = new byte[gw * gh];

                    Action<int, int, byte, byte, byte, byte> px = (x, y, r, g, b, a) =>
                    {
                        if (x < 0 || x >= gw || y < 0 || y >= gh) return;
                        int idx = y * gw + x;
                        ovR[idx] = r;
                        ovG[idx] = g;
                        ovB[idx] = b;
                        ovA[idx] = a;
                    };

                    drawLayer(px);

                    byte[] outA = (byte[])ovA.Clone();
                    int[] odx = new int[] { 1, -1, 0, 0 };
                    int[] ody = new int[] { 0, 0, 1, -1 };
                    for (int y = 0; y < gh; y++)
                    {
                        for (int x = 0; x < gw; x++)
                        {
                            int i = y * gw + x;
                            if (ovA[i] > 0) continue;
                            for (int k = 0; k < 4; k++)
                            {
                                int nx = x + odx[k];
                                int ny = y + ody[k];
                                if (nx >= 0 && nx < gw && ny >= 0 && ny < gh && ovA[ny * gw + nx] >= 220)
                                {
                                    ovR[i] = 15; ovG[i] = 23; ovB[i] = 42; outA[i] = 255;
                                    break;
                                }
                            }
                        }
                    }

                    double sx = pw / 192.0;
                    double sy = ph / 208.0;
                    for (int y = 0; y < gh; y++)
                    {
                        for (int x = 0; x < gw; x++)
                        {
                            int i = y * gw + x;
                            byte a = outA[i];
                            if (a == 0) continue;
                            int drawX = flipX ? (gw - 1 - x) : x;
                            int px0 = (int)Math.Floor((6.0 + drawX * 5.0) * sx);
                            int py0 = (int)Math.Floor((6.0 + y * 5.0) * sy);
                            int px1 = (int)Math.Ceiling((6.0 + (drawX + 1) * 5.0) * sx);
                            int py1 = (int)Math.Ceiling((6.0 + (y + 1) * 5.0) * sy);
                            for (int pyy = Math.Max(0, py0); pyy < Math.Min(ph, py1); pyy++)
                            {
                                for (int pxx = Math.Max(0, px0); pxx < Math.Min(pw, px1); pxx++)
                                {
                                    int pIdx = pyy * stride + pxx * 4;
                                    if (behindBodyOnly && pixels[pIdx + 3] >= 20) continue;
                                    if (a >= 250)
                                    {
                                        pixels[pIdx + 0] = ovB[i];
                                        pixels[pIdx + 1] = ovG[i];
                                        pixels[pIdx + 2] = ovR[i];
                                        pixels[pIdx + 3] = a;
                                    }
                                    else
                                    {
                                        double fa = a / 255.0;
                                        double ia = 1.0 - fa;
                                        pixels[pIdx + 0] = (byte)(ovB[i] * fa + pixels[pIdx + 0] * ia);
                                        pixels[pIdx + 1] = (byte)(ovG[i] * fa + pixels[pIdx + 1] * ia);
                                        pixels[pIdx + 2] = (byte)(ovR[i] * fa + pixels[pIdx + 2] * ia);
                                        pixels[pIdx + 3] = (byte)Math.Min(255, (int)(a + pixels[pIdx + 3] * ia));
                                    }
                                }
                            }
                        }
                    }
                };

                if (surpriseItems != null)
                {
                    Action<SurpriseItem, Action<int, int, byte, byte, byte, byte>> drawItem = (it, px) =>
                    {
                        int ax = cx;
                        int ay = it.Slot == "head" ? headY : (it.Slot == "face" ? ey : cy);
                        foreach (var pt in it.Pixels)
                        {
                            px(ax + pt[0], ay + pt[1], (byte)pt[2], (byte)pt[3], (byte)pt[4], (byte)pt[5]);
                        }
                    };
                    foreach (var it in surpriseItems.Where(s => s.Slot == "back")) blendLayer(px => drawItem(it, px), true);
                    foreach (var it in surpriseItems.Where(s => s.Slot != "back")) blendLayer(px => drawItem(it, px), false);
                }
                else
                {
                    blendLayer(px => DrawAccessoryPixels(acc, cx, cy, ey, headY, frame, px), false);
                }

                var wb = new WriteableBitmap(pw, ph, 96, 96, PixelFormats.Bgra32, null);
                wb.WritePixels(new Int32Rect(0, 0, pw, ph), pixels, stride, 0);
                wb.Freeze();
                _composedFrameCache[key] = wb;
                return wb;
            }
            catch
            {
                return baseFrame;
            }
        }

        private Rect GetCurrentMonitorWorkArea()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    IntPtr hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                    if (hMon != IntPtr.Zero)
                    {
                        MONITORINFO mi = new MONITORINFO();
                        mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                        if (GetMonitorInfo(hMon, ref mi))
                        {
                            double sx = 1.0, sy = 1.0;
                            var src = PresentationSource.FromVisual(this);
                            if (src != null && src.CompositionTarget != null)
                            {
                                sx = src.CompositionTarget.TransformFromDevice.M11;
                                sy = src.CompositionTarget.TransformFromDevice.M22;
                            }
                            double l = mi.rcWork.Left * sx;
                            double t = mi.rcWork.Top * sy;
                            double w = Math.Max(100.0, (mi.rcWork.Right - mi.rcWork.Left) * sx);
                            double h = Math.Max(100.0, (mi.rcWork.Bottom - mi.rcWork.Top) * sy);
                            return new Rect(l, t, w, h);
                        }
                    }
                }
            }
            catch { }
            return SystemParameters.WorkArea;
        }

        private bool IsCursorInDockedZone(string side)
        {
            try
            {
                POINT pt;
                if (!GetCursorPos(out pt)) return false;
                double mx = pt.X;
                double my = pt.Y;
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    Point logical = src.CompositionTarget.TransformFromDevice.Transform(new Point(mx, my));
                    mx = logical.X;
                    my = logical.Y;
                }
                if (_suppressDockedHoverUntilCursorMoves)
                {
                    if (_dockHoverAnchorNeedsCapture)
                    {
                        _dockTouchReleaseCursorPos = new Point(mx, my);
                        _dockHoverAnchorNeedsCapture = false;
                        return false;
                    }
                    if (Math.Abs(mx - _dockTouchReleaseCursorPos.X) < 16.0 &&
                        Math.Abs(my - _dockTouchReleaseCursorPos.Y) < 16.0)
                    {
                        return false;
                    }
                    _suppressDockedHoverUntilCursorMoves = false;
                }
                var wa = GetCurrentMonitorWorkArea();
                double minX, maxX;
                if (!_dockPeekOut)
                {
                    // 窄触发区：仅覆盖屏幕边缘露出的宠物半身与色块
                    double narrowW = Math.Round(68.0 * _config.Scale);
                    if (side == "right")
                    {
                        minX = wa.Right - narrowW;
                        maxX = wa.Right + 6.0;
                    }
                    else
                    {
                        minX = wa.Left - 6.0;
                        maxX = wa.Left + narrowW;
                    }
                }
                else
                {
                    // 宽保持区：覆盖整个探出后的窗口与边缘联合区域
                    if (side == "right")
                    {
                        minX = Math.Min(Left, GetDockedTargetLeft("right", true)) - 8.0;
                        maxX = wa.Right + 8.0;
                    }
                    else
                    {
                        minX = wa.Left - 8.0;
                        maxX = Math.Max(Left + Width, GetDockedTargetLeft("left", true) + Width) + 8.0;
                    }
                }
                double minY = Top - 8.0;
                double maxY = Top + Height + 8.0;
                bool inZone = mx >= minX && mx <= maxX && my >= minY && my <= maxY;
                if (_requireHoverExitBeforePeek)
                {
                    if (!inZone) _requireHoverExitBeforePeek = false;
                    return false;
                }
                return inZone;
            }
            catch
            {
                return false;
            }
        }

        private double GetDockedTargetLeft(string side, bool expandedForHoverOrAlert)
        {
            var wa = GetCurrentMonitorWorkArea();
            // 贴边收起时略微外移 _stageGrid.Width * 0.03，使宠物身体中心贴合屏幕边缘、只露出半个身子
            double dockInset = _stageGrid.Width * 0.03;
            if (side == "left")
            {
                double halfPeek = wa.Left - Width / 2.0 - dockInset;
                if (expandedForHoverOrAlert)
                {
                    double fullPeek = wa.Left - 14.0;
                    return Math.Max(halfPeek, fullPeek);
                }
                return halfPeek;
            }
            else
            {
                double halfPeek = wa.Right - Width / 2.0 + dockInset;
                if (expandedForHoverOrAlert)
                {
                    double fullPeek = wa.Right - Width + 14.0;
                    return Math.Min(halfPeek, fullPeek);
                }
                return halfPeek;
            }
        }

        private void SnapToScreenEdgeIfNear()
        {
            var wa = GetCurrentMonitorWorkArea();
            double centerX = Left + Width / 2.0;
            double bodyHalfW = _stageGrid.Width * 0.28;
            bool hasCursor = false;
            double cursorX = centerX;
            if (_lastDragWasTouch)
            {
                hasCursor = true;
                cursorX = _lastDragScreenX;
            }
            else
            {
                try
                {
                    POINT pt;
                    if (GetCursorPos(out pt))
                    {
                        hasCursor = true;
                        cursorX = pt.X;
                        var src = PresentationSource.FromVisual(this);
                        if (src != null && src.CompositionTarget != null)
                        {
                            cursorX = src.CompositionTarget.TransformFromDevice.Transform(new Point(pt.X, pt.Y)).X;
                        }
                    }
                }
                catch { }
            }

            _dockPeekOut = false;
            if ((centerX - bodyHalfW <= wa.Left + 85.0) || (hasCursor && cursorX <= wa.Left + 60.0))
            {
                _dockSide = "left";
                _dockIgnoreHoverUntil = DateTime.Now.AddMilliseconds(700);
                _bubbleHost.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else if ((centerX + bodyHalfW >= wa.Right - 85.0) || (hasCursor && cursorX >= wa.Right - 60.0))
            {
                _dockSide = "right";
                _dockIgnoreHoverUntil = DateTime.Now.AddMilliseconds(700);
                _bubbleHost.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                _dockSide = "";
                _bubbleHost.HorizontalAlignment = HorizontalAlignment.Center;
            }
            _requireHoverExitBeforePeek = !string.IsNullOrEmpty(_dockSide);
            if (_lastDragWasTouch && !string.IsNullOrEmpty(_dockSide))
            {
                _suppressDockedHoverUntilCursorMoves = true;
                _dockHoverAnchorNeedsCapture = true;
            }
            else
            {
                _suppressDockedHoverUntilCursorMoves = false;
                _dockHoverAnchorNeedsCapture = false;
            }
            UpdateVisualState();
            if (!string.IsNullOrEmpty(_dockSide))
            {
                Left = GetDockedTargetLeft(_dockSide, false);
            }
        }

        private bool HasPendingApproval()
        {
            lock (_approvalLock) { return _pendingApprovals.Count > 0; }
        }

        private bool HasUrgentNotification()
        {
            return _state == PetState.Ready || _state == PetState.NeedsInput || _state == PetState.Blocked || HasPendingApproval() || !string.IsNullOrEmpty(_availableUpdateVersion);
        }

        private bool IsOtherAppFullscreen()
        {
            try
            {
                int quns = 0;
                if (SHQueryUserNotificationState(out quns) == 0 && (quns == 2 || quns == 3 || quns == 4))
                {
                    return true;
                }
            }
            catch { }

            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                IntPtr selfHwnd = new WindowInteropHelper(this).Handle;
                if (fg == selfHwnd) return false;

                var cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string clsName = cls.ToString();
                if (clsName == "Progman" || clsName == "WorkerW" || clsName == "Shell_TrayWnd" || clsName == "Shell_SecondaryTrayWnd")
                {
                    return false;
                }

                uint pid = 0;
                GetWindowThreadProcessId(fg, out pid);
                if (pid == (uint)Process.GetCurrentProcess().Id) return false;
                try
                {
                    using (var proc = Process.GetProcessById((int)pid))
                    {
                        if (string.Equals(proc.ProcessName, "Antigravity", StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }
                    }
                }
                catch { }

                RECT winRect;
                if (!GetWindowRect(fg, out winRect)) return false;
                IntPtr hMon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
                if (hMon == IntPtr.Zero) return false;
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(hMon, ref mi)) return false;

                return winRect.Left <= mi.rcMonitor.Left + 2 &&
                       winRect.Top <= mi.rcMonitor.Top + 2 &&
                       winRect.Right >= mi.rcMonitor.Right - 2 &&
                       winRect.Bottom >= mi.rcMonitor.Bottom - 2;
            }
            catch
            {
                return false;
            }
        }

        private void SyncFullscreenAndEdgeState()
        {
            if (_isClosing || !_config.Enabled) return;

            if (!_config.HideOnFullscreen)
            {
                if (_fullscreenPeekActive)
                {
                    if (_savedNormalLeft >= 0 && _savedNormalTop >= 0)
                    {
                        Left = _savedNormalLeft;
                        Top = _savedNormalTop;
                        ClampToWorkArea();
                    }
                    _fullscreenPeekActive = false;
                }
                if (_hiddenByFullscreen)
                {
                    _hiddenByFullscreen = false;
                    if (!IsVisible) Show();
                }
                return;
            }

            bool isFs = IsOtherAppFullscreen();
            bool urgent = HasUrgentNotification();

            if (isFs)
            {
                if (urgent)
                {
                    if (!_fullscreenPeekActive)
                    {
                        _savedNormalLeft = Left;
                        _savedNormalTop = Top;
                        _fullscreenPeekActive = true;
                        _hiddenByFullscreen = false;
                    }
                    var wa = GetCurrentMonitorWorkArea();
                    string peekSide = (_dockSide == "left") ? "left" : "right";
                    double peekLeft = GetDockedTargetLeft(peekSide, true);
                    double peekTop = Math.Max(wa.Top + 40, Math.Min(wa.Bottom - Height - 24, Top));
                    _bubbleHost.HorizontalAlignment = (peekSide == "left") ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                    if (Math.Abs(Left - peekLeft) > 1 || Math.Abs(Top - peekTop) > 1)
                    {
                        Left = peekLeft;
                        Top = peekTop;
                    }
                    if (!IsVisible) Show();
                    var hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    }
                }
                else
                {
                    // 用户要求宠物常驻：其他应用全屏/编辑器最小化时不再隐藏宠物，仅退出贴边提示状态
                    _fullscreenPeekActive = false;
                }
            }
            else
            {
                if (_fullscreenPeekActive)
                {
                    if (_savedNormalLeft >= 0 && _savedNormalTop >= 0)
                    {
                        Left = _savedNormalLeft;
                        Top = _savedNormalTop;
                        ClampToWorkArea();
                    }
                    _fullscreenPeekActive = false;
                    _bubbleHost.HorizontalAlignment = string.IsNullOrEmpty(_dockSide)
                        ? HorizontalAlignment.Center
                        : (_dockSide == "left" ? HorizontalAlignment.Right : HorizontalAlignment.Left);
                }
                if (_hiddenByFullscreen)
                {
                    _hiddenByFullscreen = false;
                    if (!IsVisible) Show();
                    if (_config.Topmost) ApplyTopmost(true);
                }
            }
        }

        private bool TryGetAntigravityWindowRect(out RECT foundRect, out IntPtr foundHwnd)
        {
            RECT res = new RECT();
            IntPtr hwndRes = IntPtr.Zero;
            bool found = false;
            try
            {
                var pids = GetAntigravityProcessIds();
                if (pids.Count == 0) { foundRect = res; foundHwnd = hwndRes; return false; }
                EnumWindows((hWnd, lParam) =>
                {
                    if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;
                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    if (pids.Contains((int)pid))
                    {
                        RECT r;
                        if (GetWindowRect(hWnd, out r) && (r.Right - r.Left) > 300 && (r.Bottom - r.Top) > 200)
                        {
                            res = r;
                            hwndRes = hWnd;
                            found = true;
                            return false;
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            foundRect = res;
            foundHwnd = hwndRes;
            return found;
        }

        private void ResolveCurrentApproval(string decision)
        {
            PendingApproval cur = null;
            lock (_approvalLock)
            {
                if (_pendingApprovals.Count > 0)
                {
                    cur = _pendingApprovals[0];
                    _pendingApprovals.RemoveAt(0);
                    cur.Decision = decision;
                    cur.WaitHandle.Set();
                }
            }
            UpdateVisualState();
        }

        private void UpdateRecentConversation(string convId, string title, string st)
        {
            if (string.IsNullOrWhiteSpace(convId) || convId == "default" || convId == "preview") return;
            var existing = _recentConversations.FirstOrDefault(r => r.ConversationId.Equals(convId, StringComparison.OrdinalIgnoreCase));
            string cleanTitle = string.IsNullOrWhiteSpace(title) ? (existing != null ? existing.Title : convId.Substring(0, Math.Min(8, convId.Length))) : title;
            if (existing != null) _recentConversations.Remove(existing);
            _recentConversations.Insert(0, new RecentConversation
            {
                ConversationId = convId,
                Title = cleanTitle,
                State = st,
                UpdatedAt = DateTime.Now.ToString("HH:mm:ss")
            });
            if (_recentConversations.Count > 5)
            {
                _recentConversations.RemoveRange(5, _recentConversations.Count - 5);
            }
        }

        private void ClearReminderTasks()
        {
            var keys = _tasks.Values
                .Where(t => t.State == PetState.Ready || t.State == PetState.NeedsInput || t.State == PetState.Blocked)
                .Select(t => t.ConversationId)
                .ToList();
            foreach (var k in keys) _tasks.Remove(k);
            RecomputeEffectiveState();
        }

        private static int GetStatePriority(PetState st)
        {
            switch (st)
            {
                case PetState.NeedsInput: return 5;
                case PetState.Blocked: return 4;
                case PetState.Running: return 3;
                case PetState.BackgroundRunning: return 2;
                case PetState.Ready: return 1;
                default: return 0;
            }
        }

        private void RecomputeEffectiveState()
        {
            if (_tasks.Count == 0)
            {
                _state = PetState.Idle;
                _statusMessage = "";
                _bubbleExpanded = false;
                _activeConversationId = _lastConversationId;
                _autoIdleTimer.Stop();
            }
            else
            {
                TaskItem pinnedTask = null;
                if (!string.IsNullOrWhiteSpace(_config.PinnedConversationId))
                {
                    _tasks.TryGetValue(_config.PinnedConversationId, out pinnedTask);
                }

                var top = pinnedTask ?? _tasks.Values
                    .OrderByDescending(t => GetStatePriority(t.State))
                    .ThenByDescending(t => t.UpdatedAt)
                    .First();

                _state = top.State;
                _activeConversationId = top.ConversationId;
                if (!string.IsNullOrWhiteSpace(top.Title)) _activeTitle = top.Title;

                int sameCount = _tasks.Values.Count(t => t.State == _state);
                string baseMsg = top.Message;

                if (_state == PetState.Ready && (string.IsNullOrWhiteSpace(baseMsg) || baseMsg == "任务完成!"))
                {
                    if (!string.IsNullOrWhiteSpace(top.Title))
                        baseMsg = "✓ " + Shorten(top.Title, 10) + BL("ready.click");
                    else
                        baseMsg = BL("ready.default");
                }
                else
                {
                    baseMsg = LocalizeBubbleMessage(baseMsg);
                }

                if (_state == PetState.BackgroundRunning)
                {
                    if (sameCount > 1)
                    {
                        _statusMessage = string.Format(BL("bg.count"), sameCount);
                    }
                    else
                    {
                        string bgTitle = !string.IsNullOrWhiteSpace(top.Title) ? Shorten(top.Title, 6) : BL("后台");
                        _statusMessage = bgTitle + " · " + (string.IsNullOrWhiteSpace(baseMsg) ? BL("运行中") : baseMsg);
                    }
                }
                else if (sameCount > 1 && !string.IsNullOrEmpty(baseMsg))
                {
                    _statusMessage = string.Format(BL("multi.prefix"), sameCount) + baseMsg;
                }
                else
                {
                    _statusMessage = baseMsg;
                }

                _autoIdleTimer.Stop();
                if (_state == PetState.Ready && _config.ReadyTimeoutSec > 0)
                {
                    _autoIdleTimer.Interval = TimeSpan.FromSeconds(_config.ReadyTimeoutSec);
                    _autoIdleTimer.Start();
                }
            }

            _animFrame = 0;
            UpdateVisualState();
            RenderCurrentFrame();
            RebuildContextMenu();
        }

        private static string Shorten(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= maxLen ? s : (s.Substring(0, maxLen) + "…");
        }

        private static string NormalizeLocaleCode(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant().Replace('_', '-');
            if (string.IsNullOrEmpty(s) || s == "auto") return "";
            if (s == "zh-tw" || s == "zh-hk" || s == "zh-mo" || s.Contains("hant")) return "zh-tw";
            if (s == "zh" || s.StartsWith("zh-")) return "zh";
            if (s == "es-mx" || s == "es-419") return "es-mx";
            if (s == "es" || s.StartsWith("es-")) return "es";
            string[] langs = { "fr", "de", "ja", "ko", "hi", "th", "en" };
            foreach (string code in langs)
            {
                if (s == code || s.StartsWith(code + "-")) return code;
            }
            return "";
        }

        private string GetEffectiveLanguage()
        {
            string mode = NormalizeLocaleCode(_config.Language);
            if (!string.IsNullOrEmpty(mode)) return mode;

            string agyLoc = NormalizeLocaleCode(_config.AgyDetectedLocale);
            if (!string.IsNullOrEmpty(agyLoc)) return agyLoc;

            try
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string storagePath = System.IO.Path.Combine(appData, "Antigravity", "app_storage.json");
                if (File.Exists(storagePath))
                {
                    string raw = File.ReadAllText(storagePath, Encoding.UTF8);
                    var m = System.Text.RegularExpressions.Regex.Match(raw, "\"(?:locale|language)\":\"([^\"]+)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        string det = NormalizeLocaleCode(m.Groups[1].Value);
                        if (!string.IsNullOrEmpty(det)) return det;
                    }
                }
                string locPrefs = System.IO.Path.Combine(appData, "Antigravity", "localization-prefs.json");
                if (File.Exists(locPrefs))
                {
                    string rawPrefs = File.ReadAllText(locPrefs, Encoding.UTF8);
                    if (rawPrefs.IndexOf("\"useTw\":true", StringComparison.OrdinalIgnoreCase) >= 0) return "zh-tw";
                    if (rawPrefs.IndexOf("chinese", StringComparison.OrdinalIgnoreCase) >= 0) return "zh";
                    if (rawPrefs.IndexOf("english", StringComparison.OrdinalIgnoreCase) >= 0) return "en";
                }
            }
            catch { }

            string ui = NormalizeLocaleCode(System.Globalization.CultureInfo.CurrentUICulture.Name);
            return string.IsNullOrEmpty(ui) ? "en" : ui;
        }

        private bool IsEnglish()
        {
            string lang = GetEffectiveLanguage();
            return lang != "zh" && lang != "zh-tw";
        }

        private string T(string zh, string en)
        {
            return IsEnglish() ? en : zh;
        }

        private static readonly Dictionary<string, Dictionary<string, string>> UiMenuStrings = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            { "state.running", new Dictionary<string, string> {
                { "zh", "⚡ 运行中" }, { "zh-tw", "⚡ 執行中" }, { "en", "⚡ Running" },
                { "fr", "⚡ En cours" }, { "de", "⚡ Aktiv" }, { "ja", "⚡ 実行中" },
                { "ko", "⚡ 실행 중" }, { "hi", "⚡ चल रहा है" }, { "th", "⚡ กำลังทำงาน" },
                { "es", "⚡ En ejecución" }, { "es-mx", "⚡ En ejecución" }
            }},
            { "state.backgroundRunning", new Dictionary<string, string> {
                { "zh", "🌙 后台运行中" }, { "zh-tw", "🌙 背景執行中" }, { "en", "🌙 Background" },
                { "fr", "🌙 Arrière-plan" }, { "de", "🌙 Hintergrund" }, { "ja", "🌙 バックグラウンド" },
                { "ko", "🌙 백그라운드" }, { "hi", "🌙 पृष्ठभूमि में" }, { "th", "🌙 ทำงานเบื้องหลัง" },
                { "es", "🌙 Segundo plano" }, { "es-mx", "🌙 Segundo plano" }
            }},
            { "state.needsInput", new Dictionary<string, string> {
                { "zh", "! 需要输入" }, { "zh-tw", "! 需要輸入" }, { "en", "! Needs Input" },
                { "fr", "! Action requise" }, { "de", "! Eingabe nötig" }, { "ja", "! 入力待ち" },
                { "ko", "! 입력 필요" }, { "hi", "! इनपुट आवश्यक" }, { "th", "! รอการยืนยัน" },
                { "es", "! Requiere entrada" }, { "es-mx", "! Requiere respuesta" }
            }},
            { "state.ready", new Dictionary<string, string> {
                { "zh", "✓ 已完成" }, { "zh-tw", "✓ 已完成" }, { "en", "✓ Ready" },
                { "fr", "✓ Terminé" }, { "de", "✓ Bereit" }, { "ja", "✓ 完了" },
                { "ko", "✓ 완료" }, { "hi", "✓ तैयार" }, { "th", "✓ เสร็จสิ้น" },
                { "es", "✓ Listo" }, { "es-mx", "✓ Listo" }
            }},
            { "state.blocked", new Dictionary<string, string> {
                { "zh", "✕ 出错阻断" }, { "zh-tw", "✕ 錯誤阻斷" }, { "en", "✕ Blocked" },
                { "fr", "✕ Bloqué" }, { "de", "✕ Blockiert" }, { "ja", "✕ ブロック" },
                { "ko", "✕ 차단됨" }, { "hi", "✕ अवरुद्ध" }, { "th", "✕ ถูกบล็อก" },
                { "es", "✕ Bloqueado" }, { "es-mx", "✕ Bloqueado" }
            }},
            { "state.idle", new Dictionary<string, string> {
                { "zh", "💤 待机休息" }, { "zh-tw", "💤 待機休息" }, { "en", "💤 Idle" },
                { "fr", "💤 Inactif" }, { "de", "💤 Inaktiv" }, { "ja", "💤 待機中" },
                { "ko", "💤 대기 중" }, { "hi", "💤 निष्क्रिय" }, { "th", "💤 พร้อมใช้งาน" },
                { "es", "💤 En reposo" }, { "es-mx", "💤 En reposo" }
            }},
            { "menu.quickDispatch", new Dictionary<string, string> {
                { "zh", "⚡ 快捷派活" }, { "zh-tw", "⚡ 快速派工" }, { "en", "⚡ Quick Dispatch" },
                { "fr", "⚡ Tâche rapide" }, { "de", "⚡ Schnellauftrag" }, { "ja", "⚡ クイック指示" },
                { "ko", "⚡ 빠른 작업" }, { "hi", "⚡ त्वरित कार्य" }, { "th", "⚡ สั่งงานด่วน" },
                { "es", "⚡ Envío rápido" }, { "es-mx", "⚡ Envío rápido" }
            }},
            { "menu.switchPetPrefix", new Dictionary<string, string> {
                { "zh", "🎭 切换宠物 (" }, { "zh-tw", "🎭 切換寵物 (" }, { "en", "🎭 Switch Pet (" },
                { "fr", "🎭 Changer d'animal (" }, { "de", "🎭 Begleiter wechseln (" }, { "ja", "🎭 ペット切替 (" },
                { "ko", "🎭 펫 변경 (" }, { "hi", "🎭 पालतू बदलें (" }, { "th", "🎭 เปลี่ยนสัตว์เลี้ยง (" },
                { "es", "🎭 Cambiar mascota (" }, { "es-mx", "🎭 Cambiar mascota (" }
            }},
            { "menu.refreshPets", new Dictionary<string, string> {
                { "zh", "🔄 刷新宠物列表" }, { "zh-tw", "🔄 重新整理寵物" }, { "en", "🔄 Refresh Pets" },
                { "fr", "🔄 Actualiser" }, { "de", "🔄 Aktualisieren" }, { "ja", "🔄 一覧を更新" },
                { "ko", "🔄 목록 새로고침" }, { "hi", "🔄 सूची रीफ़्रेश करें" }, { "th", "🔄 รีเฟรชรายการ" },
                { "es", "🔄 Actualizar lista" }, { "es-mx", "🔄 Actualizar lista" }
            }},
            { "menu.undock", new Dictionary<string, string> {
                { "zh", "🔓 取消贴边" }, { "zh-tw", "🔓 取消貼邊" }, { "en", "🔓 Undock from Edge" },
                { "fr", "🔓 Détacher du bord" }, { "de", "🔓 Vom Rand lösen" }, { "ja", "🔓 ドック解除" },
                { "ko", "🔓 고정 해제" }, { "hi", "🔓 किनारे से हटाएं" }, { "th", "🔓 เลิกชิดขอบ" },
                { "es", "🔓 Desacoplar del borde" }, { "es-mx", "🔓 Desacoplar del borde" }
            }},
            { "menu.dockLeft", new Dictionary<string, string> {
                { "zh", "⬅️ 贴靠左侧" }, { "zh-tw", "⬅️ 貼靠左側" }, { "en", "⬅️ Dock Left" },
                { "fr", "⬅️ Ancrer à gauche" }, { "de", "⬅️ Links andocken" }, { "ja", "⬅️ 左に固定" },
                { "ko", "⬅️ 왼쪽 고정" }, { "hi", "⬅️ बाएँ डॉक करें" }, { "th", "⬅️ ชิดขอบซ้าย" },
                { "es", "⬅️ Acoplar a la izquierda" }, { "es-mx", "⬅️ Acoplar a la izquierda" }
            }},
            { "menu.dockRight", new Dictionary<string, string> {
                { "zh", "➡️ 贴靠右侧" }, { "zh-tw", "➡️ 貼靠右側" }, { "en", "➡️ Dock Right" },
                { "fr", "➡️ Ancrer à droite" }, { "de", "➡️ Rechts andocken" }, { "ja", "➡️ 右に固定" },
                { "ko", "➡️ 오른쪽 고정" }, { "hi", "➡️ दाएँ डॉक करें" }, { "th", "➡️ ชิดขอบขวา" },
                { "es", "➡️ Acoplar a la derecha" }, { "es-mx", "➡️ Acoplar a la derecha" }
            }},
            { "menu.settings", new Dictionary<string, string> {
                { "zh", "⚙️ 设置" }, { "zh-tw", "⚙️ 設定" }, { "en", "⚙️ Settings" },
                { "fr", "⚙️ Paramètres" }, { "de", "⚙️ Einstellungen" }, { "ja", "⚙️ 設定" },
                { "ko", "⚙️ 설정" }, { "hi", "⚙️ सेटिंग्स" }, { "th", "⚙️ การตั้งค่า" },
                { "es", "⚙️ Configuración" }, { "es-mx", "⚙️ Configuración" }
            }},
            { "menu.hide", new Dictionary<string, string> {
                { "zh", "🙈 隐藏桌宠 (Win+Alt+P)" }, { "zh-tw", "🙈 隱藏桌寵 (Win+Alt+P)" }, { "en", "🙈 Hide Pet (Win+Alt+P)" },
                { "fr", "🙈 Masquer (Win+Alt+P)" }, { "de", "🙈 Ausblenden (Win+Alt+P)" }, { "ja", "🙈 非表示 (Win+Alt+P)" },
                { "ko", "🙈 숨기기 (Win+Alt+P)" }, { "hi", "🙈 छुपाएं (Win+Alt+P)" }, { "th", "🙈 ซ่อนสัตว์เลี้ยง (Win+Alt+P)" },
                { "es", "🙈 Ocultar (Win+Alt+P)" }, { "es-mx", "🙈 Ocultar (Win+Alt+P)" }
            }},
            { "menu.quit", new Dictionary<string, string> {
                { "zh", "🚪 退出桌宠" }, { "zh-tw", "🚪 結束桌寵" }, { "en", "🚪 Quit Pet" },
                { "fr", "🚪 Quitter" }, { "de", "🚪 Beenden" }, { "ja", "🚪 終了" },
                { "ko", "🚪 종료" }, { "hi", "🚪 बाहर निकलें" }, { "th", "🚪 ออกจากโปรแกรม" },
                { "es", "🚪 Salir" }, { "es-mx", "🚪 Salir" }
            }}
        };

        private string L(string key)
        {
            string lang = GetEffectiveLanguage();
            Dictionary<string, string> dict;
            if (UiMenuStrings.TryGetValue(key, out dict))
            {
                string val;
                if (dict.TryGetValue(lang, out val)) return val;
                if (lang == "es-mx" && dict.TryGetValue("es", out val)) return val;
                if (dict.TryGetValue("en", out val)) return val;
            }
            return key;
        }

        private int BubbleLangIndex()
        {
            switch (GetEffectiveLanguage())
            {
                case "zh": return 0;
                case "zh-tw": return 1;
                case "en": return 2;
                case "fr": return 3;
                case "de": return 4;
                case "ja": return 5;
                case "ko": return 6;
                case "hi": return 7;
                case "th": return 8;
                case "es": return 9;
                case "es-mx": return 10;
                default: return 2;
            }
        }

        // 顺序: zh, zh-tw, en, fr, de, ja, ko, hi, th, es, es-mx
        private static readonly Dictionary<string, string[]> BubbleI18n = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "正在思考", new[] { "正在思考", "正在思考", "Thinking", "Réflexion", "Denkt nach", "思考中", "생각 중", "सोच रहा है", "กำลังคิด", "Pensando", "Pensando" } },
            { "整理回复中", new[] { "整理回复中", "整理回覆中", "Processing results", "Finalisation", "Wird verarbeitet", "回答を整理中", "결과 정리 중", "परिणाम तैयार", "กำลังสรุปผล", "Procesando", "Procesando" } },
            { "工作中", new[] { "工作中", "工作中", "Working", "Au travail", "Arbeitet", "作業中", "작업 중", "काम जारी", "กำลังทำงาน", "Trabajando", "Trabajando" } },
            { "运行中", new[] { "运行中", "執行中", "Running", "En cours", "Aktiv", "実行中", "실행 중", "चल रहा है", "กำลังทำงาน", "Ejecutando", "Ejecutando" } },
            { "后台运行中", new[] { "后台运行中", "背景執行中", "Running in background", "En arrière-plan", "Im Hintergrund", "バックグラウンド実行", "백그라운드 실행 중", "पृष्ठभूमि में सक्रिय", "ทำงานเบื้องหลัง", "En segundo plano", "En segundo plano" } },
            { "后台", new[] { "后台", "背景", "Bg", "Fond", "Hintergr.", "背景", "백그라운드", "पृष्ठभूमि", "เบื้องหลัง", "Fondo", "Fondo" } },
            { "后台任务", new[] { "后台任务", "背景任務", "Bg task", "Tâche fond", "Hintergrund", "背景タスク", "백그라운드", "पृष्ठभूमि कार्य", "งานเบื้องหลัง", "Tarea fondo", "Tarea fondo" } },
            { "bg.count", new[] { "后台 {0} 个在跑", "背景 {0} 個執行中", "{0} bg tasks", "{0} tâches fond", "{0} Hintergr.", "背景 {0}件実行中", "백그라운드 {0}개", "{0} पृष्ठभूमि कार्य", "เบื้องหลัง {0} งาน", "{0} en 2.º plano", "{0} en 2.º plano" } },
            { "multi.prefix", new[] { "{0}任务 · ", "{0}任務 · ", "{0} tasks · ", "{0} tâches · ", "{0} Aufg. · ", "{0}件 · ", "{0}작업 · ", "{0} कार्य · ", "{0} งาน · ", "{0} tareas · ", "{0} tareas · " } },
            { "bg.doneOk", new[] { " 已完成", " 已完成", " done", " terminé", " fertig", " 完了", " 완료", " पूर्ण", " เสร็จสิ้น", " listo", " listo" } },
            { "bg.doneErr", new[] { " 出错", " 出錯", " failed", " échoué", " fehlgeschlagen", " エラー", " 오류", " त्रुटि", " ผิดพลาด", " error", " error" } },
            { "ready.default", new[] { "✓ 任务完成 · 点击打开", "✓ 任務完成 · 點擊開啟", "✓ Task Ready · Click", "✓ Terminé · Cliquer", "✓ Bereit · Klicken", "✓ 完了 · クリック", "✓ 완료 · 클릭", "✓ पूर्ण · क्लिक करें", "✓ เสร็จสิ้น · คลิก", "✓ Listo · Clic", "✓ Listo · Clic" } },
            { "ready.click", new[] { " · 点击打开", " · 點擊開啟", " · Click", " · Cliquer", " · Klicken", " · クリック", " · 클릭", " · क्लिक", " · คลิก", " · Clic", " · Clic" } },
            { "needsInput", new[] { "需要你确认!", "需要你確認!", "Needs your input!", "Action requise !", "Eingabe nötig!", "確認が必要です!", "확인이 필요합니다!", "इनपुट आवश्यक!", "รอการยืนยัน!", "¡Requiere entrada!", "¡Requiere respuesta!" } },
            { "blocked", new[] { "工具出错 · 点击查看", "工具出錯 · 點擊查看", "Blocked · Click to view", "Bloqué · Cliquer", "Blockiert · Klicken", "ブロック · クリック", "차단됨 · 클릭", "अवरुद्ध · क्लिक करें", "ถูกบล็อก · คลิก", "Bloqueado · Clic", "Bloqueado · Clic" } },
            { "taskError", new[] { "任务出错 · 点击查看", "任務出錯 · 點擊查看", "Task error · Click to view", "Erreur · Cliquer", "Fehler · Klicken", "エラー · クリック", "오류 · 클릭", "त्रुटि · क्लिक करें", "ผิดพลาด · คลิก", "Error · Clic", "Error · Clic" } },
            { "正在读文件", new[] { "正在读文件", "正在讀檔案", "Reading file", "Lecture fichier", "Liest Datei", "ファイル読込中", "파일 읽는 중", "फ़ाइल पढ़ रहा है", "กำลังอ่านไฟล์", "Leyendo archivo", "Leyendo archivo" } },
            { "正在写文件", new[] { "正在写文件", "正在寫檔案", "Writing file", "Écriture fichier", "Schreibt Datei", "ファイル書込中", "파일 쓰는 중", "फ़ाइल लिख रहा है", "กำลังเขียนไฟล์", "Escribiendo", "Escribiendo" } },
            { "正在改代码", new[] { "正在改代码", "正在改程式碼", "Editing code", "Édition code", "Bearbeitet Code", "コード編集中", "코드 수정 중", "कोड संपादन", "กำลังแก้ไขโค้ด", "Editando código", "Editando código" } },
            { "正在搜代码", new[] { "正在搜代码", "正在搜程式碼", "Searching code", "Recherche code", "Sucht Code", "コード検索中", "코드 검색 중", "कोड खोज", "กำลังค้นหาโค้ด", "Buscando código", "Buscando código" } },
            { "正在执行命令", new[] { "正在执行命令", "正在執行命令", "Running command", "Exécution cmd", "Führt Befehl aus", "コマンド実行中", "명령 실행 중", "कमांड चला रहा है", "กำลังรันคำสั่ง", "Ejecutando cmd", "Ejecutando cmd" } },
            { "正在跑测试", new[] { "正在跑测试", "正在跑測試", "Running tests", "Exécution tests", "Führt Tests aus", "テスト実行中", "테스트 실행 중", "टेस्ट चला रहा है", "กำลังรันเทสต์", "Ejecutando tests", "Ejecutando pruebas" } },
            { "正在构建项目", new[] { "正在构建项目", "正在建置專案", "Building project", "Construction", "Erstellt Projekt", "ビルド中", "프로젝트 빌드 중", "प्रोजेक्ट बिल्ड", "กำลังบิลด์โปรเจกต์", "Compilando", "Compilando" } },
            { "正在跑检查", new[] { "正在跑检查", "正在跑檢查", "Running checks", "Vérification", "Prüft Projekt", "チェック実行中", "검사 실행 중", "जाँच चल रही है", "กำลังตรวจสอบ", "Verificando", "Verificando" } },
            { "正在安装依赖", new[] { "正在安装依赖", "正在安裝相依", "Installing deps", "Installation", "Installiert", "依存導入中", "의존성 설치 중", "इंस्टॉल कर रहा है", "กำลังติดตั้ง", "Instalando", "Instalando" } },
            { "正在执行 Git", new[] { "正在执行 Git", "正在執行 Git", "Running Git", "Exécution Git", "Führt Git aus", "Git 実行中", "Git 실행 중", "Git चला रहा है", "กำลังรัน Git", "Ejecutando Git", "Ejecutando Git" } },
            { "正在找文件", new[] { "正在找文件", "正在找檔案", "Finding files", "Recherche fichiers", "Sucht Dateien", "ファイル検索中", "파일 찾는 중", "फ़ाइल खोज", "กำลังหาไฟล์", "Buscando archivos", "Buscando archivos" } },
            { "正在查资料", new[] { "正在查资料", "正在查資料", "Searching web", "Recherche web", "Websuche", "Web 検索中", "웹 검색 중", "वेब खोज", "กำลังค้นเว็บ", "Buscando en web", "Buscando en web" } },
            { "正在调度子代理", new[] { "正在调度子代理", "正在調度子代理", "Running subagent", "Sous-agent", "Subagent aktiv", "サブエージェント", "서브에이전트", "सब-एजेंट", "กำลังเรียกซับเอเจนต์", "Subagente", "Subagente" } },
            { "等待你回答", new[] { "等待你回答", "等待你回答", "Waiting for answer", "En attente", "Wartet auf Antwort", "回答待ち", "답변 대기 중", "उत्तर की प्रतीक्षा", "รอคำตอบจากคุณ", "Esperando respuesta", "Esperando respuesta" } },
            { "正在管理后台任务", new[] { "正在管理后台任务", "正在管理背景任務", "Managing tasks", "Gestion tâches", "Aufgabenverw.", "タスク管理中", "작업 관리 중", "कार्य प्रबंधन", "กำลังจัดการงาน", "Gestionando tareas", "Gestionando tareas" } },
            { "准备开始执行", new[] { "准备开始执行", "準備開始執行", "Starting execution", "Démarrage", "Startet", "実行準備中", "실행 준비 중", "शुरू हो रहा है", "กำลังเริ่มทำงาน", "Iniciando", "Iniciando" } },
            { "正在看屏幕", new[] { "正在看屏幕", "正在看螢幕", "Viewing screen", "Capture écran", "Sieht Bildschirm", "画面確認中", "화면 보는 중", "स्क्रीन देख रहा है", "กำลังดูหน้าจอ", "Viendo pantalla", "Viendo pantalla" } },
            { "正在切换应用", new[] { "正在切换应用", "正在切換應用", "Switching app", "Changement app", "Wechselt App", "アプリ切替中", "앱 전환 중", "ऐप बदल रहा है", "กำลังสลับแอป", "Cambiando app", "Cambiando app" } },
            { "正在操作桌面", new[] { "正在操作桌面", "正在操作桌面", "Controlling desktop", "Contrôle bureau", "Steuert Desktop", "デスクトップ操作", "데스크톱 제어 중", "डेस्कटॉप नियंत्रण", "กำลังควบคุมหน้าจอ", "Controlando PC", "Controlando PC" } },
            { "正在看代码结构", new[] { "正在看代码结构", "正在看程式結構", "Scanning code", "Analyse structure", "Scannt Struktur", "構造スキャン中", "구조 스캔 중", "कोड स्कैन", "กำลังสแกนโค้ด", "Escaneando código", "Escaneando código" } },
            { "正在分析代码", new[] { "正在分析代码", "正在分析程式碼", "Analyzing code", "Analyse code", "Analysiert Code", "コード解析中", "코드 분석 중", "कोड विश्लेषण", "กำลังวิเคราะห์โค้ด", "Analizando código", "Analizando código" } },
            { "正在检索上下文", new[] { "正在检索上下文", "正在檢索上下文", "Searching context", "Recherche contexte", "Durchsucht Kontext", "文脈検索中", "컨텍스트 검색 중", "संदर्भ खोज", "กำลังค้นหาบริบท", "Buscando contexto", "Buscando contexto" } },
            { "正在分析长文本", new[] { "正在分析长文本", "正在分析長文本", "Analyzing context", "Analyse texte", "Analysiert Text", "長文解析中", "긴 텍스트 분석 중", "पाठ विश्लेषण", "กำลังวิเคราะห์ข้อความ", "Analizando texto", "Analizando texto" } },
            { "正在更新桌宠", new[] { "正在更新桌宠", "正在更新桌寵", "Updating pet", "Mise à jour", "Aktualisiert Pet", "ペット更新中", "펫 업데이트 중", "पेट अपडेट", "กำลังอัปเดตสัตว์เลี้ยง", "Actualizando", "Actualizando" } },
            { "正在调用扩展工具", new[] { "正在调用扩展工具", "正在呼叫擴充工具", "Running tool", "Exécution outil", "Führt Tool aus", "ツール実行中", "도구 실행 중", "टूल चला रहा है", "กำลังใช้เครื่องมือ", "Usando herramienta", "Usando herramienta" } },
            { "正在执行工具", new[] { "正在执行工具", "正在執行工具", "Running tool", "Exécution outil", "Führt Tool aus", "ツール実行中", "도구 실행 중", "टूल चला रहा है", "กำลังใช้เครื่องมือ", "Ejecutando tool", "Ejecutando tool" } },
            { "prefix.read", new[] { "正在读 ", "正在讀 ", "Reading ", "Lecture ", "Liest ", "読込中 ", "읽기 ", "पढ़ रहा ", "อ่าน ", "Leyendo ", "Leyendo " } },
            { "prefix.write", new[] { "正在写 ", "正在寫 ", "Writing ", "Écriture ", "Schreibt ", "書込中 ", "쓰기 ", "लिख रहा ", "เขียน ", "Escribiendo ", "Escribiendo " } },
            { "prefix.edit", new[] { "正在改 ", "正在改 ", "Editing ", "Édition ", "Bearbeitet ", "編集中 ", "수정 ", "संपादन ", "แก้ไข ", "Editando ", "Editando " } },
            { "prefix.search", new[] { "正在搜 ", "正在搜 ", "Searching ", "Recherche ", "Sucht ", "検索中 ", "검색 ", "खोज ", "ค้นหา ", "Buscando ", "Buscando " } },
            { "prefix.run", new[] { "正在执行 ", "正在執行 ", "Running ", "Exécution ", "Startet ", "実行中 ", "실행 ", "चला रहा ", "รัน ", "Ejecutando ", "Ejecutando " } }
        };

        private string BL(string key)
        {
            string[] arr;
            if (BubbleI18n.TryGetValue(key, out arr) && arr != null && arr.Length > 0)
            {
                int idx = BubbleLangIndex();
                if (idx >= 0 && idx < arr.Length && !string.IsNullOrEmpty(arr[idx])) return arr[idx];
                if (arr.Length > 2) return arr[2];
            }
            return key;
        }

        private string GetLocalizedPackName(PetPack p)
        {
            if (p == null) return "";
            string lang = GetEffectiveLanguage();
            if (lang == "zh") return p.DisplayName;
            string pid = (p.Id ?? "").ToLowerInvariant();
            if (lang == "zh-tw")
            {
                switch (pid)
                {
                    case "cyber-fox": return "賽博狐";
                    case "astro-bot": return "宇航員";
                    case "shadow-cat": return "影貓";
                    case "byte-ghost": return "像素幽靈";
                    case "shiba-dog": return "柴犬";
                    case "pixel-dragon": return "像素龍";
                    case "android-bugdroid": return "Android 機器人";
                    case "flutter-dash": return "Flutter Dash";
                    default: return p.DisplayName;
                }
            }
            switch (pid)
            {
                case "cyber-fox": return "CyberFox";
                case "astro-bot": return "AstroBot";
                case "shadow-cat": return "ShadowCat";
                case "byte-ghost": return "ByteGhost";
                case "shiba-dog": return "ShibaDog";
                case "pixel-dragon": return "PixelDragon";
                case "android-bugdroid": return "Android Bugdroid";
                case "flutter-dash": return "Flutter Dash";
                default: return p.DisplayName;
            }
        }

        private string GetLocalizedPackDesc(PetPack p)
        {
            if (p == null) return "";
            if (!IsEnglish()) return p.Description;
            switch ((p.Id ?? "").ToLowerInvariant())
            {
                case "cyber-fox": return "Cyber blue fox companion (Default)";
                case "astro-bot": return "Mini astronaut with glowing visor";
                case "shadow-cat": return "Golden-eyed nimble black cat";
                case "byte-ghost": return "Cute floating neon ghost";
                case "shiba-dog": return "Warm fluffy Shiba Inu";
                case "pixel-dragon": return "Emerald mini dragon with golden horns";
                case "android-bugdroid": return "Classic Google Android green robot mascot";
                case "flutter-dash": return "Official Google Flutter & Dart blue bird mascot";
                default: return p.Description;
            }
        }

        private string LocalizeBubbleMessage(string msg)
        {
            if (string.IsNullOrWhiteSpace(msg)) return msg;
            string trimmed = msg.Trim();
            if (GetEffectiveLanguage() == "zh") return trimmed;

            string[] arr;
            if (BubbleI18n.TryGetValue(trimmed, out arr)) return BL(trimmed);

            switch (trimmed)
            {
                case "正在思考...":
                case "思考规划中...": return BL("正在思考");
                case "⚡":
                case "⚡ ...": return "⚡";
                case "执行命令中...": return BL("正在执行命令");
                case "读取文件中...": return BL("正在读文件");
                case "编写文件中...": return BL("正在写文件");
                case "修改代码中...":
                case "编辑代码中...": return BL("正在改代码");
                case "检索代码中...": return BL("正在搜代码");
                case "运行检查中...": return BL("正在跑检查");
                case "快速分析代码中...": return BL("正在分析代码");
                case "分析长文本中...": return BL("正在分析长文本");
                case "搜索资料中...": return BL("正在查资料");
                case "调度子代理中...": return BL("正在调度子代理");
                case "等待你回答...": return BL("等待你回答");
                case "管理后台任务...": return BL("正在管理后台任务");
                case "准备开始执行...": return BL("准备开始执行");
                case "查看屏幕中...": return BL("正在看屏幕");
                case "操作桌面应用中...":
                case "操控桌面中...": return BL("正在操作桌面");
                case "更新桌宠设置...": return BL("正在更新桌宠");
                case "调用扩展工具中...":
                case "执行任务中...":
                case "正在执行工具...": return BL("正在执行工具");
                case "处理结果中...":
                case "整理回复中...": return BL("整理回复中");
                case "工具出错 · 点击查看":
                case "遇到错误 · 点击查看":
                case "执行出错 · 点击查看": return BL("blocked");
                case "任务出错 · 点击查看":
                case "任务出错中断": return BL("taskError");
                case "任务完成!":
                case "✓ 任务完成 · 点击打开": return BL("ready.default");
                case "需要你确认!":
                case "需要你批准操作!": return BL("needsInput");
                case "工作中...":
                case "编写代码中...": return BL("工作中");
            }
            if (trimmed.StartsWith("正在读 ")) return BL("prefix.read") + trimmed.Substring(4);
            if (trimmed.StartsWith("正在写 ")) return BL("prefix.write") + trimmed.Substring(4);
            if (trimmed.StartsWith("正在改 ")) return BL("prefix.edit") + trimmed.Substring(4);
            if (trimmed.StartsWith("正在搜 ")) return BL("prefix.search") + trimmed.Substring(4);
            if (trimmed.StartsWith("正在执行 ")) return BL("prefix.run") + trimmed.Substring(5);
            return msg;
        }

        private bool IsDetailedStyle()
        {
            return string.Equals(_config.BubbleStyle, "detailed", StringComparison.OrdinalIgnoreCase);
        }

        private void SetWindowSizeKeepingAnchor(double targetWidth, double targetHeight)
        {
            double baseW = Math.Round(BaseWidth * _config.Scale);
            if (targetWidth < baseW) targetWidth = baseW;
            if (targetHeight < _baseWindowHeight) targetHeight = _baseWindowHeight;
            double winW = Math.Round(targetWidth);
            double winH = Math.Round(targetHeight);
            if (Math.Abs(Width - winW) < 0.5 && Math.Abs(Height - winH) < 0.5) return;

            double centerX = Left + Width * 0.5;
            double bottom = Top + Height;
            Width = winW;
            Height = winH;

            double vsLeft = SystemParameters.VirtualScreenLeft;
            double vsTop = SystemParameters.VirtualScreenTop;
            double vsRight = vsLeft + SystemParameters.VirtualScreenWidth;
            if (!string.IsNullOrEmpty(_dockSide) || _fullscreenPeekActive)
            {
                string activeSide = !string.IsNullOrEmpty(_dockSide) ? _dockSide : "right";
                Left = GetDockedTargetLeft(activeSide, _dockPeekOut || _fullscreenPeekActive);
            }
            else
            {
                Left = Math.Max(vsLeft, Math.Min(vsRight - Width, centerX - Width * 0.5));
            }
            Top = Math.Max(vsTop, bottom - Height);
        }

        private double MeasureBubbleTextWidth(string text, double fontSize)
        {
            if (string.IsNullOrEmpty(text)) return 80;
            var ft = new FormattedText(
                text,
                System.Globalization.CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                fontSize,
                Brushes.White);
            return ft.WidthIncludingTrailingWhitespace;
        }

        private Color GetStateAccentColor(PetState st)
        {
            switch (st)
            {
                case PetState.Running: return Color.FromRgb(56, 189, 248);
                case PetState.BackgroundRunning: return Color.FromRgb(129, 140, 248);
                case PetState.NeedsInput: return Color.FromRgb(245, 158, 11);
                case PetState.Ready: return Color.FromRgb(16, 185, 129);
                case PetState.Blocked: return Color.FromRgb(239, 68, 68);
                default: return Color.FromRgb(148, 163, 184);
            }
        }

        private string ShortDetailedState(PetState st, string rawMsg, string rawMsgEn = "")
        {
            string m = (rawMsg ?? "").Trim();
            if ((st == PetState.Running || st == PetState.BackgroundRunning) && !string.IsNullOrEmpty(m))
            {
                if (m.StartsWith("正在") || m.StartsWith("等待") || m.StartsWith("准备") || m == "⚡" || m == "⚡ ..." || m == "整理回复中" || m == "整理回复中...")
                {
                    return Shorten(LocalizeBubbleMessage(m), 24);
                }
            }
            if (m == "思考规划中..." || m == "思考执行中...") return T("思考中", "Thinking");
            if (m == "编辑代码中..." || m == "修改代码中..." || m == "快速分析代码中...") return T("改代码", "Editing");
            if (m == "读取文件中...") return T("读文件", "Reading");
            if (m == "编写文件中...") return T("写文件", "Writing");
            if (m == "检索代码中...") return T("搜代码", "Searching");
            if (m == "执行命令中...") return T("跑命令", "Command");
            if (m == "运行检查中...") return T("检查中", "Checks");
            if (m == "处理结果中...") return T("收尾中", "Finishing");
            if (m == "查看屏幕中..." || m == "操作桌面应用中..." || m == "操控桌面中...") return T("看屏幕", "Screen");
            if (m == "搜索资料中...") return T("查资料", "Search");
            if (m == "调度子代理中...") return T("子代理", "Subagent");
            if (m == "等待你回答...") return T("待确认", "Input");
            if (m == "任务完成!") return T("已完成", "Ready");
            if (m.Contains("出错")) return T("报错", "Blocked");

            switch (st)
            {
                case PetState.NeedsInput: return T("待确认", "Input");
                case PetState.Blocked: return T("报错", "Blocked");
                case PetState.Ready: return T("已完成", "Ready");
                case PetState.Running: return T("运行中", "Running");
                case PetState.BackgroundRunning: return T("后台中", "Bg");
                default: return T("空闲", "Idle");
            }
        }

        private string FormatDetailedTaskLabel(TaskItem t)
        {
            if (t == null) return "";
            string taskName = !string.IsNullOrWhiteSpace(t.Title)
                ? Shorten(t.Title, 14)
                : (t.ConversationId == "default" || string.IsNullOrWhiteSpace(t.ConversationId)
                    ? "Antigravity"
                    : Shorten(t.ConversationId, 8));

            return taskName + " - " + ShortDetailedState(t.State, t.Message, t.MessageEn);
        }

        private List<TaskItem> GetOrderedActiveTasks()
        {
            return _tasks.Values
                .OrderByDescending(t => string.Equals(t.ConversationId, _config.PinnedConversationId ?? "", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenByDescending(t => GetStatePriority(t.State))
                .ThenByDescending(t => t.UpdatedAt)
                .ToList();
        }

        private UIElement BuildExpandedTaskRow(TaskItem item, double maxTextWidth)
        {
            Color accent = GetStateAccentColor(item.State);
            bool isPinned = !string.IsNullOrWhiteSpace(_config.PinnedConversationId) &&
                string.Equals(item.ConversationId, _config.PinnedConversationId, StringComparison.OrdinalIgnoreCase);

            var rowPanel = new DockPanel { LastChildFill = true };
            var dot = new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = new SolidColorBrush(accent),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            DockPanel.SetDock(dot, Dock.Left);
            rowPanel.Children.Add(dot);

            var pinBtn = new TextBlock
            {
                Text = isPinned ? "📌" : "📍",
                FontSize = 10.5,
                Opacity = isPinned ? 1.0 : 0.45,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = isPinned ? T("取消固定", "Unpin chat") : T("固定跟踪此对话", "Pin this chat")
            };
            DockPanel.SetDock(pinBtn, Dock.Right);
            rowPanel.Children.Add(pinBtn);

            var txt = new TextBlock
            {
                Text = FormatDetailedTaskLabel(item),
                Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                FontSize = 11.0,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = maxTextWidth
            };
            rowPanel.Children.Add(txt);

            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(245, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(isPinned ? Color.FromRgb(250, 204, 21) : accent),
                BorderThickness = new Thickness(isPinned ? 2.0 : 1.8),
                CornerRadius = new CornerRadius(2),
                SnapsToDevicePixels = true,
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 0, 4),
                Cursor = Cursors.Hand,
                Child = rowPanel,
                Effect = new DropShadowEffect { BlurRadius = 0, ShadowDepth = 2.5, Direction = 315, Color = Colors.Black, Opacity = 0.8 }
            };

            pinBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                _config.PinnedConversationId = isPinned ? "" : item.ConversationId;
                RecomputeEffectiveState();
                SaveConfig();
            };

            card.MouseEnter += (s, e) => { card.Background = new SolidColorBrush(Color.FromArgb(250, 30, 41, 59)); };
            card.MouseLeave += (s, e) => { card.Background = new SolidColorBrush(Color.FromArgb(242, 15, 23, 42)); };
            card.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                _bubbleExpanded = false;
                StartTransient(TransientAction.Jump, 5);
                if (item.State == PetState.Ready || item.State == PetState.NeedsInput || item.State == PetState.Blocked)
                {
                    _tasks.Remove(item.ConversationId);
                    RecomputeEffectiveState();
                }
                string jumpCid = !string.IsNullOrWhiteSpace(item.ParentConversationId) ? item.ParentConversationId : item.ConversationId;
                OpenAntigravityConversation(jumpCid, item.Title);
            };
            return card;
        }

        private void UpdateBubbleDisplay(Color badgeBg, bool isAlert, string defaultMsg)
        {
            double baseW = Math.Round(BaseWidth * _config.Scale);
            // 统一还原正常气泡基础样式
            _bubbleBorder.Width = double.NaN;
            _bubbleBorder.Height = double.NaN;
            _bubbleBorder.Padding = new Thickness(12, 6, 12, 6);
            _bubbleBorder.Margin = new Thickness(0);
            _bubbleBorder.Background = new SolidColorBrush(Color.FromArgb(242, 15, 23, 42));
            _bubbleText.Visibility = Visibility.Visible;
            if (_bubbleAccIcon != null) _bubbleAccIcon.Visibility = Visibility.Collapsed;

            PendingApproval topApproval = null;
            lock (_approvalLock)
            {
                if (_pendingApprovals.Count > 0) topApproval = _pendingApprovals[0];
            }
            if (topApproval != null)
            {
                _stackBack1.Visibility = Visibility.Collapsed;
                _stackBack2.Visibility = Visibility.Collapsed;
                _expandedStackPanel.Visibility = Visibility.Collapsed;
                _bubbleExpanded = false;
                _bubbleText.MaxWidth = Math.Round(300 * _config.Scale);
                _bubbleText.Text = T("审批: ", "Approve: ") + Shorten(topApproval.Summary, 24);
                _bubbleBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                _approvalBar.Visibility = Visibility.Visible;
                _bubbleBorder.Visibility = Visibility.Visible;
                double wNeed = Math.Max(baseW, Math.Min(Math.Round(360 * _config.Scale), MeasureBubbleTextWidth(_bubbleText.Text, 11.5) + 42));
                SetWindowSizeKeepingAnchor(wNeed, _baseWindowHeight + 28);
                return;
            }
            if (_approvalBar != null) _approvalBar.Visibility = Visibility.Collapsed;

            if (_isUpdatingSelf || !string.IsNullOrEmpty(_availableUpdateVersion))
            {
                _stackBack1.Visibility = Visibility.Collapsed;
                _stackBack2.Visibility = Visibility.Collapsed;
                _expandedStackPanel.Visibility = Visibility.Collapsed;
                _bubbleExpanded = false;
                _bubbleText.MaxWidth = Math.Round(300 * _config.Scale);
                _bubbleText.Text = _isUpdatingSelf && !string.IsNullOrEmpty(_selfUpdateStatusMsg)
                    ? _selfUpdateStatusMsg
                    : T("发现新版本 v" + _availableUpdateVersion + " · 点击一键更新", "New release v" + _availableUpdateVersion + " · Click to update");
                _bubbleBorder.Background = new SolidColorBrush(Color.FromArgb(245, 46, 16, 101));
                _bubbleBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(168, 85, 247));
                _bubbleBorder.Visibility = Visibility.Visible;
                double wNeed = Math.Max(baseW, Math.Min(Math.Round(360 * _config.Scale), MeasureBubbleTextWidth(_bubbleText.Text, 11.5) + 42));
                SetWindowSizeKeepingAnchor(wNeed, _baseWindowHeight);
                return;
            }

            if (_config.BubbleMode == "off")
            {
                _bubbleBorder.Visibility = Visibility.Hidden;
                _stackBack1.Visibility = Visibility.Collapsed;
                _stackBack2.Visibility = Visibility.Collapsed;
                _expandedStackPanel.Visibility = Visibility.Collapsed;
                _bubbleExpanded = false;
                SetWindowSizeKeepingAnchor(baseW, _baseWindowHeight);
                return;
            }

            if (!string.IsNullOrEmpty(_unlockedBannerAcc))
            {
                _stackBack1.Visibility = Visibility.Collapsed;
                _stackBack2.Visibility = Visibility.Collapsed;
                _expandedStackPanel.Visibility = Visibility.Collapsed;
                _bubbleExpanded = false;
                if (_bubbleAccIcon != null)
                {
                    _bubbleAccIcon.Source = CreateAccessoryIconBitmap(_unlockedBannerAcc);
                    _bubbleAccIcon.Visibility = Visibility.Visible;
                }
                _bubbleText.MaxWidth = Math.Round(300 * _config.Scale);
                string accTitle = GetAccessoryDisplayName(_unlockedBannerAcc);
                _bubbleText.Text = T("已解锁新配饰: " + accTitle, "Unlocked Accessory: " + accTitle);
                _bubbleBorder.Background = new SolidColorBrush(Color.FromArgb(245, 23, 23, 38));
                _bubbleBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(250, 204, 21));
                _bubbleBorder.Visibility = Visibility.Visible;
                double wNeed = Math.Max(baseW, Math.Min(Math.Round(360 * _config.Scale), MeasureBubbleTextWidth(_bubbleText.Text, 11.5) + 68));
                SetWindowSizeKeepingAnchor(wNeed, _baseWindowHeight);
                return;
            }

            // 贴边收起观察态：气泡靠屏幕内侧显示，保留文字不裁切（不再精简为无字色块）
            bool isDockedCompact = !string.IsNullOrEmpty(_dockSide) && !_dockPeekOut && !_fullscreenPeekActive && !_bubbleExpanded;
            if (isDockedCompact)
            {
                _bubbleHost.HorizontalAlignment = (_dockSide == "right") ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            }

            if (IsDetailedStyle())
            {
                var tasks = GetOrderedActiveTasks();
                var visibleTasks = _config.BubbleMode == "alerts"
                    ? tasks.Where(t => t.State == PetState.NeedsInput || t.State == PetState.Ready || t.State == PetState.Blocked).ToList()
                    : tasks;

                if (visibleTasks.Count == 0)
                {
                    _bubbleBorder.Visibility = Visibility.Hidden;
                    _stackBack1.Visibility = Visibility.Collapsed;
                    _stackBack2.Visibility = Visibility.Collapsed;
                    _expandedStackPanel.Visibility = Visibility.Collapsed;
                    _bubbleExpanded = false;
                    SetWindowSizeKeepingAnchor(baseW, _baseWindowHeight);
                    return;
                }

                double maxDetailTextW = Math.Round(330 * _config.Scale);
                double maxWinW = Math.Round(390 * _config.Scale);

                if (_bubbleExpanded && visibleTasks.Count >= 1)
                {
                    _bubbleBorder.Visibility = Visibility.Collapsed;
                    _stackBack1.Visibility = Visibility.Collapsed;
                    _stackBack2.Visibility = Visibility.Collapsed;
                    _expandedStackPanel.Children.Clear();

                    int showCount = Math.Min(5, visibleTasks.Count);
                    double widestText = 120;
                    for (int i = 0; i < showCount; i++)
                    {
                        double tw = MeasureBubbleTextWidth(FormatDetailedTaskLabel(visibleTasks[i]), 11.0);
                        if (tw > widestText) widestText = tw;
                    }
                    double cappedTextW = Math.Min(maxDetailTextW, widestText + 6);
                    for (int i = 0; i < showCount; i++)
                    {
                        _expandedStackPanel.Children.Add(BuildExpandedTaskRow(visibleTasks[i], cappedTextW));
                    }
                    _expandedStackPanel.Visibility = Visibility.Visible;
                    double targetW = Math.Min(maxWinW, Math.Max(baseW, Math.Ceiling(cappedTextW + 66)));
                    double extraH = Math.Max(0, (showCount - 1) * 31.0);
                    SetWindowSizeKeepingAnchor(targetW, _baseWindowHeight + extraH);
                    return;
                }

                _expandedStackPanel.Visibility = Visibility.Collapsed;

                var topTask = visibleTasks[0];
                bool isPinned = !string.IsNullOrWhiteSpace(_config.PinnedConversationId) &&
                    string.Equals(topTask.ConversationId, _config.PinnedConversationId, StringComparison.OrdinalIgnoreCase);
                string label = (isPinned ? "📌 " : "") + FormatDetailedTaskLabel(topTask);
                if (visibleTasks.Count > 1) label += " (+" + (visibleTasks.Count - 1) + ")";

                double labelW = Math.Min(maxDetailTextW, MeasureBubbleTextWidth(label, 11.5));
                double cardW = Math.Max(136, Math.Ceiling(labelW + 24));
                _bubbleText.MaxWidth = maxDetailTextW;
                _bubbleText.Text = label;
                _bubbleBorder.BorderBrush = new SolidColorBrush(isPinned ? Color.FromRgb(250, 204, 21) : GetStateAccentColor(topTask.State));
                _bubbleBorder.ToolTip = visibleTasks.Count > 1
                    ? T("悬停展开全部任务 · 点击打开: ", "Hover to expand all · Click to open: ") + topTask.Title
                    : (T("点击打开对话: ", "Click to open: ") + topTask.Title);
                _bubbleBorder.Visibility = Visibility.Visible;

                if (visibleTasks.Count >= 2)
                {
                    _stackBack1.Width = Math.Max(110, cardW - 14);
                    _stackBack1.BorderBrush = new SolidColorBrush(GetStateAccentColor(visibleTasks[1].State));
                    _stackBack1.Visibility = Visibility.Visible;
                }
                else
                {
                    _stackBack1.Visibility = Visibility.Collapsed;
                }

                if (visibleTasks.Count >= 3)
                {
                    _stackBack2.Width = Math.Max(92, cardW - 28);
                    _stackBack2.BorderBrush = new SolidColorBrush(GetStateAccentColor(visibleTasks[2].State));
                    _stackBack2.Visibility = Visibility.Visible;
                }
                else
                {
                    _stackBack2.Visibility = Visibility.Collapsed;
                }

                double targetWinW = Math.Min(maxWinW, Math.Max(baseW, cardW + 24));
                double stackExtraH = visibleTasks.Count >= 3 ? 12 : (visibleTasks.Count >= 2 ? 6 : 0);
                SetWindowSizeKeepingAnchor(targetWinW, _baseWindowHeight + stackExtraH);
                return;
            }

            // 简易模式（含多后台任务堆叠与点击展开轻量列表）
            var bgTasks = _state == PetState.BackgroundRunning
                ? _tasks.Values.Where(t => t.State == PetState.BackgroundRunning).OrderByDescending(t => t.UpdatedAt).ToList()
                : new List<TaskItem>();

            if (_state == PetState.BackgroundRunning && bgTasks.Count >= 2 && _bubbleExpanded && _config.BubbleMode == "always")
            {
                _bubbleBorder.Visibility = Visibility.Collapsed;
                _stackBack1.Visibility = Visibility.Collapsed;
                _stackBack2.Visibility = Visibility.Collapsed;
                _expandedStackPanel.Children.Clear();

                double maxBgTextW = Math.Round(330 * _config.Scale);
                double maxBgWinW = Math.Round(390 * _config.Scale);
                int showCount = Math.Min(5, bgTasks.Count);
                double widestText = 120;
                for (int i = 0; i < showCount; i++)
                {
                    double tw = MeasureBubbleTextWidth(FormatDetailedTaskLabel(bgTasks[i]), 11.0);
                    if (tw > widestText) widestText = tw;
                }
                double cappedTextW = Math.Min(maxBgTextW, widestText + 6);
                for (int i = 0; i < showCount; i++)
                {
                    _expandedStackPanel.Children.Add(BuildExpandedTaskRow(bgTasks[i], cappedTextW));
                }
                _expandedStackPanel.Visibility = Visibility.Visible;
                double targetW = Math.Min(maxBgWinW, Math.Max(baseW, Math.Ceiling(cappedTextW + 66)));
                double extraH = Math.Max(0, (showCount - 1) * 31.0);
                SetWindowSizeKeepingAnchor(targetW, _baseWindowHeight + extraH);
                return;
            }

            _expandedStackPanel.Visibility = Visibility.Collapsed;
            if (_state != PetState.BackgroundRunning || bgTasks.Count < 2) _bubbleExpanded = false;

            string msg = string.IsNullOrWhiteSpace(_statusMessage) ? defaultMsg : LocalizeBubbleMessage(_statusMessage);
            bool shouldShowBubble = !string.IsNullOrEmpty(msg) &&
                (_config.BubbleMode == "always" || (_config.BubbleMode == "alerts" && isAlert));
            if (_interactTextSec > 0 && !string.IsNullOrEmpty(_interactText))
            {
                msg = _interactText;
                shouldShowBubble = true;
            }

            double maxSimpleTextW = Math.Round(300 * _config.Scale);
            _bubbleText.MaxWidth = maxSimpleTextW;
            double simpleWinW = baseW;
            if (shouldShowBubble)
            {
                double measuredW = MeasureBubbleTextWidth(msg, 11.5);
                simpleWinW = Math.Max(baseW, Math.Min(Math.Round(344 * _config.Scale), Math.Ceiling(measuredW + 46)));
            }

            if (shouldShowBubble && bgTasks.Count >= 2)
            {
                double cardW = Math.Max(120, Math.Ceiling(Math.Min(maxSimpleTextW, MeasureBubbleTextWidth(msg, 11.5)) + 24));
                _stackBack1.Width = Math.Max(104, cardW - 14);
                _stackBack1.BorderBrush = new SolidColorBrush(Color.FromRgb(129, 140, 248));
                _stackBack1.Visibility = Visibility.Visible;
                if (bgTasks.Count >= 3)
                {
                    _stackBack2.Width = Math.Max(88, cardW - 28);
                    _stackBack2.BorderBrush = new SolidColorBrush(Color.FromRgb(129, 140, 248));
                    _stackBack2.Visibility = Visibility.Visible;
                }
                else
                {
                    _stackBack2.Visibility = Visibility.Collapsed;
                }
                SetWindowSizeKeepingAnchor(simpleWinW, _baseWindowHeight + (bgTasks.Count >= 3 ? 12 : 6));
            }
            else
            {
                _stackBack1.Visibility = Visibility.Collapsed;
                _stackBack2.Visibility = Visibility.Collapsed;
                SetWindowSizeKeepingAnchor(simpleWinW, _baseWindowHeight);
            }

            if (shouldShowBubble)
            {
                _bubbleText.Text = msg;
                Color borderClr = (_state == PetState.Idle || _state == PetState.Running) && _currentPack != null
                    ? _currentPack.ThemeColor
                    : badgeBg;
                _bubbleBorder.BorderBrush = new SolidColorBrush(borderClr);
                _bubbleBorder.ToolTip = bgTasks.Count >= 2
                    ? T("点击展开后台任务列表", "Click to expand background tasks")
                    : (string.IsNullOrWhiteSpace(_activeTitle)
                        ? T("点击打开对应 Antigravity 对话", "Click to open Antigravity conversation")
                        : (T("点击打开对话: ", "Open conversation: ") + _activeTitle));
                _bubbleBorder.Visibility = Visibility.Visible;
            }
            else
            {
                _bubbleBorder.Visibility = Visibility.Hidden;
            }
        }

        private void UpdateVisualState()
        {
            PetState effectiveState = HasPendingApproval() ? PetState.NeedsInput : _state;
            Color haloColor = Colors.Transparent;
            string badge = "";
            Color badgeBg = Colors.DodgerBlue;
            string defaultMsg = "";

            switch (effectiveState)
            {
                case PetState.Idle:
                    _badgeBorder.Visibility = Visibility.Collapsed;
                    break;
                case PetState.Running:
                    haloColor = Color.FromRgb(56, 189, 248);
                    badge = "⚡";
                    badgeBg = Color.FromRgb(14, 165, 233);
                    defaultMsg = BL("工作中");
                    break;
                case PetState.BackgroundRunning:
                    haloColor = Color.FromRgb(129, 140, 248);
                    badge = "🌙";
                    badgeBg = Color.FromRgb(99, 102, 241);
                    defaultMsg = BL("后台运行中");
                    break;
                case PetState.NeedsInput:
                    haloColor = Color.FromRgb(251, 191, 36);
                    badge = "!";
                    badgeBg = Color.FromRgb(245, 158, 11);
                    defaultMsg = BL("needsInput");
                    break;
                case PetState.Ready:
                    haloColor = Color.FromRgb(52, 211, 153);
                    badge = "✓";
                    badgeBg = Color.FromRgb(16, 185, 129);
                    defaultMsg = BL("ready.default");
                    break;
                case PetState.Blocked:
                    haloColor = Color.FromRgb(248, 113, 113);
                    badge = "✕";
                    badgeBg = Color.FromRgb(239, 68, 68);
                    defaultMsg = BL("blocked");
                    break;
            }

            if (string.IsNullOrEmpty(badge) && !string.IsNullOrEmpty(_availableUpdateVersion))
            {
                haloColor = Color.FromRgb(192, 132, 252);
                badge = "↑";
                badgeBg = Color.FromRgb(168, 85, 247);
            }

            _statusHalo.Fill = new RadialGradientBrush(
                Color.FromArgb(185, haloColor.R, haloColor.G, haloColor.B),
                Color.FromArgb(0, haloColor.R, haloColor.G, haloColor.B));

            bool isDockedCompact = !string.IsNullOrEmpty(_dockSide) && !_dockPeekOut && !_fullscreenPeekActive && !_bubbleExpanded;
            if (!string.IsNullOrEmpty(badge) && !isDockedCompact)
            {
                // 用户要求移除状态角标（蓝白圆形雷霆标）：不再显示
                _badgeText.Text = badge;
                _badgeBorder.Background = new SolidColorBrush(badgeBg);
                _badgeBorder.Visibility = Visibility.Collapsed;
            }
            else
            {
                _badgeBorder.Visibility = Visibility.Collapsed;
            }

            bool isAlert = (effectiveState == PetState.NeedsInput || effectiveState == PetState.Ready || effectiveState == PetState.Blocked);
            UpdateBubbleDisplay(badgeBg, isAlert, defaultMsg);
        }

        private void OpenAntigravityConversation(string conversationId, string titleHint)
        {
            string targetId = string.IsNullOrWhiteSpace(conversationId) ? _lastConversationId : conversationId;
            if (string.Equals(targetId, "preview", StringComparison.OrdinalIgnoreCase))
            {
                targetId = _lastConversationId;
            }

            // 第一级：Win32 枚举所有 Antigravity 顶层窗口强制唤醒并置前
            try
            {
                var agyPids = new HashSet<uint>();
                foreach (int pid in GetAntigravityProcessIds())
                {
                    agyPids.Add((uint)pid);
                }

                IntPtr bestMatch = IntPtr.Zero;
                IntPtr fallbackWin = IntPtr.Zero;

                if (agyPids.Count > 0)
                {
                    EnumWindows((hWnd, lParam) =>
                    {
                        uint pid;
                        GetWindowThreadProcessId(hWnd, out pid);
                        if (!agyPids.Contains(pid)) return true;

                        RECT r;
                        if (!GetWindowRect(hWnd, out r)) return true;
                        int w = r.Right - r.Left;
                        int h = r.Bottom - r.Top;
                        if (w < 240 || h < 180) return true;

                        var sb = new StringBuilder(256);
                        GetWindowText(hWnd, sb, 256);
                        string winTitle = sb.ToString();
                        if (string.IsNullOrWhiteSpace(winTitle) && !IsWindowVisible(hWnd)) return true;

                        if (fallbackWin == IntPtr.Zero) fallbackWin = hWnd;
                        if (!string.IsNullOrWhiteSpace(titleHint) &&
                            winTitle.IndexOf(Shorten(titleHint, 12).Replace("…", ""), StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            bestMatch = hWnd;
                            return false;
                        }
                        if (winTitle.IndexOf("Antigravity", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            bestMatch = hWnd;
                        }
                        return true;
                    }, IntPtr.Zero);
                }

                IntPtr targetHwnd = bestMatch != IntPtr.Zero ? bestMatch : fallbackWin;
                if (targetHwnd != IntPtr.Zero)
                {
                    if (IsIconic(targetHwnd))
                    {
                        ShowWindow(targetHwnd, SW_RESTORE);
                    }
                    else
                    {
                        ShowWindow(targetHwnd, SW_SHOW);
                    }
                    // 发送空键盘事件解除前台锁定限制
                    keybd_event(0, 0, 0, UIntPtr.Zero);
                    BringWindowToTop(targetHwnd);
                    SetForegroundWindow(targetHwnd);
                    SwitchToThisWindow(targetHwnd, true);
                }
            }
            catch { }

            // 第二级：异步通过 Electron Deep-Link 唤醒主窗（即使已关闭到后台托盘或未启动）并路由到对应对话
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string deepLink = (!string.IsNullOrWhiteSpace(targetId) &&
                                       !targetId.Equals("default", StringComparison.OrdinalIgnoreCase))
                        ? ("antigravity://conversation/" + Uri.EscapeDataString(targetId))
                        : "antigravity://open";

                    string agyExe = FindAntigravityExePath();

                    if (!string.IsNullOrEmpty(agyExe))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = agyExe,
                            Arguments = deepLink,
                            UseShellExecute = false
                        });
                    }
                    else
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = deepLink,
                            UseShellExecute = true
                        });
                    }
                }
                catch { }
            });
        }

        private static Style _cachedMenuStyle;
        private static Style _cachedMenuItemStyle;
        private static Style _cachedSepStyle;

        private static void EnsureContextMenuStyles()
        {
            if (_cachedMenuStyle != null && _cachedMenuItemStyle != null && _cachedSepStyle != null) return;
            try
            {
                string menuXaml =
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'>" +
                    "  <Setter Property='Background' Value='#1D1D21'/>" +
                    "  <Setter Property='BorderBrush' Value='#34343B'/>" +
                    "  <Setter Property='BorderThickness' Value='1'/>" +
                    "  <Setter Property='Foreground' Value='#F4F4F5'/>" +
                    "  <Setter Property='Padding' Value='4'/>" +
                    "  <Setter Property='HasDropShadow' Value='True'/>" +
                    "  <Setter Property='Template'>" +
                    "    <Setter.Value>" +
                    "      <ControlTemplate TargetType='ContextMenu'>" +
                    "        <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' Padding='{TemplateBinding Padding}'>" +
                    "          <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
                    "        </Border>" +
                    "      </ControlTemplate>" +
                    "    </Setter.Value>" +
                    "  </Setter>" +
                    "</Style>";

                string itemXaml =
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'>" +
                    "  <Setter Property='Foreground' Value='#F4F4F5'/>" +
                    "  <Setter Property='FontSize' Value='12.5'/>" +
                    "  <Setter Property='Padding' Value='10,7'/>" +
                    "  <Setter Property='MinHeight' Value='30'/>" +
                    "  <Setter Property='Template'>" +
                    "    <Setter.Value>" +
                    "      <ControlTemplate TargetType='MenuItem'>" +
                    "        <Grid>" +
                    "          <Border x:Name='Bd' Background='Transparent' CornerRadius='5' Padding='{TemplateBinding Padding}' Margin='1,1'>" +
                    "            <Grid>" +
                    "              <Grid.ColumnDefinitions>" +
                    "                <ColumnDefinition Width='18'/>" +
                    "                <ColumnDefinition Width='*'/>" +
                    "                <ColumnDefinition Width='18'/>" +
                    "              </Grid.ColumnDefinitions>" +
                    "              <TextBlock x:Name='CheckMark' Grid.Column='0' Text='✓' FontSize='11' FontWeight='Bold' Foreground='#60A5FA' VerticalAlignment='Center' HorizontalAlignment='Left' Visibility='Collapsed'/>" +
                    "              <ContentPresenter Grid.Column='1' ContentSource='Header' VerticalAlignment='Center' RecognizesAccessKey='True'/>" +
                    "              <TextBlock x:Name='Arrow' Grid.Column='2' Text='▸' FontSize='11' Foreground='#A1A1AA' VerticalAlignment='Center' HorizontalAlignment='Right' Visibility='Collapsed'/>" +
                    "            </Grid>" +
                    "          </Border>" +
                    "          <Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='-4' VerticalOffset='-4' IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>" +
                    "            <Border Background='#1D1D21' BorderBrush='#34343B' BorderThickness='1' CornerRadius='8' Padding='4' MinWidth='176'>" +
                    "              <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>" +
                    "            </Border>" +
                    "          </Popup>" +
                    "        </Grid>" +
                    "        <ControlTemplate.Triggers>" +
                    "          <Trigger Property='Role' Value='SubmenuHeader'>" +
                    "            <Setter TargetName='Arrow' Property='Visibility' Value='Visible'/>" +
                    "          </Trigger>" +
                    "          <Trigger Property='Role' Value='TopLevelHeader'>" +
                    "            <Setter TargetName='Arrow' Property='Visibility' Value='Visible'/>" +
                    "          </Trigger>" +
                    "          <Trigger Property='IsChecked' Value='True'>" +
                    "            <Setter TargetName='CheckMark' Property='Visibility' Value='Visible'/>" +
                    "          </Trigger>" +
                    "          <Trigger Property='IsHighlighted' Value='True'>" +
                    "            <Setter TargetName='Bd' Property='Background' Value='#2E2E36'/>" +
                    "          </Trigger>" +
                    "          <Trigger Property='IsSubmenuOpen' Value='True'>" +
                    "            <Setter TargetName='Bd' Property='Background' Value='#2E2E36'/>" +
                    "          </Trigger>" +
                    "          <Trigger Property='IsEnabled' Value='False'>" +
                    "            <Setter Property='Foreground' Value='#8E8E98'/>" +
                    "          </Trigger>" +
                    "        </ControlTemplate.Triggers>" +
                    "      </ControlTemplate>" +
                    "    </Setter.Value>" +
                    "  </Setter>" +
                    "</Style>";

                string sepXaml =
                    "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'>" +
                    "  <Setter Property='Height' Value='1'/>" +
                    "  <Setter Property='Margin' Value='8,4'/>" +
                    "  <Setter Property='Background' Value='#2E2E35'/>" +
                    "  <Setter Property='Template'>" +
                    "    <Setter.Value>" +
                    "      <ControlTemplate TargetType='Separator'>" +
                    "        <Border Height='1' Background='{TemplateBinding Background}' Margin='{TemplateBinding Margin}'/>" +
                    "      </ControlTemplate>" +
                    "    </Setter.Value>" +
                    "  </Setter>" +
                    "</Style>";

                _cachedMenuStyle = (Style)System.Windows.Markup.XamlReader.Parse(menuXaml);
                _cachedMenuItemStyle = (Style)System.Windows.Markup.XamlReader.Parse(itemXaml);
                _cachedSepStyle = (Style)System.Windows.Markup.XamlReader.Parse(sepXaml);
            }
            catch
            {
                _cachedMenuStyle = null;
                _cachedMenuItemStyle = null;
                _cachedSepStyle = null;
            }
        }

        private void ApplyMenuItemStyle(MenuItem item)
        {
            if (item == null || _cachedMenuItemStyle == null) return;
            item.Style = _cachedMenuItemStyle;
            foreach (object child in item.Items)
            {
                var sub = child as MenuItem;
                if (sub != null) ApplyMenuItemStyle(sub);
                else if (child is Separator && _cachedSepStyle != null) ((Separator)child).Style = _cachedSepStyle;
            }
        }

        private void RebuildContextMenu()
        {
            EnsureContextMenuStyles();
            var menu = new ContextMenu();
            if (_cachedMenuStyle != null) menu.Style = _cachedMenuStyle;

            string stateLabel = "● " + StateToFriendlyLabel(_state);
            menu.Items.Add(new MenuItem { Header = stateLabel, IsEnabled = false });
            menu.Items.Add(MakeMenuItem(T("🐟 投喂小鱼干", "🐟 Feed Fish"), () => TriggerFeed()));
            menu.Items.Add(MakeMenuItem(T("🎾 一起玩耍", "🎾 Play Together"), () => TriggerPlay()));
            menu.Items.Add(new Separator());
            int bgCount = _tasks.Values.Count(t => t.State == PetState.BackgroundRunning);
            if (bgCount > 0)
            {
                menu.Items.Add(MakeMenuItem(T("清除后台任务 (" + bgCount + ")", "Clear Background (" + bgCount + ")"), () =>
                {
                    var keys = _tasks.Values.Where(t => t.State == PetState.BackgroundRunning).Select(t => t.ConversationId).ToList();
                    foreach (var k in keys) _tasks.Remove(k);
                    RecomputeEffectiveState();
                    UpdateAccessoryVisual();
                    SyncFullscreenAndEdgeState();
                }));
            }
            menu.Items.Add(new Separator());

            menu.Items.Add(MakeMenuItem(T("📊 用量", "📊 Usage"), () => OpenUsageWindow()));
            menu.Items.Add(MakeMenuItem(L("menu.settings"), () =>
            {
                OpenStandaloneSettingsWindow();
            }));

            menu.Items.Add(new Separator());
            menu.Items.Add(MakeMenuItem(T("🚪 退出桌宠", "🚪 Quit Pet"), () => { _config.Enabled = false; SaveConfig(); Close(); }));

            foreach (object obj in menu.Items)
            {
                var mi = obj as MenuItem;
                if (mi != null) ApplyMenuItemStyle(mi);
                else if (obj is Separator && _cachedSepStyle != null) ((Separator)obj).Style = _cachedSepStyle;
            }

            _stageGrid.ContextMenu = menu;
        }

        // ================= 用量窗口（星夜紫自绘·当前会话汇总+明细） =================
        private Window _usageWindow;
        private Dictionary<string, object> _usageData;
        private bool _usageLoading;
        private TextBlock _usageMeta;
        private StackPanel _usageListPanel;
        private TextBlock _uProcessed, _uCached, _uUncached, _uOutput, _uSaved;
        private TextBlock _uCacheHit;
        private Border _uCacheHitBadge;
        private ColumnDefinition _barInputCol, _barCachedCol, _barOutputCol;
        private TextBlock _legInput, _legCached, _legOutput;

        private static Dictionary<string, object> AsDict(object o) { return o as Dictionary<string, object>; }

        private static double GetNum(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0.0;
            try { return Convert.ToDouble(d[key]); } catch { return 0.0; }
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return d[key].ToString();
        }

        private static string FmtTokens(double v)
        {
            if (v >= 1e9) return (v / 1e9).ToString("0.##") + "B";
            if (v >= 1e6) return (v / 1e6).ToString("0.##") + "M";
            if (v >= 1e3) return (v / 1e3).ToString("0.#") + "K";
            return ((long)v).ToString();
        }

        private static string FmtUsd(double v) { return "$" + v.ToString("0.00"); }

        private static StackPanel MakeSummaryCell(string label, out TextBlock value)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(124, 118, 168)) });
            value = new TextBlock { Text = "—", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)), Margin = new Thickness(0, 2, 0, 0) };
            sp.Children.Add(value);
            return sp;
        }

        private static Button MakeFlatButton(string text, Action onClick)
        {
            var b = new Button
            {
                Content = text,
                Cursor = Cursors.Hand,
                Focusable = false,
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromRgb(156, 148, 199)),
                Padding = new Thickness(10, 4, 10, 4),
                FontSize = 12
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Button.PaddingProperty));
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            b.Click += (s, e) => onClick();
            return b;
        }

        private static void MakeUsageCard(string label, double valueFont, out Border card, out TextBlock valueTb)
        {
            var lab = new TextBlock { Text = label, FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(124, 118, 168)) };
            var val = new TextBlock { Text = "—", FontSize = valueFont, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)), Margin = new Thickness(0, 2, 0, 0) };
            var sp = new StackPanel();
            sp.Children.Add(lab);
            sp.Children.Add(val);
            card = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(150, 40, 37, 74)),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8, 12, 9),
                Margin = new Thickness(2, 0, 2, 4),
                Child = sp
            };
            valueTb = val;
        }

        private static TextBlock MakeLegendItem(StackPanel legend, Brush dot, string text)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            var dotB = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2), Background = dot, VerticalAlignment = VerticalAlignment.Center };
            var tb = new TextBlock { Text = text, FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(200, 195, 230)), Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            item.Children.Add(dotB);
            item.Children.Add(tb);
            legend.Children.Add(item);
            return tb;
        }

        private void OpenUsageWindow()
        {
            if (_usageWindow != null) { try { _usageWindow.Activate(); } catch { } return; }

            var win = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                Width = 460,
                Height = 500,
                ShowInTaskbar = false,
                Topmost = true,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Title = T("模型用量", "Model Usage")
            };
            win.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed) { try { win.DragMove(); } catch { } }
            };
            win.Closed += (s, e) => { _usageWindow = null; _usageData = null; };

            var root = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(247, 18, 16, 36)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(59, 55, 106)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(20, 16, 20, 16)
            };
            root.Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 0, Opacity = 0.5 };
            win.Content = root;

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.Child = grid;

            // 标题行：模型用量 + 当前会话标题 + 刷新/关闭
            var headerLeft = new StackPanel();
            headerLeft.Children.Add(new TextBlock { Text = T("模型用量", "Model Usage"), FontSize = 16, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(243, 240, 255)) });
            _usageMeta = new TextBlock { Text = T("加载中…", "Loading…"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(124, 118, 168)), Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            headerLeft.Children.Add(_usageMeta);
            var headerRight = new StackPanel { Orientation = Orientation.Horizontal };
            var refreshBtn = MakeFlatButton("⟳", () => LoadUsageData());
            refreshBtn.FontSize = 14;
            var closeBtn = MakeFlatButton("✕", () => { try { win.Close(); } catch { } });
            closeBtn.FontSize = 13;
            closeBtn.Margin = new Thickness(2, 0, 0, 0);
            headerRight.Children.Add(refreshBtn);
            headerRight.Children.Add(closeBtn);
            var header = new DockPanel();
            DockPanel.SetDock(headerRight, Dock.Right);
            DockPanel.SetDock(headerLeft, Dock.Left);
            header.Children.Add(headerRight);
            header.Children.Add(headerLeft);
            Grid.SetRow(header, 0);
            grid.Children.Add(header);

            // Row 1：汇总区（当前会话，3 列 × 2 行）
            var sumGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            for (int ci = 0; ci < 3; ci++) sumGrid.ColumnDefinitions.Add(new ColumnDefinition());
            sumGrid.RowDefinitions.Add(new RowDefinition());
            sumGrid.RowDefinitions.Add(new RowDefinition());
            StackPanel cellProc = MakeSummaryCell(T("已处理 Token", "Processed"), out _uProcessed);
            Grid.SetColumn(cellProc, 0); Grid.SetRow(cellProc, 0);
            sumGrid.Children.Add(cellProc);
            var cellCached = new StackPanel();
            cellCached.Children.Add(new TextBlock { Text = T("缓存输入", "Cached input"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(124, 118, 168)) });
            var cachedRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
            _uCached = new TextBlock { Text = "—", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)) };
            _uCacheHit = new TextBlock { Text = "", FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromRgb(196, 181, 253)), Padding = new Thickness(5, 1, 5, 2) };
            _uCacheHitBadge = new Border { Background = new SolidColorBrush(Color.FromArgb(170, 74, 60, 122)), CornerRadius = new CornerRadius(6), Child = _uCacheHit, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 0, 2), Visibility = Visibility.Collapsed };
            cachedRow.Children.Add(_uCached);
            cachedRow.Children.Add(_uCacheHitBadge);
            cellCached.Children.Add(cachedRow);
            Grid.SetColumn(cellCached, 1); Grid.SetRow(cellCached, 0);
            sumGrid.Children.Add(cellCached);
            StackPanel cellUnc = MakeSummaryCell(T("未缓存输入", "Uncached"), out _uUncached);
            Grid.SetColumn(cellUnc, 2); Grid.SetRow(cellUnc, 0);
            sumGrid.Children.Add(cellUnc);
            StackPanel cellOut = MakeSummaryCell(T("输出", "Output"), out _uOutput);
            cellOut.Margin = new Thickness(0, 10, 0, 0);
            Grid.SetColumn(cellOut, 0); Grid.SetRow(cellOut, 1);
            sumGrid.Children.Add(cellOut);
            StackPanel cellSaved = MakeSummaryCell(T("缓存节省", "Savings"), out _uSaved);
            cellSaved.Margin = new Thickness(0, 10, 0, 0);
            _uSaved.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            Grid.SetColumn(cellSaved, 1); Grid.SetRow(cellSaved, 1);
            sumGrid.Children.Add(cellSaved);
            var sumSep = new Border { Height = 1, Background = new SolidColorBrush(Color.FromRgb(42, 39, 76)), Margin = new Thickness(0, 12, 0, 12) };
            var sumBlock = new StackPanel();
            sumBlock.Children.Add(new TextBlock { Text = T("今日 · 当前会话汇总", "Today · Current session"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(200, 195, 230)) });
            sumBlock.Children.Add(sumGrid);
            sumBlock.Children.Add(sumSep);
            Grid.SetRow(sumBlock, 1);
            grid.Children.Add(sumBlock);

            // Row 2：按类型分布（分段条 + 图例 + 分隔线）
            var distBlock = new StackPanel();
            distBlock.Children.Add(new TextBlock { Text = T("按类型分布", "By type"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(200, 195, 230)) });
            var segGrid = new Grid();
            _barInputCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            _barCachedCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            _barOutputCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
            segGrid.ColumnDefinitions.Add(_barInputCol);
            segGrid.ColumnDefinitions.Add(_barCachedCol);
            segGrid.ColumnDefinitions.Add(_barOutputCol);
            var seg1 = new Border { Background = new SolidColorBrush(Color.FromRgb(129, 140, 248)), Margin = new Thickness(0, 0, 1.5, 0) };
            var seg2 = new Border { Background = new SolidColorBrush(Color.FromRgb(196, 181, 253)), Margin = new Thickness(1.5, 0, 1.5, 0) };
            var seg3 = new Border { Background = new SolidColorBrush(Color.FromRgb(52, 211, 153)), Margin = new Thickness(1.5, 0, 0, 0) };
            Grid.SetColumn(seg1, 0);
            Grid.SetColumn(seg2, 1);
            Grid.SetColumn(seg3, 2);
            segGrid.Children.Add(seg1);
            segGrid.Children.Add(seg2);
            segGrid.Children.Add(seg3);
            var barClip = new Border { CornerRadius = new CornerRadius(3), ClipToBounds = true, Height = 6, Margin = new Thickness(0, 6, 0, 0), Child = segGrid };
            distBlock.Children.Add(barClip);
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            _legInput = MakeLegendItem(legend, new SolidColorBrush(Color.FromRgb(129, 140, 248)), T("输入", "Input"));
            _legCached = MakeLegendItem(legend, new SolidColorBrush(Color.FromRgb(196, 181, 253)), T("缓存读取", "Cached read"));
            _legOutput = MakeLegendItem(legend, new SolidColorBrush(Color.FromRgb(52, 211, 153)), T("输出", "Output"));
            distBlock.Children.Add(legend);
            distBlock.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.FromRgb(42, 39, 76)), Margin = new Thickness(0, 12, 0, 12) });
            Grid.SetRow(distBlock, 2);
            grid.Children.Add(distBlock);

            // Row 3：模型明细小标题
            var detailTitle = new TextBlock { Text = T("模型明细", "Model breakdown"), FontSize = 11, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(200, 195, 230)) };
            Grid.SetRow(detailTitle, 3);
            grid.Children.Add(detailTitle);

            // Row 4：模型明细列表
            _usageListPanel = new StackPanel { Margin = new Thickness(2, 6, 2, 0) };
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            sv.Content = _usageListPanel;
            Grid.SetRow(sv, 4);
            grid.Children.Add(sv);

            _usageWindow = win;
            win.Show();
            LoadUsageData();
        }

        private void LoadUsageData()
        {
            if (_usageLoading || _usageWindow == null) return;
            _usageLoading = true;
            var disp = _usageWindow.Dispatcher;
            disp.BeginInvoke((Action)(() =>
            {
                if (_usageListPanel != null)
                {
                    _usageListPanel.Children.Clear();
                    _usageListPanel.Children.Add(new TextBlock { Text = T("加载中…", "Loading…"), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(124, 118, 168)), Margin = new Thickness(4, 10, 0, 0) });
                }
            }));
            // 获取真正当前活跃的会话 ID（UI 线程上读取，避免后台线程访问）
            string targetConvId = (!string.IsNullOrWhiteSpace(_activeConversationId) && !_activeConversationId.Equals("default", StringComparison.OrdinalIgnoreCase))
                ? _activeConversationId
                : ((!string.IsNullOrWhiteSpace(_lastConversationId) && !_lastConversationId.Equals("default", StringComparison.OrdinalIgnoreCase))
                    ? _lastConversationId
                    : "");
            string targetTitle = "";
            if (!string.IsNullOrWhiteSpace(targetConvId))
            {
                TaskItem activeTask;
                if (_tasks.TryGetValue(targetConvId, out activeTask))
                {
                    if (!string.IsNullOrWhiteSpace(activeTask.ParentConversationId))
                        targetConvId = activeTask.ParentConversationId;
                    targetTitle = activeTask.Title ?? "";
                }
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                string json = null;
                string err = null;
                try { json = RunNodeUsageQuery(targetConvId, targetTitle); }
                catch (Exception ex) { err = ex.Message; }
                Dictionary<string, object> data = null;
                if (!string.IsNullOrEmpty(json))
                {
                    try
                    {
                        var ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                        data = ser.Deserialize<Dictionary<string, object>>(json);
                    }
                    catch (Exception ex) { err = ex.Message; }
                }
                else if (string.IsNullOrEmpty(err)) { err = "node: empty output"; }
                disp.BeginInvoke((Action)(delegate
                {
                    _usageLoading = false;
                    if (_usageWindow == null) return;
                    if (data != null)
                    {
                        _usageData = data;
                        UpdateUsageUi();
                    }
                    else if (_usageListPanel != null)
                    {
                        _usageListPanel.Children.Clear();
                        var errTb = new TextBlock
                        {
                            Text = T("读取用量失败", "Failed to read usage") + (string.IsNullOrEmpty(err) ? "" : ("\n" + err)) + "\n" + T("请确认本机已安装 Node.js，且存在 Usage 插件目录", "Requires Node.js and the usage plugin directory"),
                            FontSize = 11,
                            Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113)),
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(4, 10, 4, 0)
                        };
                        _usageListPanel.Children.Add(errTb);
                    }
                }));
            });
        }

        private static string RunNodeUsageQuery(string targetConvId, string targetTitle)
        {
            string modulePath = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gemini", "config", "plugins", "usage", "sidecars", "usage_panel", "usage_reader.mjs");
            if (!File.Exists(modulePath)) throw new FileNotFoundException("usage_reader.mjs not found");
            string fileUrl = new Uri(modulePath).AbsoluteUri;
            string script = "import('" + fileUrl + "').then(m=>{"
                + "const all=m.queryUsage({period:'today',scope:'all'});"
                + "const ss=(all.breakdown&&all.breakdown.sessions)||[];"
                + "let cid=process.env.PET_CONV_ID||'';"
                + "let title=process.env.PET_CONV_TITLE||'';"
                + "if(cid){const hit=ss.find(s=>s.sessionId===cid);if(hit&&hit.title)title=hit.title;}"
                + "else{let best=null;for(const s of ss){if(!best||(s.lastTimestampMs||0)>(best.lastTimestampMs||0))best=s;}if(best){cid=best.sessionId||'';if(best.title)title=best.title;}}"
                + "const r=m.queryUsage({period:'today',scope:'current',currentConversationId:cid});"
                + "r.currentConversationTitle=title||cid;console.log(JSON.stringify(r))})";
            var psi = new ProcessStartInfo
            {
                FileName = "node",
                Arguments = "--no-warnings -e \"" + script + "\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.EnvironmentVariables["PET_CONV_ID"] = targetConvId ?? "";
            psi.EnvironmentVariables["PET_CONV_TITLE"] = targetTitle ?? "";
            using (var p = Process.Start(psi))
            {
                var errSb = new StringBuilder();
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) errSb.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                string output;
                using (var reader = new StreamReader(p.StandardOutput.BaseStream, Encoding.UTF8))
                {
                    output = reader.ReadToEnd();
                }
                if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } }
                if (string.IsNullOrWhiteSpace(output))
                {
                    string es = errSb.ToString().Trim();
                    throw new Exception(es.Length > 300 ? es.Substring(0, 300) : es);
                }
                return output.Trim();
            }
        }

        private void UpdateUsageUi()
        {
            var data = _usageData;
            if (data == null) return;
            string convTitle = GetStr(data, "currentConversationTitle");
            _usageMeta.Text = T("当前会话：", "Current: ") + (string.IsNullOrEmpty(convTitle) ? "-" : convTitle);
            var totals = AsDict(data.ContainsKey("totals") ? data["totals"] : null);
            if (totals != null)
            {
                if (_uProcessed != null)
                {
                    _uProcessed.Text = FmtTokens(GetNum(totals, "processedTokens"));
                    _uCached.Text = FmtTokens(GetNum(totals, "cachedInputTokens"));
                    _uUncached.Text = FmtTokens(GetNum(totals, "uncachedInputTokens"));
                    _uOutput.Text = FmtTokens(GetNum(totals, "outputTokens"));
                    _uSaved.Text = FmtUsd(GetNum(totals, "cacheSavingsUsd"));
                    double hr = GetNum(totals, "cacheHitRate");
                    if (hr > 0)
                    {
                        _uCacheHit.Text = (hr * 100).ToString("0.#") + "%";
                        if (_uCacheHitBadge != null) _uCacheHitBadge.Visibility = Visibility.Visible;
                    }
                    else if (_uCacheHitBadge != null) _uCacheHitBadge.Visibility = Visibility.Collapsed;
                }
                double inTok = GetNum(totals, "uncachedInputTokens");
                double cachedTok = GetNum(totals, "cachedInputTokens");
                double outTok = GetNum(totals, "outputTokens");
                if (_barInputCol != null)
                {
                    double sum = inTok + cachedTok + outTok;
                    if (sum <= 0) { inTok = cachedTok = outTok = 1; sum = 3; }
                    _barInputCol.Width = new GridLength(Math.Max(inTok / sum * 100, 0.15), GridUnitType.Star);
                    _barCachedCol.Width = new GridLength(Math.Max(cachedTok / sum * 100, 0.15), GridUnitType.Star);
                    _barOutputCol.Width = new GridLength(Math.Max(outTok / sum * 100, 0.15), GridUnitType.Star);
                }
                if (_legInput != null)
                {
                    _legInput.Text = T("输入 ", "Input ") + FmtTokens(inTok);
                    _legCached.Text = T("缓存读取 ", "Cached read ") + FmtTokens(cachedTok);
                    _legOutput.Text = T("输出 ", "Output ") + FmtTokens(outTok);
                }
            }
            RebuildUsageList();
        }

        private void RebuildUsageList()
        {
            var panel = _usageListPanel;
            if (panel == null || _usageData == null) return;
            panel.Children.Clear();
            List<Dictionary<string, object>> dicts = new List<Dictionary<string, object>>();
            int totalRows = 0;
            var breakdown = AsDict(_usageData.ContainsKey("breakdown") ? _usageData["breakdown"] : null);
            if (breakdown != null)
            {
                // JavaScriptSerializer 会把 JSON 数组反序列化为 ArrayList，而不是 object[]
                if (breakdown.ContainsKey("models") && breakdown["models"] is System.Collections.IEnumerable)
                {
                    foreach (var o in (System.Collections.IEnumerable)breakdown["models"])
                    {
                        var d = o as Dictionary<string, object>;
                        if (d != null)
                        {
                            totalRows++;
                            if (dicts.Count < 12) dicts.Add(d);
                        }
                    }
                }
            }
            if (dicts.Count == 0)
            {
                panel.Children.Add(new TextBlock { Text = T("暂无数据", "No data"), FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(124, 118, 168)), Margin = new Thickness(4, 10, 0, 0) });
                return;
            }
            double maxVal = 0;
            foreach (var d in dicts)
            {
                double v = GetNum(d, "processedTokens");
                if (v > maxVal) maxVal = v;
            }
            for (int i = 0; i < dicts.Count; i++)
            {
                var d = dicts[i];
                string name = GetStr(d, "model");
                double proc = GetNum(d, "processedTokens");
                double cachedIn = GetNum(d, "cachedInputTokens");
                double uncachedIn = GetNum(d, "uncachedInputTokens");
                double outputTok = GetNum(d, "outputTokens");
                double hitRate = GetNum(d, "cacheHitRate");
                double cost = GetNum(d, "costUsd");
                string sub = "缓存 " + FmtTokens(cachedIn) + " (" + (hitRate * 100).ToString("0.0") + "%)"
                    + T(" · 输入 ", " · in ") + FmtTokens(uncachedIn)
                    + T(" · 输出 ", " · out ") + FmtTokens(outputTok);
                if (cost > 0) sub += T(" · 费用 ", " · cost ") + FmtUsd(cost);
                AddUsageRow(panel, (i + 1).ToString(), string.IsNullOrEmpty(name) ? "-" : name, sub, proc, maxVal, FmtTokens(proc));
            }
            if (totalRows > 12)
            {
                panel.Children.Add(new TextBlock { Text = T("… 仅显示前 12 条", "… top 12 only"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(110, 104, 148)), Margin = new Thickness(4, 6, 0, 0) });
            }
        }

        private void AddUsageRow(StackPanel panel, string idx, string name, string sub, double value, double max, string valueText)
        {
            var idxTb = new TextBlock { Text = idx, FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromRgb(110, 104, 148)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            var nameTb = new TextBlock { Text = name, FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(216, 210, 245)), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var valTb = new TextBlock { Text = valueText, FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(167, 139, 250)), VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold };
            var nameSp = new StackPanel();
            nameSp.Children.Add(nameTb);
            if (!string.IsNullOrEmpty(sub))
            {
                nameSp.Children.Add(new TextBlock { Text = sub, FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromRgb(110, 104, 148)) });
            }
            var rowGrid = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(idxTb, 0); rowGrid.Children.Add(idxTb);
            Grid.SetColumn(nameSp, 1); rowGrid.Children.Add(nameSp);
            Grid.SetColumn(valTb, 2); rowGrid.Children.Add(valTb);

            double frac = (max > 0) ? Math.Max(0.015, value / max) : 0.015;
            var barGrid = new Grid { Height = 4, Margin = new Thickness(16, 1, 2, 6) };
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frac, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.0001, 1.0 - frac), GridUnitType.Star) });
            var fill = new Border { Background = new SolidColorBrush(Color.FromArgb(220, 139, 92, 246)), CornerRadius = new CornerRadius(2) };
            Grid.SetColumn(fill, 0);
            barGrid.Children.Add(fill);

            var rowSp = new StackPanel();
            rowSp.Children.Add(rowGrid);
            rowSp.Children.Add(barGrid);
            panel.Children.Add(rowSp);
        }

        private MenuItem MakeMenuItem(string header, Action onClick)
        {
            var item = new MenuItem { Header = header };
            item.Click += (s, e) => onClick();
            return item;
        }

        private MenuItem MakeCheckItem(string header, bool isChecked, Action onClick)
        {
            var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = isChecked };
            item.Click += (s, e) => onClick();
            return item;
        }

        private void ToggleVisibility()
        {
            if (IsVisible) Hide();
            else
            {
                Show();
                StartTransient(TransientAction.Wave, 8);
            }
        }

        private static bool PingStandalonePanel(int port)
        {
            if (port <= 0 || port > 65535) return false;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/api/ping");
                req.Method = "GET";
                req.Timeout = 400;
                req.ReadWriteTimeout = 400;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string body = sr.ReadToEnd();
                    return body.Contains("antigravity-pet-panel");
                }
            }
            catch
            {
                return false;
            }
        }

        private static int ReadStandalonePanelPort(string infoPath)
        {
            try
            {
                if (!File.Exists(infoPath)) return 0;
                string raw = File.ReadAllText(infoPath, Encoding.UTF8);
                var ser = new JavaScriptSerializer();
                var obj = ser.Deserialize<Dictionary<string, object>>(raw);
                if (obj != null && obj.ContainsKey("port"))
                    return Convert.ToInt32(obj["port"]);
            }
            catch { }
            return 0;
        }

        private static string FindNodeExecutable()
        {
            var candidates = new List<string>();
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(';'))
            {
                string trimmed = (dir ?? "").Trim();
                if (!string.IsNullOrEmpty(trimmed))
                    candidates.Add(System.IO.Path.Combine(trimmed, "node.exe"));
            }
            candidates.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe"));
            candidates.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "nodejs", "node.exe"));
            candidates.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "nodejs", "node.exe"));

            foreach (string p in candidates)
            {
                try
                {
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        private static string FindAppModeBrowser()
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var candidates = new[]
            {
                System.IO.Path.Combine(pf86, "Microsoft", "Edge", "Application", "msedge.exe"),
                System.IO.Path.Combine(pf, "Microsoft", "Edge", "Application", "msedge.exe"),
                System.IO.Path.Combine(local, "Microsoft", "Edge", "Application", "msedge.exe"),
                System.IO.Path.Combine(pf, "Google", "Chrome", "Application", "chrome.exe"),
                System.IO.Path.Combine(pf86, "Google", "Chrome", "Application", "chrome.exe"),
                System.IO.Path.Combine(local, "Google", "Chrome", "Application", "chrome.exe")
            };
            foreach (string p in candidates)
            {
                try
                {
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        private void OpenStandaloneSettingsWindow()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    string dataDir = System.IO.Path.Combine(localAppData, "AntigravityPet");
                    Directory.CreateDirectory(dataDir);
                    string infoPath = System.IO.Path.Combine(dataDir, "panel-server.json");

                    int port = ReadStandalonePanelPort(infoPath);
                    if (!PingStandalonePanel(port))
                    {
                        port = PingStandalonePanel(47822) ? 47822 : 0;
                    }

                    if (port == 0)
                    {
                        string serverJs = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "sidecars", "panel", "server.mjs"));
                        string nodeExe = FindNodeExecutable();
                        if (!File.Exists(serverJs) || string.IsNullOrEmpty(nodeExe))
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                ReportTaskState("settings-err", PetState.Blocked, T("找不到设置服务或 Node.js", "Settings server or Node.js not found"), "", false);
                            }));
                            return;
                        }

                        var psiNode = new ProcessStartInfo
                        {
                            FileName = nodeExe,
                            Arguments = "\"" + serverJs + "\" --standalone",
                            WorkingDirectory = System.IO.Path.GetDirectoryName(serverJs),
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            WindowStyle = ProcessWindowStyle.Hidden
                        };
                        Process.Start(psiNode);

                        DateTime deadline = DateTime.UtcNow.AddSeconds(4);
                        while (DateTime.UtcNow < deadline)
                        {
                            Thread.Sleep(150);
                            int candidate = ReadStandalonePanelPort(infoPath);
                            if (candidate > 0 && PingStandalonePanel(candidate))
                            {
                                port = candidate;
                                break;
                            }
                            if (PingStandalonePanel(47822))
                            {
                                port = 47822;
                                break;
                            }
                        }
                    }

                    if (port <= 0)
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            ReportTaskState("settings-err", PetState.Blocked, T("设置窗口服务启动超时", "Settings window timed out"), "", false);
                        }));
                        return;
                    }

                    string url = "http://127.0.0.1:" + port + "/";
                    string browserExe = FindAppModeBrowser();
                    if (!string.IsNullOrEmpty(browserExe))
                    {
                        string profileDir = System.IO.Path.Combine(dataDir, "PanelProfile");
                        Directory.CreateDirectory(profileDir);
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = browserExe,
                            Arguments = "--app=\"" + url + "\" --window-size=460,800 --user-data-dir=\"" + profileDir + "\"",
                            UseShellExecute = false
                        });
                    }
                    else
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = url,
                            UseShellExecute = true
                        });
                    }
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        ReportTaskState("settings-err", PetState.Blocked, T("打开设置窗口失败", "Failed to open settings"), ex.Message, false);
                    }));
                }
            });
        }

        private static readonly string[] AntigravityProcessNames = new[] { "Antigravity", "Antigravity IDE" };

        private static HashSet<int> GetAntigravityProcessIds()
        {
            var pids = new HashSet<int>();
            foreach (string name in AntigravityProcessNames)
            {
                try
                {
                    foreach (var proc in Process.GetProcessesByName(name))
                    {
                        using (proc)
                        {
                            try { pids.Add(proc.Id); } catch { }
                        }
                    }
                }
                catch { }
            }
            return pids;
        }

        private static string FindAntigravityExePath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates = new[]
            {
                System.IO.Path.Combine(localAppData, "Programs", "antigravity", "Antigravity.exe"),
                System.IO.Path.Combine(localAppData, "Programs", "Antigravity IDE", "Antigravity IDE.exe")
            };
            foreach (string p in candidates)
            {
                if (File.Exists(p)) return p;
            }
            return null;
        }

        private static string GenerateHttpToken()
        {
            byte[] buf = new byte[16];
            using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            var sb = new StringBuilder(32);
            for (int i = 0; i < buf.Length; i++)
            {
                sb.Append(buf[i].ToString("x2"));
            }
            return sb.ToString();
        }

        private void WriteHttpBridgeFile()
        {
            try
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".antigravity-pet");
                Directory.CreateDirectory(dir);
                string bridgePath = System.IO.Path.Combine(dir, "http-bridge.json");
                var json = new JavaScriptSerializer();
                File.WriteAllText(bridgePath, json.Serialize(new { port = PORT, token = _httpToken }), new UTF8Encoding(false));
            }
            catch { }
        }

        private void StartHttpServer()
        {
            try
            {
                _httpToken = GenerateHttpToken();
                WriteHttpBridgeFile();

                _listener = new HttpListener();
                _listener.Prefixes.Add("http://127.0.0.1:" + PORT + "/");
                _listener.Start();

                _httpThread = new Thread(() =>
                {
                    while (!_isClosing && _listener != null && _listener.IsListening)
                    {
                        try
                        {
                            var ctx = _listener.GetContext();
                            ThreadPool.QueueUserWorkItem(state => HandleRequest((HttpListenerContext)state), ctx);
                        }
                        catch
                        {
                            if (_isClosing) break;
                        }
                    }
                });
                _httpThread.IsBackground = true;
                _httpThread.Start();
            }
            catch { }
        }

        private void HandleRequest(HttpListenerContext ctx)
        {
            string path = (ctx.Request.Url.AbsolutePath ?? "/").ToLowerInvariant();
            string body = "";
            try
            {
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                {
                    body = reader.ReadToEnd();
                }
            }
            catch { }

            var json = new JavaScriptSerializer();
            int statusCode = 200;
            string responseJson = "{\"ok\":true}";

            try
            {
                Dictionary<string, object> data = string.IsNullOrWhiteSpace(body)
                    ? new Dictionary<string, object>()
                    : (json.Deserialize<Dictionary<string, object>>(body) ?? new Dictionary<string, object>());

                if (path == "/health")
                {
                    object info = null;
                    if (_isClosing || Dispatcher.HasShutdownStarted)
                    {
                        info = new { ok = true, running = false };
                    }
                    else
                    {
                        try
                        {
                            Dispatcher.Invoke(() =>
                            {
                                var hwnd = new WindowInteropHelper(this).Handle;
                                bool win32Topmost = hwnd != IntPtr.Zero && ((GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0);
                                info = new
                                {
                                    ok = true,
                                    running = true,
                                    enabled = _config.Enabled,
                                    state = StateToApiString(_state),
                                    skin = _currentPack != null ? _currentPack.Id : _config.Skin,
                                    displayName = _currentPack != null ? GetLocalizedPackName(_currentPack) : "",
                                    visible = IsVisible,
                                    scale = _config.Scale,
                                    bubbleMode = _config.BubbleMode,
                                    bubbleStyle = IsDetailedStyle() ? "detailed" : "simple",
                                    pinnedConversationId = _config.PinnedConversationId ?? "",
                                    readyTimeoutSec = _config.ReadyTimeoutSec,
                                    snapToAgy = _config.SnapToAgy,
                                    hideOnFullscreen = _config.HideOnFullscreen,
                                    bubbleApproval = _config.BubbleApproval,
                                    accessory = (string.IsNullOrWhiteSpace(_config.Accessory) || _config.Accessory.Equals("auto", StringComparison.OrdinalIgnoreCase)) ? "none" : _config.Accessory,
                                    effectiveAccessory = GetEffectiveAccessoryId(),
                                    accessorySupported = IsAccessorySupportedForCurrentSkin(),
                                    accessoriesStarUnlocked = _config.AccessoriesStarUnlocked,
                                    autoWalk = _config.AutoWalk,
                                    eyeFollow = _config.EyeFollow,
                                    boredomIdle = _config.BoredomIdle,
                                    keyMouseInteract = _config.KeyMouseInteract,
                                    topmost = _config.Topmost,
                                    win32Topmost = win32Topmost,
                                    autoStartOnBoot = _config.AutoStartOnBoot,
                                    checkUpdatesOnStartup = _config.CheckUpdatesOnStartup,
                                    soundAlert = _config.SoundAlert,
                                    language = string.IsNullOrWhiteSpace(_config.Language) ? "auto" : _config.Language,
                                    effectiveLanguage = GetEffectiveLanguage(),
                                    activeTasks = _tasks.Count,
                                    completedTasksCount = _config.CompletedTasksCount,
                                    toolCallsCount = _config.ToolCallsCount,
                                    uptimeMinutes = Math.Max(0, (int)Math.Round((DateTime.Now - _sessionStart).TotalMinutes)),
                                    activeConversationId = _activeConversationId,
                                    lastConversationId = _lastConversationId,
                                    activeTitle = _activeTitle,
                                    recentConversations = _recentConversations.ToArray(),
                                    availablePets = _packs.Values.OrderBy(p => GetLocalizedPackName(p)).Select(p => new { id = p.Id, displayName = GetLocalizedPackName(p), description = GetLocalizedPackDesc(p), version = p.SpriteVersion }).ToArray(),
                                    hwnd = hwnd.ToInt64(),
                                    left = Left,
                                    top = Top
                                };
                            });
                        }
                        catch (System.Threading.Tasks.TaskCanceledException)
                        {
                            info = new { ok = true, running = false };
                        }
                    }
                    responseJson = json.Serialize(info);
                }
                else if (path == "/approval")
                {
                    string reqToken = ctx.Request.Headers["X-Pet-Token"] ?? "";
                    if (string.IsNullOrEmpty(reqToken))
                    {
                        reqToken = GetStr(data, "token", "");
                    }
                    if (!string.IsNullOrEmpty(_httpToken) && !string.Equals(reqToken, _httpToken, StringComparison.Ordinal))
                    {
                        statusCode = 403;
                        responseJson = "{\"ok\":false,\"error\":\"forbidden\"}";
                    }
                    else
                    {
                        string convId = GetStr(data, "conversationId", "default");
                        string toolName = GetStr(data, "toolName", "tool");
                        string summary = GetStr(data, "summary", toolName);
                        int waitSec = 45;
                        int.TryParse(GetStr(data, "timeoutSec", "45"), out waitSec);
                        if (waitSec < 5 || waitSec > 120) waitSec = 45;

                        var req = new PendingApproval
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            ConversationId = convId,
                            ToolName = toolName,
                            Summary = summary
                        };
                        lock (_approvalLock) { _pendingApprovals.Add(req); }

                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (!IsVisible && _config.Enabled) Show();
                            UpdateVisualState();
                            SyncFullscreenAndEdgeState();
                            PlayPetSound("needs_input");
                        }));

                        try
                        {
                            req.WaitHandle.Wait(TimeSpan.FromSeconds(waitSec));
                        }
                        finally
                        {
                            lock (_approvalLock) { _pendingApprovals.Remove(req); }
                            try { req.WaitHandle.Dispose(); } catch { }
                        }
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            UpdateVisualState();
                            SyncFullscreenAndEdgeState();
                        }));
                        responseJson = json.Serialize(new { ok = true, decision = req.Decision });
                    }
                }
                else if (path == "/state")
                {
                    string convId = GetStr(data, "conversationId", "default");
                    string parentConvId = GetStr(data, "parentConversationId", "");
                    string st = GetStr(data, "state", "idle");
                    string msg = GetStr(data, "message", "");
                    string msgEn = GetStr(data, "messageEn", "");
                    string toolPhase = GetStr(data, "toolPhase", "");
                    string title = GetStr(data, "title", "");
                    bool isTool = GetBool(data, "isToolCall", false);
                    bool isBg = GetBool(data, "isBackground", false);
                    bool bgDone = GetBool(data, "backgroundDone", false);
                    bool bgOk = GetBool(data, "backgroundSuccess", true);
                    bool clearByParent = GetBool(data, "clearByParent", false);
                    bool isPersistentDaemon = GetBool(data, "isPersistentDaemon", false);
                    bool isSystemWakeup = GetBool(data, "isSystemWakeup", false);
                    string inputHash = GetStr(data, "inputHash", "");
                    int bgTtlSec = 0;
                    if (data != null && data.ContainsKey("bgTtlSec") && data["bgTtlSec"] != null)
                    {
                        int.TryParse(data["bgTtlSec"].ToString(), out bgTtlSec);
                    }
                    PetState parsed = ParseState(st);
                    if (isBg && parsed == PetState.Running) parsed = PetState.BackgroundRunning;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!IsVisible && _config.Enabled) Show();
                        if (bgDone)
                        {
                            if (clearByParent && !string.IsNullOrWhiteSpace(parentConvId))
                            {
                                var childIds = _tasks.Values
                                    .Where(t => t.State == PetState.BackgroundRunning && string.Equals(t.ParentConversationId, parentConvId, StringComparison.OrdinalIgnoreCase))
                                    .Select(t => t.ConversationId)
                                    .ToList();
                                foreach (var cidItem in childIds)
                                {
                                    _tasks.Remove(cidItem);
                                }
                                if (childIds.Count > 0)
                                {
                                    RecomputeEffectiveState();
                                    UpdateAccessoryVisual();
                                    SyncFullscreenAndEdgeState();
                                }
                                return;
                            }
                            TaskItem oldBg;
                            string bgLabel = title;
                            if (string.IsNullOrWhiteSpace(bgLabel) && _tasks.TryGetValue(convId, out oldBg))
                            {
                                bgLabel = oldBg.Title;
                            }
                            bgLabel = string.IsNullOrWhiteSpace(bgLabel) ? BL("后台任务") : Shorten(bgLabel, 10);
                            ReportTaskState(convId, PetState.Idle, "", title, false, "", "", true, parentConvId);
                            if (bgOk)
                            {
                                ShowHeadOverlay("🌙 " + bgLabel + BL("bg.doneOk"), Color.FromArgb(230, 30, 27, 75), Color.FromRgb(167, 243, 208), 2.6, true);
                            }
                            else
                            {
                                ShowHeadOverlay("⚠ " + bgLabel + BL("bg.doneErr"), Color.FromArgb(235, 69, 10, 10), Color.FromRgb(254, 202, 202), 2.8, true);
                            }
                            if (_state != PetState.Running && _transient == TransientAction.None)
                            {
                                StartTransient(TransientAction.Jump, 4);
                            }
                            return;
                        }
                        ReportTaskState(convId, parsed, msg, title, isTool, msgEn, toolPhase, isBg, parentConvId, isPersistentDaemon, bgTtlSec, isSystemWakeup, inputHash);
                    }));
                }
                else if (path == "/skin")
                {
                    string sk = GetStr(data, "skin", "cyber-fox");
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!IsVisible) Show();
                        SwitchSkin(sk);
                    }));
                }
                else if (path == "/reload")
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        ReloadPetPacks();
                        RebuildContextMenu();
                        RenderCurrentFrame();
                    }));
                }
                else if (path == "/control")
                {
                    string action = GetStr(data, "action", "show").ToLowerInvariant();
                    string val = GetStr(data, "value", "");
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (action == "show") { _config.Enabled = true; SaveConfig(); Show(); if (_config.Topmost) ApplyTopmost(true); StartTransient(TransientAction.Wave, 8); }
                        else if (action == "hide") Hide();
                        else if (action == "toggle") ToggleVisibility();
                        else if (action == "focus" || action == "open")
                        {
                            string cid = !string.IsNullOrWhiteSpace(val) ? val : (!string.IsNullOrWhiteSpace(_activeConversationId) ? _activeConversationId : _lastConversationId);
                            OpenAntigravityConversation(cid, _activeTitle);
                        }
                        else if (action == "walk") { _tasks.Clear(); RecomputeEffectiveState(); StartRandomWalk(); }
                        else if (action == "wave") StartTransient(TransientAction.Wave, 8);
                        else if (action == "jump") StartTransient(TransientAction.Jump, 5);
                        else if (action == "resetpos") { ResetToCorner(true); RebuildContextMenu(); }
                        else if (action == "dockleft")
                        {
                            _dockSide = "left"; _dockPeekOut = false; _dockIgnoreHoverUntil = DateTime.Now.AddMilliseconds(700); _requireHoverExitBeforePeek = true;
                            UpdateVisualState(); Left = GetDockedTargetLeft("left", false); RebuildContextMenu();
                        }
                        else if (action == "dockright")
                        {
                            _dockSide = "right"; _dockPeekOut = false; _dockIgnoreHoverUntil = DateTime.Now.AddMilliseconds(700); _requireHoverExitBeforePeek = true;
                            UpdateVisualState(); Left = GetDockedTargetLeft("right", false); RebuildContextMenu();
                        }
                        else if (action == "undock") { ResetToCorner(true); RebuildContextMenu(); }
                        else if (action == "scale")
                        {
                            double sc;
                            if (double.TryParse(val, out sc)) { ApplyScale(sc, true); RebuildContextMenu(); }
                        }
                        else if (action == "bubblemode")
                        {
                            if (val == "always" || val == "alerts" || val == "off")
                            {
                                _config.BubbleMode = val;
                                UpdateVisualState();
                                SaveConfig();
                                RebuildContextMenu();
                            }
                        }
                        else if (action == "bubblestyle")
                        {
                            if (val == "simple" || val == "detailed")
                            {
                                _config.BubbleStyle = val;
                                if (val == "simple") _bubbleExpanded = false;
                                UpdateVisualState();
                                SaveConfig();
                                RebuildContextMenu();
                            }
                        }
                        else if (action == "pinconversation")
                        {
                            _config.PinnedConversationId = val ?? "";
                            RecomputeEffectiveState();
                            SaveConfig();
                        }
                        else if (action == "readytimeoutsec")
                        {
                            int sec;
                            if (int.TryParse(val, out sec) && sec >= 0 && sec <= 3600)
                            {
                                _config.ReadyTimeoutSec = sec;
                                RecomputeEffectiveState();
                                SaveConfig();
                                RebuildContextMenu();
                            }
                        }
                        else if (action == "testunlock")
                        {
                            string[] order = new string[] { "slot1", "slot2", "slot3", "slot4", "surprise" };
                            string target = (val ?? "").Trim().ToLowerInvariant();
                            if (Array.IndexOf(order, target) < 0)
                            {
                                int curIdx = Array.IndexOf(order, _unlockedBannerAcc ?? "");
                                target = order[(curIdx + 1) % order.Length];
                            }
                            _unlockedBannerAcc = target;
                            _unlockedBannerShownAt = DateTime.Now;
                            if (!IsVisible && _config.Enabled) Show();
                            UpdateVisualState();
                            SyncFullscreenAndEdgeState();
                        }
                        else if (action == "testaccessory")
                        {
                            string[] order = new string[] { "slot1", "slot2", "slot3", "slot4", "surprise", "none" };
                            string req = (val ?? "").Trim().ToLowerInvariant();
                            string target;
                            if (Array.IndexOf(order, req) >= 0)
                            {
                                target = req;
                            }
                            else
                            {
                                string cur = string.IsNullOrEmpty(_debugAccessoryOverride) ? GetEffectiveAccessoryId() : _debugAccessoryOverride;
                                int curIdx = Array.IndexOf(order, cur);
                                target = order[(curIdx + 1) % order.Length];
                            }
                            if (target == "surprise")
                            {
                                EnsureSurpriseCatalogLoaded(false);
                                _config.SurpriseCurrentPair = PickTwoDistinctSurpriseAccessories();
                            }
                            _debugAccessoryOverride = target;
                            if (!IsVisible && _config.Enabled) Show();
                            UpdateAccessoryVisual();
                            UpdateVisualState();
                            SyncFullscreenAndEdgeState();
                        }
                        else if (action == "reloadsurprise")
                        {
                            EnsureSurpriseCatalogLoaded(true);
                            UpdateAccessoryVisual();
                        }
                        else if (action == "rerollsurprise")
                        {
                            EnsureSurpriseCatalogLoaded(false);
                            if (!string.IsNullOrWhiteSpace(val))
                            {
                                _config.SurpriseCurrentPair = val.Split(',').Select(s => s.Trim()).Where(s => !string.IsNullOrEmpty(s)).Take(2).ToList();
                            }
                            else
                            {
                                _config.SurpriseCurrentPair = PickTwoDistinctSurpriseAccessories();
                                _config.SurpriseCountdown = _surpriseRng.Next(1, 6);
                            }
                            SaveConfig();
                            UpdateAccessoryVisual();
                        }
                        else if (action == "starunlock")
                        {
                            _config.AccessoriesStarUnlocked = true;
                            SaveConfig();
                            if (IsAccessorySupportedForCurrentSkin())
                            {
                                UpdateAccessoryVisual();
                                _unlockedBannerAcc = "surprise";
                                _unlockedBannerShownAt = DateTime.Now;
                                if (!IsVisible && _config.Enabled) Show();
                            }
                            UpdateVisualState();
                            SyncFullscreenAndEdgeState();
                            RebuildContextMenu();
                        }
                        else if (action == "autowalk")
                        {
                            _config.AutoWalk = ParseBoolStr(val, !_config.AutoWalk);
                            if (!_config.AutoWalk) CancelWalk();
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "eyefollow")
                        {
                            _config.EyeFollow = ParseBoolStr(val, !_config.EyeFollow);
                            SyncEyeFollowListener();
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "boredomidle")
                        {
                            _config.BoredomIdle = ParseBoolStr(val, !_config.BoredomIdle);
                            if (!_config.BoredomIdle) InterruptBoredom(false);
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "keymouseinteract")
                        {
                            _config.KeyMouseInteract = ParseBoolStr(val, !_config.KeyMouseInteract);
                            SyncKeyMouseListeners();
            SyncEyeFollowListener();
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "topmost")
                        {
                            ApplyTopmost(ParseBoolStr(val, !_config.Topmost));
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "autostartonboot")
                        {
                            _config.AutoStartOnBoot = ParseBoolStr(val, !_config.AutoStartOnBoot);
                            SyncAutoStartRegistry(_config.AutoStartOnBoot);
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "checkupdatesonstartup")
                        {
                            _config.CheckUpdatesOnStartup = ParseBoolStr(val, !_config.CheckUpdatesOnStartup);
                            SaveConfig();
                        }
                        else if (action == "soundalert")
                        {
                            _config.SoundAlert = ParseBoolStr(val, !_config.SoundAlert);
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "snaptoagy")
                        {
                            _config.SnapToAgy = ParseBoolStr(val, !_config.SnapToAgy);
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "autoswitchbymodel")
                        {
                            _config.AutoSwitchByModel = ParseBoolStr(val, !_config.AutoSwitchByModel);
                            if (!_config.AutoSwitchByModel) HideCompanion();
                            SaveConfig();
                        }
                        else if (action == "effort")
                        {
                            string ev = (val ?? "").Trim().ToLowerInvariant();
                            if (ev == "low" || ev == "medium" || ev == "high" || ev == "max") ApplyEffortLevel(ev);
                        }
                        else if (action == "companion")
                        {
                            string cv = (val ?? "").Trim().ToLowerInvariant();
                            if (cv == "puppy" || cv == "kitten") ShowCompanion("starry-puppy");
                            else if (cv == "none") HideCompanion();
                        }
                        else if (action == "hideonfullscreen")
                        {
                            _config.HideOnFullscreen = ParseBoolStr(val, !_config.HideOnFullscreen);
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "bubbleapproval")
                        {
                            _config.BubbleApproval = ParseBoolStr(val, !_config.BubbleApproval);
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "accessory")
                        {
                            string reqAcc = string.IsNullOrWhiteSpace(val) ? "none" : val.Trim().ToLowerInvariant();
                            if (reqAcc == "auto" || (reqAcc != "none" && GetAccessoryUnlockMilestone(reqAcc) <= 0)) reqAcc = "none";
                            if (IsAccessorySupportedForCurrentSkin() && IsAccessoryUnlocked(reqAcc, _config.CompletedTasksCount, _config.AccessoriesStarUnlocked))
                            {
                                _debugAccessoryOverride = null;
                                _config.Accessory = reqAcc;
                                UpdateAccessoryVisual();
                                SaveConfig();
                                RebuildContextMenu();
                            }
                        }
                        else if (action == "quickdispatch")
                        {
                            ShowQuickDispatchWindow();
                        }
                        else if (action == "language")
                        {
                            string lval = (val ?? "auto").Trim().ToLowerInvariant();
                            string norm = NormalizeLocaleCode(lval);
                            if (lval == "auto" || !string.IsNullOrEmpty(norm))
                            {
                                _config.Language = lval == "auto" ? "auto" : norm;
                                if (_btnAllowText != null) _btnAllowText.Text = T("✓ 允许", "✓ Allow");
                                if (_btnDenyText != null) _btnDenyText.Text = T("✕ 拒绝", "✕ Deny");
                                if (_bubbleBorder != null) _bubbleBorder.ToolTip = T("点击打开对应 Antigravity 对话", "Click to open active Antigravity chat");
                                UpdateVisualState();
                                SaveConfig();
                                RebuildContextMenu();
                            }
                        }
                        else if (action == "agylocale")
                        {
                            _config.AgyDetectedLocale = val ?? "";
                            UpdateVisualState();
                            SaveConfig();
                            RebuildContextMenu();
                        }
                        else if (action == "updateconfig")
                        {
                            ApplyConfigMap(data);
                        }
                        else if (action == "checkupdate") { CheckGitHubReleaseAsync(); }
                        else if (action == "mockupdate")
                        {
                            _availableUpdateVersion = string.IsNullOrWhiteSpace(val) ? "9.9.9" : val.Trim().TrimStart('v', 'V');
                            _availableUpdateUrl = "https://github.com/Wlaeg/antigravity-pet/releases/latest";
                            _availableUpdateZipUrl = "";
                            _updatePromptShownAt = DateTime.Now;
                            UpdateVisualState();
                            SyncFullscreenAndEdgeState();
                        }
                        else if (action == "quit")
                        {
                            bool keepEnabled = GetBool(data, "restart", false);
                            if (!keepEnabled) _config.Enabled = false;
                            SaveConfig();
                            Close();
                        }
                    }));
                }
            }
            catch (Exception ex)
            {
                statusCode = 500;
                responseJson = json.Serialize(new { ok = false, error = ex.Message });
            }

            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(responseJson);
                ctx.Response.StatusCode = statusCode;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                ctx.Response.OutputStream.Close();
            }
            catch { }
        }

        private void ApplyConfigMap(Dictionary<string, object> data)
        {
            if (data == null) return;
            if (data.ContainsKey("skin") && data["skin"] != null) SwitchSkin(data["skin"].ToString());
            if (data.ContainsKey("scale") && data["scale"] != null)
            {
                double sc;
                if (double.TryParse(data["scale"].ToString(), out sc)) ApplyScale(sc, false);
            }
            if (data.ContainsKey("bubbleMode") && data["bubbleMode"] != null)
            {
                string bm = data["bubbleMode"].ToString();
                if (bm == "always" || bm == "alerts" || bm == "off") _config.BubbleMode = bm;
            }
            if (data.ContainsKey("bubbleStyle") && data["bubbleStyle"] != null)
            {
                string bs = data["bubbleStyle"].ToString().Trim().ToLowerInvariant();
                if (bs == "simple" || bs == "detailed") _config.BubbleStyle = bs;
            }
            if (data.ContainsKey("pinnedConversationId"))
            {
                _config.PinnedConversationId = data["pinnedConversationId"] != null ? data["pinnedConversationId"].ToString() : "";
            }
            if (data.ContainsKey("readyTimeoutSec") && data["readyTimeoutSec"] != null)
            {
                int sec;
                if (int.TryParse(data["readyTimeoutSec"].ToString(), out sec) && sec >= 0 && sec <= 3600) _config.ReadyTimeoutSec = sec;
            }
            if (data.ContainsKey("language") && data["language"] != null)
            {
                string lg = data["language"].ToString().Trim().ToLowerInvariant();
                if (lg == "auto" || lg == "en" || lg == "zh") _config.Language = lg;
            }
            if (data.ContainsKey("autoWalk")) { _config.AutoWalk = GetBool(data, "autoWalk", _config.AutoWalk); if (!_config.AutoWalk) CancelWalk(); }
            if (data.ContainsKey("eyeFollow")) { _config.EyeFollow = GetBool(data, "eyeFollow", _config.EyeFollow); SyncEyeFollowListener(); }
            if (data.ContainsKey("boredomIdle")) { _config.BoredomIdle = GetBool(data, "boredomIdle", _config.BoredomIdle); if (!_config.BoredomIdle) InterruptBoredom(false); }
            if (data.ContainsKey("keyMouseInteract")) { _config.KeyMouseInteract = GetBool(data, "keyMouseInteract", _config.KeyMouseInteract); SyncKeyMouseListeners(); }
            if (data.ContainsKey("topmost")) ApplyTopmost(GetBool(data, "topmost", _config.Topmost));
            if (data.ContainsKey("autoStartOnBoot")) { _config.AutoStartOnBoot = GetBool(data, "autoStartOnBoot", _config.AutoStartOnBoot); SyncAutoStartRegistry(_config.AutoStartOnBoot); }
            if (data.ContainsKey("checkUpdatesOnStartup")) _config.CheckUpdatesOnStartup = GetBool(data, "checkUpdatesOnStartup", _config.CheckUpdatesOnStartup);
            if (data.ContainsKey("soundAlert")) _config.SoundAlert = GetBool(data, "soundAlert", _config.SoundAlert);
            if (data.ContainsKey("snapToAgy")) _config.SnapToAgy = GetBool(data, "snapToAgy", _config.SnapToAgy);
            if (data.ContainsKey("autoSwitchByModel")) _config.AutoSwitchByModel = GetBool(data, "autoSwitchByModel", _config.AutoSwitchByModel);
            if (data.ContainsKey("hideOnFullscreen")) _config.HideOnFullscreen = GetBool(data, "hideOnFullscreen", _config.HideOnFullscreen);
            if (data.ContainsKey("bubbleApproval")) _config.BubbleApproval = GetBool(data, "bubbleApproval", _config.BubbleApproval);
            if (data.ContainsKey("accessoriesStarUnlocked")) { _config.AccessoriesStarUnlocked = GetBool(data, "accessoriesStarUnlocked", _config.AccessoriesStarUnlocked); UpdateAccessoryVisual(); }
            if (data.ContainsKey("accessory") && data["accessory"] != null)
            {
                string reqAcc = data["accessory"].ToString().Trim().ToLowerInvariant();
                if (reqAcc == "auto" || (reqAcc != "none" && GetAccessoryUnlockMilestone(reqAcc) <= 0)) reqAcc = "none";
                if (IsAccessorySupportedForCurrentSkin() && IsAccessoryUnlocked(reqAcc, _config.CompletedTasksCount, _config.AccessoriesStarUnlocked))
                {
                    _debugAccessoryOverride = null;
                    _config.Accessory = reqAcc;
                    UpdateAccessoryVisual();
                }
            }

            UpdateVisualState();
            SaveConfig();
            RebuildContextMenu();
        }

        private void ShowQuickDispatchWindow()
        {
            var dlg = new Window
            {
                Width = 310,
                Height = 112,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                Left = Math.Max(SystemParameters.VirtualScreenLeft, Left + Width * 0.5 - 155),
                Top = Math.Max(SystemParameters.VirtualScreenTop, Top - 118)
            };

            var root = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(248, 15, 23, 42)),
                BorderBrush = new SolidColorBrush(_currentPack != null ? _currentPack.ThemeColor : Color.FromRgb(56, 189, 248)),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(10, 8, 10, 8),
                Effect = new DropShadowEffect { BlurRadius = 0, ShadowDepth = 3, Direction = 315, Color = Colors.Black, Opacity = 0.85 }
            };

            var panel = new StackPanel { Orientation = Orientation.Vertical };
            var head = new TextBlock
            {
                Text = T("⚡ 快捷派活给 Antigravity", "⚡ Quick Dispatch to Antigravity"),
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
                Margin = new Thickness(0, 0, 0, 6)
            };
            panel.Children.Add(head);

            var box = new TextBox
            {
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 12,
                FontFamily = new FontFamily("Consolas, Microsoft YaHei UI")
            };
            panel.Children.Add(box);

            var skillsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            string[] skills = { "/plan", "/code-review", "/compact", "/goal" };
            foreach (string sk in skills)
            {
                string captured = sk;
                var chip = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(0, 0, 5, 0),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock { Text = captured, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), FontSize = 10, FontFamily = new FontFamily("Consolas") }
                };
                chip.MouseLeftButtonUp += (s, e) => { SendDispatchToPanel(captured); dlg.Close(); };
                skillsRow.Children.Add(chip);
            }
            panel.Children.Add(skillsRow);
            root.Child = panel;
            dlg.Content = root;

            box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(box.Text))
                {
                    SendDispatchToPanel(box.Text.Trim());
                    dlg.Close();
                }
                else if (e.Key == Key.Escape)
                {
                    dlg.Close();
                }
            };
            dlg.Deactivated += (s, e) => { try { dlg.Close(); } catch { } };
            dlg.Show();
            box.Focus();
        }

        private string GetLocalPluginVersion()
        {
            try
            {
                string manifestPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "plugin.json"));
                if (File.Exists(manifestPath))
                {
                    var json = new JavaScriptSerializer();
                    var dict = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(manifestPath, Encoding.UTF8));
                    string v = GetStr(dict, "version", "");
                    if (!string.IsNullOrWhiteSpace(v)) return v.Trim().TrimStart('v', 'V');
                }
            }
            catch { }
            return "4.0.1";
        }

        private static int CompareSemVer(string a, string b)
        {
            string[] pa = (a ?? "0.0.0").TrimStart('v', 'V').Split('.');
            string[] pb = (b ?? "0.0.0").TrimStart('v', 'V').Split('.');
            int len = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < len; i++)
            {
                int va = 0, vb = 0;
                if (i < pa.Length) int.TryParse(new string(pa[i].TakeWhile(char.IsDigit).ToArray()), out va);
                if (i < pb.Length) int.TryParse(new string(pb[i].TakeWhile(char.IsDigit).ToArray()), out vb);
                if (va != vb) return va.CompareTo(vb);
            }
            return 0;
        }

        private void CheckGitHubReleaseAsync()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Thread.Sleep(1500);
                    if (_isClosing) return;
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                    string localVer = GetLocalPluginVersion();
                    var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/Wlaeg/antigravity-pet/releases/latest");
                    req.Method = "GET";
                    req.UserAgent = "AntigravityPet/" + localVer;
                    req.Accept = "application/vnd.github+json";
                    req.Timeout = 5000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var st = resp.GetResponseStream())
                    using (var rd = new StreamReader(st, Encoding.UTF8))
                    {
                        string raw = rd.ReadToEnd();
                        var json = new JavaScriptSerializer();
                        var data = json.Deserialize<Dictionary<string, object>>(raw);
                        string tag = GetStr(data, "tag_name", "").Trim().TrimStart('v', 'V');
                        string htmlUrl = GetStr(data, "html_url", "https://github.com/Wlaeg/antigravity-pet/releases/latest");
                        string zipUrl = GetStr(data, "zipball_url", "");
                        if (data != null && data.ContainsKey("assets") && data["assets"] is System.Collections.IEnumerable)
                        {
                            string fallbackZip = "";
                            foreach (object obj in (System.Collections.IEnumerable)data["assets"])
                            {
                                var asset = obj as Dictionary<string, object>;
                                string aname = GetStr(asset, "name", "");
                                string dl = GetStr(asset, "browser_download_url", "");
                                if (!string.IsNullOrEmpty(dl) && aname.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                {
                                    string lower = aname.ToLowerInvariant();
                                    if (!lower.Contains("macos") && !lower.Contains("darwin"))
                                    {
                                        zipUrl = dl;
                                        break;
                                    }
                                    if (string.IsNullOrEmpty(fallbackZip)) fallbackZip = dl;
                                }
                            }
                            if (string.IsNullOrEmpty(zipUrl) && !string.IsNullOrEmpty(fallbackZip)) zipUrl = fallbackZip;
                        }
                        if (!string.IsNullOrEmpty(tag) && CompareSemVer(tag, localVer) > 0)
                        {
                            Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (_isClosing) return;
                                _availableUpdateVersion = tag;
                                _availableUpdateUrl = htmlUrl;
                                _availableUpdateZipUrl = zipUrl;
                                _updatePromptShownAt = DateTime.Now;
                                if (!IsVisible && _config.Enabled) Show();
                                UpdateVisualState();
                                SyncFullscreenAndEdgeState();
                            }));
                        }
                    }
                }
                catch { }
            });
        }

        private void PerformSelfUpdateAsync(string ver, string zipUrl)
        {
            if (_isUpdatingSelf) return;
            _isUpdatingSelf = true;
            _selfUpdateStatusMsg = T("正在下载更新 v" + ver + "...", "Downloading v" + ver + "...");
            UpdateVisualState();

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string tmpRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "agypet-upd-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(tmpRoot);
                    string targetZipUrl = !string.IsNullOrWhiteSpace(zipUrl)
                        ? zipUrl
                        : ("https://github.com/Wlaeg/antigravity-pet/releases/download/v" + ver + "/antigravity-pet-v" + ver + ".zip");
                    string zipFile = System.IO.Path.Combine(tmpRoot, "update.zip");
                    string extractDir = System.IO.Path.Combine(tmpRoot, "extracted");

                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                    var req = (HttpWebRequest)WebRequest.Create(targetZipUrl);
                    req.Method = "GET";
                    req.UserAgent = "AntigravityPet/" + GetLocalPluginVersion();
                    req.AllowAutoRedirect = true;
                    req.Timeout = 30000;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var st = resp.GetResponseStream())
                    using (var fs = File.Create(zipFile))
                    {
                        st.CopyTo(fs);
                    }

                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _selfUpdateStatusMsg = T("正在安装 v" + ver + " 并重启...", "Installing v" + ver + "...");
                        UpdateVisualState();
                    }));

                    using (var expandProc = Process.Start(new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"Expand-Archive -LiteralPath '" + zipFile.Replace("'", "''") + "' -DestinationPath '" + extractDir.Replace("'", "''") + "' -Force\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }))
                    {
                        if (expandProc == null) throw new Exception("Failed to start Expand-Archive");
                        if (!expandProc.WaitForExit(20000))
                        {
                            try { expandProc.Kill(); } catch { }
                            throw new Exception("Expand-Archive timed out");
                        }
                        if (expandProc.ExitCode != 0) throw new Exception("Expand-Archive failed");
                    }

                    string srcDir = extractDir;
                    if (!File.Exists(System.IO.Path.Combine(srcDir, "plugin.json")))
                    {
                        string[] subDirs = Directory.GetDirectories(extractDir);
                        foreach (string sd in subDirs)
                        {
                            if (File.Exists(System.IO.Path.Combine(sd, "plugin.json")))
                            {
                                srcDir = sd;
                                break;
                            }
                        }
                    }
                    if (!File.Exists(System.IO.Path.Combine(srcDir, "plugin.json")))
                    {
                        throw new Exception("Invalid package: missing plugin.json");
                    }

                    string pluginDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
                    string applyScript = System.IO.Path.Combine(tmpRoot, "apply.ps1");
                    int currentPid = Process.GetCurrentProcess().Id;
                    string psContent =
                        "$ErrorActionPreference='SilentlyContinue'\r\n" +
                        "for($i=0;$i -lt 40;$i++){ if(-not (Get-Process -Id " + currentPid + " -ErrorAction SilentlyContinue)){ break }; Start-Sleep -Milliseconds 100 }\r\n" +
                        "Stop-Process -Name 'AntigravityPet' -Force -ErrorAction SilentlyContinue\r\n" +
                        "Start-Sleep -Milliseconds 250\r\n" +
                        "robocopy '" + srcDir.Replace("'", "''") + "' '" + pluginDir.Replace("'", "''") + "' /E /XD node_modules .git /NFL /NDL /NJH /NJS | Out-Null\r\n" +
                        "$exe = Join-Path '" + pluginDir.Replace("'", "''") + "' 'app\\AntigravityPet.exe'\r\n" +
                        "if(-not (Test-Path $exe)){ powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path '" + pluginDir.Replace("'", "''") + "' 'build.ps1') }\r\n" +
                        "schtasks /Run /TN 'AntigravityPetLauncher' 2>$null | Out-Null\r\n" +
                        "if($LASTEXITCODE -ne 0 -and (Test-Path $exe)){ Start-Process -FilePath $exe }\r\n" +
                        "Remove-Item -LiteralPath '" + tmpRoot.Replace("'", "''") + "' -Recurse -Force -ErrorAction SilentlyContinue\r\n";
                    File.WriteAllText(applyScript, psContent, new UTF8Encoding(false));

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + applyScript + "\"",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });

                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _config.Enabled = true;
                        SaveConfig();
                        Close();
                    }));
                }
                catch
                {
                    try { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); } catch { }
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _isUpdatingSelf = false;
                        _selfUpdateStatusMsg = "";
                        UpdateVisualState();
                        ReportTaskState("update-err", PetState.Blocked, T("自动更新失败，请检查网络", "Update failed, check network"), "", false);
                    }));
                }
            });
        }

        private void SendDispatchToPanel(string message, bool newConversation = false)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            string cid = newConversation ? "" : (!string.IsNullOrWhiteSpace(_activeConversationId) ? _activeConversationId : _lastConversationId);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string bridgePath = System.IO.Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".antigravity-pet", "panel-bridge.json");
                    if (!File.Exists(bridgePath))
                    {
                        Dispatcher.BeginInvoke(new Action(() => OpenAntigravityConversation(cid, _activeTitle)));
                        return;
                    }
                    var json = new JavaScriptSerializer();
                    var bridge = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(bridgePath, Encoding.UTF8));
                    int port = 0;
                    if (bridge != null && bridge.ContainsKey("port")) int.TryParse(bridge["port"].ToString(), out port);
                    string token = GetStr(bridge, "token", "");
                    if (port <= 0) return;

                    var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/api/dispatch");
                    req.Method = "POST";
                    req.ContentType = "application/json; charset=utf-8";
                    req.Timeout = 4000;
                    byte[] body = Encoding.UTF8.GetBytes(json.Serialize(new { token = token, conversationId = cid, message = message, newConversation = newConversation }));
                    req.ContentLength = body.Length;
                    using (var st = req.GetRequestStream()) st.Write(body, 0, body.Length);
                    using (var resp = req.GetResponse()) { }
                }
                catch { }
            });
        }

        private static string GetStr(Dictionary<string, object> dict, string key, string fallback)
        {
            if (dict != null && dict.ContainsKey(key) && dict[key] != null)
                return dict[key].ToString();
            return fallback;
        }

        private static bool GetBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            if (dict != null && dict.ContainsKey(key) && dict[key] != null)
                return ParseBoolStr(dict[key].ToString(), fallback);
            return fallback;
        }

        private static bool ParseBoolStr(string s, bool fallback)
        {
            if (string.IsNullOrWhiteSpace(s)) return fallback;
            bool b;
            if (bool.TryParse(s, out b)) return b;
            if (s == "1") return true;
            if (s == "0") return false;
            return fallback;
        }

        private static PetState ParseState(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "running": return PetState.Running;
                case "background_running":
                case "backgroundrunning":
                case "background": return PetState.BackgroundRunning;
                case "needs_input":
                case "needsinput":
                case "waiting": return PetState.NeedsInput;
                case "ready":
                case "review": return PetState.Ready;
                case "blocked":
                case "failed":
                case "error": return PetState.Blocked;
                default: return PetState.Idle;
            }
        }

        private static string StateToApiString(PetState st)
        {
            switch (st)
            {
                case PetState.Running: return "running";
                case PetState.BackgroundRunning: return "background_running";
                case PetState.NeedsInput: return "needs_input";
                case PetState.Ready: return "ready";
                case PetState.Blocked: return "blocked";
                default: return "idle";
            }
        }

        private string StateToFriendlyLabel(PetState st)
        {
            switch (st)
            {
                case PetState.Running: return L("state.running");
                case PetState.BackgroundRunning: return L("state.backgroundRunning");
                case PetState.NeedsInput: return L("state.needsInput");
                case PetState.Ready: return L("state.ready");
                case PetState.Blocked: return L("state.blocked");
                default: return L("state.idle");
            }
        }

        private PetConfig LoadConfig()
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    var cfg = _json.Deserialize<PetConfig>(File.ReadAllText(_configPath, Encoding.UTF8));
                    if (cfg != null)
                    {
                        if (string.IsNullOrWhiteSpace(cfg.BubbleMode)) cfg.BubbleMode = "always";
                        if (string.IsNullOrWhiteSpace(cfg.Language)) cfg.Language = "auto";
                        if (cfg.Scale <= 0 || double.IsNaN(cfg.Scale) || double.IsInfinity(cfg.Scale)) cfg.Scale = 1.0;
                        if (double.IsNaN(cfg.Left) || double.IsInfinity(cfg.Left)) cfg.Left = -1;
                        if (double.IsNaN(cfg.Top) || double.IsInfinity(cfg.Top)) cfg.Top = -1;
                        return cfg;
                    }
                }
            }
            catch { }
            return new PetConfig();
        }

        private void SaveConfig()
        {
            try
            {
                if (!double.IsNaN(Left) && !double.IsInfinity(Left)) _config.Left = Left;
                else if (double.IsNaN(_config.Left) || double.IsInfinity(_config.Left)) _config.Left = -1;

                if (!double.IsNaN(Top) && !double.IsInfinity(Top)) _config.Top = Top;
                else if (double.IsNaN(_config.Top) || double.IsInfinity(_config.Top)) _config.Top = -1;

                if (_currentPack != null) _config.Skin = _currentPack.Id;
                File.WriteAllText(_configPath, _json.Serialize(_config), new UTF8Encoding(false));
            }
            catch { }
        }

        private static void EnablePerMonitorDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4 (Windows 10 1703+)
                if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return;
            }
            catch { }
            try
            {
                // PROCESS_PER_MONITOR_DPI_AWARE = 2 (Windows 8.1+)
                if (SetProcessDpiAwareness(2) == 0) return;
            }
            catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            EnablePerMonitorDpiAwareness();
            bool createdNew;
            using (var mutex = new Mutex(true, "AntigravityPetSingleInstanceMutex", out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + PORT + "/control");
                        req.Method = "POST";
                        req.Timeout = 500;
                        byte[] data = Encoding.UTF8.GetBytes("{\"action\":\"show\"}");
                        req.ContentType = "application/json";
                        req.ContentLength = data.Length;
                        using (var stream = req.GetRequestStream()) stream.Write(data, 0, data.Length);
                        using (req.GetResponse()) { }
                    }
                    catch { }
                    return;
                }

                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                var win = new PetWindow();
                app.MainWindow = win;
                win.Show();
                app.Run();
            }
        }
    }
}
