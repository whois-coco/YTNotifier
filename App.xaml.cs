using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using YTNotifier.Constants;
using YTNotifier.Models;
using YTNotifier.Services;
using YTNotifier.Views;

namespace YTNotifier;

public partial class App : System.Windows.Application
{
    private static Mutex? _mutex;
    private MainWindow? _mainWindow;
    private TrayIconService? _trayIconService;
    private UptimeTracker? _uptimeTracker;

    // 起動処理で順番に作るサービス。起動の途中で終了した場合、まだ作られていないものは null のまま
    private SettingsService? _settingsService;
    private LoggerService? _loggerService;
    private NotifiedRecordService? _notifiedRecordService;
    private NotificationHistoryService? _notificationHistoryService;
    private PluginBridge? _pluginBridge;
    private MonitorService? _monitorService;

    /// <summary>設定サービス・ログサービスの作成に失敗したときの起動エラーの見出し</summary>
    private const string ServiceCreationFailedContext = "起動の準備に失敗しました";

    /// <summary>多重起動の判定に使う札名（値を変えると多重起動の判定が変わるため変えない）</summary>
    private const string SingleInstanceMutexName = "YTNotifier_SingleInstance";

    /// <summary>多重起動時の案内文</summary>
    private const string DuplicateInstanceMessage = "YTNotifier はすでに起動しています。\nタスクトレイを確認してください。";

    /// <summary>多重起動時の案内の見出し</summary>
    private const string DuplicateInstanceCaption = "多重起動";

    /// <summary>起動エラーの見出し</summary>
    private const string FatalErrorCaption = "起動エラー";

    /// <summary>エラー表示の見出し</summary>
    private const string ErrorCaption = "エラー";

    /// <summary>エラー記録ファイルに残す種別名：拾われなかった非同期処理の例外</summary>
    private const string UnobservedTaskErrorKind = "非同期エラー";

    /// <summary>エラー記録ファイルに残す種別名：メインウィンドウの初期化の失敗（内部例外まで含めた詳細）</summary>
    private const string WindowInitDetailErrorKind = "ウィンドウ初期化エラー(詳細)";

    /// <summary>エラー記録ファイルに残す種別名：UIスレッドで拾われなかった例外</summary>
    private const string DispatcherUnhandledErrorKind = "UIスレッドエラー";

    /// <summary>エラー記録ファイルに残す種別名：アプリ全体で拾われなかった致命的な例外</summary>
    private const string FatalUnhandledErrorKind = "致命的エラー";

    /// <summary>致命的な例外の中身が取れないときに記録する文字</summary>
    private const string UnknownExceptionDetail = "不明";

    /// <summary>テーマの適用に失敗したときの起動エラーの見出し</summary>
    private const string ThemeApplyFailedContext = "テーマの適用に失敗しました";

    /// <summary>設定ファイルの読み込みに失敗したときの起動エラーの見出し</summary>
    private const string SettingsLoadFailedContext = "設定ファイルの読み込みに失敗しました";

    /// <summary>メインウィンドウの初期化に失敗したときの起動エラーの見出し</summary>
    private const string WindowInitFailedContext = "ウィンドウの初期化に失敗しました";

    /// <summary>例外とその内部例外の詳細を並べるときの区切り線</summary>
    private const string ExceptionChainSeparatorLine = "---";

    /// <summary>エラー表示の文の形（{0}=種別名、{1}=例外の型名、{2}=例外のメッセージ、{3}=ログの保存先フォルダ）</summary>
    private const string ErrorDialogMessageFormat = "{0}:\n{1}: {2}\n\nログ: {3}";

    private bool _isDuplicateInstance = false;
    private bool _errorShown = false;
    private readonly HashSet<string> _shownErrorKeys = new();

    /// <summary>表示済みエラーの識別子（種別・例外の型名・メッセージ）を連結する区切り文字</summary>
    private const string ErrorKeySeparator = "|";

    private int _flushed = 0;

    /// <summary>設定の読み込み（自動復元を含む）が最後まで終わったか。終わっていなければ終了時に設定類を保存しない</summary>
    private bool _isSettingsLoaded = false;

    /// <summary>エラー記録ファイルに残す種別名：終了時の設定保存の失敗</summary>
    private const string ExitFlushFailedKind = "終了時の保存に失敗";

    /// <summary>エラー記録ファイルに残す種別名：終了時の自動バックアップの失敗</summary>
    private const string ExitAutoBackupFailedKind = "終了時の自動バックアップに失敗";

    /// <summary>エラー記録ファイルに残す種別名：終了時の動作ログ保存の失敗</summary>
    private const string ExitLogSaveFailedKind = "終了時のログ保存に失敗";

    /// <summary>エラー記録ファイルに残す種別名：終了時の詳細ログ（trace DB）の終了処理の失敗</summary>
    private const string ExitDebugDbCloseFailedKind = "終了時の詳細ログの終了処理に失敗";

    protected override void OnStartup(StartupEventArgs eventArgs)
    {
        // ===== 多重起動防止 =====
        if (!TryAcquireSingleInstance()) return;

        // 設定サービスとログサービスを作って登録する（以降の処理・例外の受け皿から使われるため、受け皿の登録より前に作る）
        if (!TryCreateSettingsAndLoggerServices()) return;

        RegisterUnhandledExceptionHandlers();

        // 前回の自己更新で残った退避ファイル（YTNotifier.exe.old 等）を掃除する
        SelfUpdateService.CleanupLeftoverBackup();

        // トースト通知用 AppID 設定（WPFで ToastContentBuilder.Show() を使うために必要）
        Microsoft.Toolkit.Uwp.Notifications.ToastNotificationManagerCompat.History.Clear();

        base.OnStartup(eventArgs);

        if (!TryLoadSettingsAndCleanupLeftovers(_settingsService)) return;

        try { ApplyTheme(_settingsService.Settings.Theme, _settingsService.Settings.AccentColorOverride); }
        catch (Exception ex) { ShowFatalError(ThemeApplyFailedContext, ex); Shutdown(); return; }

        StartLoggingAndPluginServices(_settingsService, _loggerService);

        CreateMonitorServiceAndTrayIcon(_settingsService, _notifiedRecordService, _notificationHistoryService);

        // APIキー未設定の初回起動時はセットアップウィンドウを先に表示
        if (string.IsNullOrEmpty(_settingsService.Settings.ApiKey))
        {
            var setup = new ApiKeySetupWindow(_settingsService);
            setup.ShowDialog();
            if (!setup.ApiKeySaved)
            {
                Shutdown();
                return;
            }
        }

        ShowMainWindowOnStartup(_settingsService, _monitorService, _loggerService, _pluginBridge);
    }

    /// <summary>
    /// 多重起動を防ぐ。すでに起動している場合は案内を表示して終了処理（Shutdown）を呼び、false を返す
    /// </summary>
    private bool TryAcquireSingleInstance()
    {
        _mutex = new Mutex(true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            _isDuplicateInstance = true;
            System.Windows.MessageBox.Show(
                DuplicateInstanceMessage,
                DuplicateInstanceCaption, MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return false;
        }
        return true;
    }

    /// <summary>
    /// 設定サービスとログサービスを作って登録する。失敗した場合は起動エラーを表示して終了処理（Shutdown）を呼び、false を返す
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_settingsService), nameof(_loggerService))]
    private bool TryCreateSettingsAndLoggerServices()
    {
        try
        {
            _settingsService = new SettingsService(SettingsFileStore.DefaultAppDataDir, TimeProvider.System);
            SettingsService.RegisterInstance(_settingsService);
            _loggerService = new LoggerService(_settingsService, TimeProvider.System);
            LoggerService.RegisterInstance(_loggerService);
        }
        catch (Exception ex) { ShowFatalError(ServiceCreationFailedContext, ex); Shutdown(); return false; }
        return true;
    }

    /// <summary>未処理例外の受け皿と、プロセス終了時の処理を登録する</summary>
    private void RegisterUnhandledExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>
    /// 設定を読み込み（必要なら自動復元）、通知記録サービス・新着履歴サービスを作って登録し、旧バージョンの残りファイル等を掃除する。
    /// 失敗した場合は起動エラーを表示して終了処理（Shutdown）を呼び、false を返す
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(_notifiedRecordService), nameof(_notificationHistoryService))]
    private bool TryLoadSettingsAndCleanupLeftovers(SettingsService settingsService)
    {
        try
        {
            // 起動前にデータ破損・消失を検知して自動復元（ユーザー意識不要）
            // TryAutoRestore が成功した場合、ImportBackup 内で Load() を呼ぶため二重呼び出し不要
            var restoreReason = settingsService.Backup.TryAutoRestore();
            if (restoreReason == null)
                settingsService.Load();
            else
                AppLogger.Log(LogMsg.AutoRestored, null, restoreReason);

            // 設定の読み込みが最後まで終わった。これ以降に終了した場合は、終了時に設定類を保存してよい
            _isSettingsLoaded = true;

            // 通知記録サービスを作って登録し、通知済み記録を読み込む（期限切れ行の整理も同時に行う）
            _notifiedRecordService = new NotifiedRecordService(settingsService, TimeProvider.System);
            NotifiedRecordService.RegisterInstance(_notifiedRecordService);
            _notifiedRecordService.Load();

            // 新着履歴サービスを作って登録し、新着履歴を読み込む（ファイルがない・壊れている場合は空で始まる）
            _notificationHistoryService = new NotificationHistoryService(settingsService, TimeProvider.System);
            NotificationHistoryService.RegisterInstance(_notificationHistoryService);
            _notificationHistoryService.Load();

            // 現行は画像をメモリキャッシュのみで扱う。旧バージョンが %APPDATA% に残した画像ディスクキャッシュを掃除する
            ImageCacheService.CleanupLegacyDiskCache(settingsService.AppDataDir);

            // 通知用の一時画像は表示後に削除するが、失敗や終了前の未削除で残ることがある。起動時にまとめて掃除する
            NotificationService.CleanupTempImages();

            // 現行は要約結果を保存しない。旧バージョンが残した要約結果キャッシュファイルを掃除する
            GeminiSummaryService.CleanupLegacySummaryCache(settingsService.AppDataDir);
        }
        catch (Exception ex) { ShowFatalError(SettingsLoadFailedContext, ex); Shutdown(); return false; }
        return true;
    }

    /// <summary>動作ログの日付切り替え監視・起動時間の記録・プラグイン連携をこの順に開始する</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_pluginBridge))]
    private void StartLoggingAndPluginServices(SettingsService settingsService, LoggerService loggerService)
    {
        // 動作ログの日付切り替え（0時）監視を開始する
        loggerService.StartDayRollWatch();

        // 起動時間の記録を開始する
        _uptimeTracker = new UptimeTracker(settingsService);
        _uptimeTracker.Start();

        // プラグイン連携を作って登録し、プラグインが置かれている場合、別プロセス（PluginHost.exe）を起動して受け入れる
        _pluginBridge = new PluginBridge(settingsService);
        PluginBridge.RegisterInstance(_pluginBridge);
        _pluginBridge.Start();
    }

    /// <summary>監視サービスを作って新着履歴へつないでから登録し、続けてシステムトレイアイコンを初期化する</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_monitorService))]
    private void CreateMonitorServiceAndTrayIcon(SettingsService settingsService, NotifiedRecordService notifiedRecordService, NotificationHistoryService notificationHistoryService)
    {
        // 監視サービスを作り、通知クリックの受け付けを始めてから登録する（受け付けの開始はトレイアイコンを作る直前より早めない）
        var youtubeApiClient = new YouTubeApiClient(settingsService);
        _monitorService = new MonitorService(youtubeApiClient, settingsService, notifiedRecordService, new NotificationSender(settingsService), TimeProvider.System);

        // 動画を通知したら新着履歴へ追加する
        _monitorService.VideoNotified += notificationHistoryService.Add;
        _monitorService.StartToastActivation();
        MonitorService.RegisterInstance(_monitorService);

        // システムトレイアイコン初期化
        _trayIconService = new TrayIconService(ShowMainWindow, ExitApp, _monitorService);
        _trayIconService.Initialize();
    }

    /// <summary>
    /// メインウィンドウを起動処理で作った部品を渡して作り、表示する。
    /// 失敗した場合は内部例外まで記録し、起動エラーを表示して終了処理（Shutdown）を呼ぶ
    /// </summary>
    private void ShowMainWindowOnStartup(SettingsService settingsService, MonitorService monitorService, LoggerService loggerService, PluginBridge pluginBridge)
    {
        try
        {
            _mainWindow = new MainWindow(settingsService, monitorService, loggerService, pluginBridge);
            _mainWindow.Show();
        }
        catch (Exception ex)
        {
            // 内部例外も含めて全てログに記録
            LogError(WindowInitDetailErrorKind, BuildExceptionChainDetail(ex));
            ShowFatalError(WindowInitFailedContext, ex);
            Shutdown();
        }
    }

    /// <summary>例外とその内部例外を順にたどり、型名・メッセージ・スタックトレースを区切り線付きで連結した文字列を作る</summary>
    private static string BuildExceptionChainDetail(Exception exception)
    {
        var sb = new System.Text.StringBuilder();
        var currentException = exception;
        while (currentException != null)
        {
            sb.AppendLine($"[{currentException.GetType().FullName}] {currentException.Message}");
            sb.AppendLine(currentException.StackTrace);
            sb.AppendLine(ExceptionChainSeparatorLine);
            currentException = currentException.InnerException;
        }
        return sb.ToString();
    }

    // ===== System.Windows.Forms.NotifyIcon 初期化 =====

    // ===== 公開メソッド =====

    public void ShowMainWindow()
    {
        if (_mainWindow == null) return;
        Dispatcher.Invoke(() =>
        {
            _mainWindow.Show();
            _mainWindow.WindowState = System.Windows.WindowState.Normal;
            _mainWindow.Activate();
            _mainWindow.Focus();
        });
    }

    private const string ThemePackPrefix = "pack://application:,,,/Themes/";
    private const string ThemeFileSuffix = ".xaml";

    private static string ThemeFileBaseName(AppTheme theme) => theme switch
    {
        AppTheme.Dark => "DarkTheme",
        AppTheme.Blue => "BlueTheme",
        AppTheme.Gray => "GrayTheme",
        AppTheme.Pink => "PinkTheme",
        AppTheme.MatteBlack => "MatteBlackTheme",
        AppTheme.Green   => "GreenTheme",
        AppTheme.Purple  => "PurpleTheme",
        AppTheme.Amber   => "AmberTheme",
        AppTheme.Teal    => "TealTheme",
        AppTheme.Plum    => "PlumTheme",
        AppTheme.Wine    => "WineTheme",
        _             => "LightTheme",
    };

    private static readonly string[] AllThemeFileBaseNames =
        { "LightTheme", "DarkTheme", "BlueTheme", "GrayTheme", "PinkTheme", "MatteBlackTheme",
          "GreenTheme", "PurpleTheme", "AmberTheme", "TealTheme", "PlumTheme", "WineTheme" };

    public static void ApplyTheme(AppTheme theme, string? accentColorOverride)
    {
        var uri = new Uri(ThemePackPrefix + ThemeFileBaseName(theme) + ThemeFileSuffix, UriKind.Absolute);

        // Self-Contained 発行時も確実にリソースを読み込む
        var dict = new ResourceDictionary();
        dict.Source = uri;

        // 既存のテーマを削除
        var toRemove = Current.Resources.MergedDictionaries
            .Where(d => d.Source != null &&
                AllThemeFileBaseNames.Any(n => d.Source.OriginalString.Contains(n)))
            .ToList();
        foreach (var oldThemeDictionary in toRemove)
            Current.Resources.MergedDictionaries.Remove(oldThemeDictionary);

        // 先頭に挿入（CommonStyles より前に配置して確実に上書き）
        Current.Resources.MergedDictionaries.Insert(0, dict);

        // 差し色（アクセント色）オーバーレイをテーマ辞書の上から再適用
        ApplyAccentOverride(accentColorOverride);

        // トレイメニュー配色を追従
        (Current as App)?._trayIconService?.RefreshTheme();
    }

    // ===== 差し色（アクセント色）オーバーレイ =====

    // 上書き対象の色キー名
    private const string AccentPrimaryColorKey       = "PrimaryColor";
    private const string AccentPrimaryDarkColorKey   = "PrimaryDarkColor";
    private const string AccentPrimaryLightColorKey  = "PrimaryLightColor";
    private const string AccentAccentColorKey        = "AccentColor";
    private const string AccentAccentLightColorKey   = "AccentLightColor";
    private const string AccentSidebarActiveColorKey = "SidebarActiveColor";
    private const string AccentTextOnColorColorKey   = "TextOnColorColor";

    // 対応ブラシキー名
    private const string AccentPrimaryBrushKey       = "PrimaryBrush";
    private const string AccentPrimaryDarkBrushKey   = "PrimaryDarkBrush";
    private const string AccentPrimaryLightBrushKey  = "PrimaryLightBrush";
    private const string AccentAccentBrushKey        = "AccentBrush";
    private const string AccentAccentLightBrushKey   = "AccentLightBrush";
    private const string AccentSidebarActiveBrushKey = "SidebarActiveBrush";
    private const string AccentTextOnColorBrushKey   = "TextOnColorBrush";

    // 現テーマ面色キー名
    private const string AccentSurfaceColorKey = "SurfaceColor";

    // 派生パラメータ
    private const double AccentDarkScale                  = 0.82;  // 濃い色は各チャンネルにこれを乗算
    private const double AccentLightMixRatio              = 0.18;  // 淡色は面色と選択色をこの比で補間
    private const double AccentTextDarkLuminanceThreshold = 0.60;  // 相対輝度がこれ以上なら暗文字

    private static readonly System.Windows.Media.Color AccentDarkTextColor  =
        System.Windows.Media.Color.FromRgb(0x1A, 0x1A, 0x1A);
    private static readonly System.Windows.Media.Color AccentLightTextColor =
        System.Windows.Media.Color.FromRgb(0xFF, 0xFF, 0xFF);

    private static ResourceDictionary? _accentOverlay;

    /// <summary>差し色オーバーレイ辞書を差し替える。hex が null/空・解釈不能ならテーマ既定へ戻す。</summary>
    public static void ApplyAccentOverride(string? hex)
    {
        if (_accentOverlay != null)
        {
            Current.Resources.MergedDictionaries.Remove(_accentOverlay);
            _accentOverlay = null;
        }

        if (!TryParseHex(hex, out var accent)) return;

        var primaryDark = Scale(accent, AccentDarkScale);
        var textOnColor = RelativeLuminance(accent) >= AccentTextDarkLuminanceThreshold
            ? AccentDarkTextColor
            : AccentLightTextColor;

        var dict = new ResourceDictionary();

        void Put(string colorKey, string brushKey, System.Windows.Media.Color value)
        {
            dict[colorKey] = value;
            dict[brushKey] = new System.Windows.Media.SolidColorBrush(value);
        }

        Put(AccentPrimaryColorKey,       AccentPrimaryBrushKey,       accent);
        Put(AccentAccentColorKey,        AccentAccentBrushKey,        accent);
        Put(AccentSidebarActiveColorKey, AccentSidebarActiveBrushKey, accent);
        Put(AccentPrimaryDarkColorKey,   AccentPrimaryDarkBrushKey,   primaryDark);
        Put(AccentTextOnColorColorKey,   AccentTextOnColorBrushKey,   textOnColor);

        if (Current.TryFindResource(AccentSurfaceColorKey) is System.Windows.Media.Color surface)
        {
            var accentLight = Mix(surface, accent, AccentLightMixRatio);
            Put(AccentPrimaryLightColorKey, AccentPrimaryLightBrushKey, accentLight);
            Put(AccentAccentLightColorKey,  AccentAccentLightBrushKey,  accentLight);
        }

        _accentOverlay = dict;
        // MergedDictionaries は「後から追加した辞書が優先」。テーマ辞書の同名キーを上書きするため末尾に追加する
        Current.Resources.MergedDictionaries.Add(dict);
    }

    /// <summary>"#RRGGBB" / "RRGGBB"（前後空白許容）を不透明色として解釈する。</summary>
    private static bool TryParseHex(string? text, out System.Windows.Media.Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var body = text.Trim();
        if (body.StartsWith("#")) body = body[1..];
        if (body.Length != 6) return false;

        const System.Globalization.NumberStyles hexStyle = System.Globalization.NumberStyles.HexNumber;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        if (!byte.TryParse(body.AsSpan(0, 2), hexStyle, culture, out var red)) return false;
        if (!byte.TryParse(body.AsSpan(2, 2), hexStyle, culture, out var green)) return false;
        if (!byte.TryParse(body.AsSpan(4, 2), hexStyle, culture, out var blue)) return false;

        color = System.Windows.Media.Color.FromRgb(red, green, blue);
        return true;
    }

    /// <summary>各チャンネルに係数を乗算し 0–255 でクランプした不透明色を返す。</summary>
    private static System.Windows.Media.Color Scale(System.Windows.Media.Color sourceColor, double scaleFactor)
    {
        static byte ScaleChannel(byte channel, double factor)
        {
            var scaled = Math.Round(channel * factor);
            if (scaled < 0)   scaled = 0;
            if (scaled > 255) scaled = 255;
            return (byte)scaled;
        }
        return System.Windows.Media.Color.FromRgb(
            ScaleChannel(sourceColor.R, scaleFactor), ScaleChannel(sourceColor.G, scaleFactor), ScaleChannel(sourceColor.B, scaleFactor));
    }

    /// <summary>sRGB 単純線形補間（a 側 1-t）で不透明色を返す。</summary>
    private static System.Windows.Media.Color Mix(System.Windows.Media.Color fromColor, System.Windows.Media.Color toColor, double mixRatio)
    {
        static byte MixChannel(byte from, byte to, double ratio)
            => (byte)Math.Round(from * (1 - ratio) + to * ratio);
        return System.Windows.Media.Color.FromRgb(
            MixChannel(fromColor.R, toColor.R, mixRatio), MixChannel(fromColor.G, toColor.G, mixRatio), MixChannel(fromColor.B, toColor.B, mixRatio));
    }

    /// <summary>相対輝度 (0.299R + 0.587G + 0.114B) / 255 を返す。</summary>
    private static double RelativeLuminance(System.Windows.Media.Color color)
        => (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;

    private void ExitApp()
    {
        _monitorService?.Stop();
        _trayIconService?.Dispose();
        Shutdown();
    }

    // ===== エラーハンドラ =====

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        LogAndShow(DispatcherUnhandledErrorKind, eventArgs.Exception);
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs eventArgs)
    {
        LogError(FatalUnhandledErrorKind,
            (eventArgs.ExceptionObject as Exception)?.ToString() ?? eventArgs.ExceptionObject?.ToString() ?? UnknownExceptionDetail);
        FlushAndBackup();
    }

    private void OnProcessExit(object? sender, EventArgs eventArgs)
    {
        if (_isDuplicateInstance) return;
        FlushAndBackup();
    }

    private void FlushAndBackup()
    {
        if (Interlocked.Exchange(ref _flushed, 1) != 0) return;
        // 終了処理中はログの仕組み自体が使えない可能性があるため、LoggerService を経由せず直接記録する
        // 起動の途中で終了した場合に備え、まだ作られていないサービスは飛ばす
        // 設定の読み込みが終わる前に終了した場合、保存すると読み込み前の空の内容でファイルと自動バックアップを上書きしてしまうため、設定類の保存と自動バックアップは飛ばす
        if (_isSettingsLoaded)
        {
            try { _settingsService?.FlushAll(); }
            catch (Exception ex) { CrashLogWriter.WriteLine(ExitFlushFailedKind, ex.Message); }
            try { _settingsService?.Backup.SaveAutoBackupIfDirty(); }
            catch (Exception ex) { CrashLogWriter.WriteLine(ExitAutoBackupFailedKind, ex.Message); }
        }
        try { _loggerService?.SaveUnsavedTodayLogOnExit(); }
        catch (Exception ex) { CrashLogWriter.WriteLine(ExitLogSaveFailedKind, ex.Message); }
        try { _loggerService?.CloseDebugDb(); }
        catch (Exception ex) { CrashLogWriter.WriteLine(ExitDebugDbCloseFailedKind, ex.Message); }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs eventArgs)
    {
        eventArgs.SetObserved();
        LogError(UnobservedTaskErrorKind, eventArgs.Exception.ToString());
    }

    private void ShowFatalError(string context, Exception ex)
    {
        LogError(context, ex.ToString());
        System.Windows.MessageBox.Show($"{context}\n\n{ex.GetType().Name}: {ex.Message}",
            FatalErrorCaption, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private void LogAndShow(string kind, Exception ex)
    {
        LogError(kind, ex.ToString());
        var errorKey = string.Join(ErrorKeySeparator, kind, ex.GetType().Name, ex.Message);
        if (_shownErrorKeys.Contains(errorKey)) return;
        if (_errorShown) return;
        _shownErrorKeys.Add(errorKey);
        _errorShown = true;
        try
        {
            System.Windows.MessageBox.Show(
                string.Format(ErrorDialogMessageFormat, kind, ex.GetType().Name, ex.Message, GetLogDir()),
                ErrorCaption, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { _errorShown = false; }
    }

    private static void LogError(string kind, string detail)
    {
        CrashLogWriter.WriteDetail(kind, detail);
    }

    private static string GetLogDir() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        AppConstants.AppName, AppConstants.DirLogs);

    /// <summary>常駐リソースの停止・保存・解放を行う。通常終了（OnExit）と自己更新時の差し替え直前の両方から呼ばれる。まだ作られていないサービスは飛ばす。</summary>
    internal void PrepareForSelfReplace()
    {
        _monitorService?.Stop();
        _pluginBridge?.Stop();
        _uptimeTracker?.Dispose();
        FlushAndBackup();
        _trayIconService?.Dispose();
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
    }

    protected override void OnExit(ExitEventArgs eventArgs)
    {
        if (_isDuplicateInstance)
        {
            _mutex?.Dispose();
            base.OnExit(eventArgs);
            return;
        }
        PrepareForSelfReplace();
        base.OnExit(eventArgs);
    }
}
