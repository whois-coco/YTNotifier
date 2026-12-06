using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Toolkit.Uwp.Notifications;
using YTNotifier.Constants;
using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// トースト通知・サウンド再生を一元管理するサービス
/// </summary>
public static class NotificationService
{
    private const string BaseUrl     = "https://www.youtube.com";

    /// <summary>トースト通知用画像の一時保存先ディレクトリ名（%TEMP% 配下）</summary>
    private const string DirToastTempImages = "YTNotifier_ToastImages";

    /// <summary>トースト通知用サムネイル一時ファイルの拡張子</summary>
    private const string ToastThumbnailTempExtension = ".jpg";

    /// <summary>トースト通知用アイコン一時ファイルの拡張子</summary>
    private const string ToastIconTempExtension = ".png";

    /// <summary>トースト通知のクリック処理で使うチャンネルIDの引数名（表示済みトーストとの互換のため値を変えない）</summary>
    private const string ToastArgChannelId = "channelId";

    /// <summary>トースト通知用一時画像ファイルの削除待機時間（ミリ秒）。通知プラットフォームの画像読込猶予</summary>
    private const int ToastTempImageCleanupDelayMs = 10000;

    /// <summary>トースト通知用画像ダウンロードのタイムアウト（秒）</summary>
    private const int ToastImageDownloadTimeoutSeconds = 5;

    private static string ToFileUri(string path) => "file:///" + path.Replace("\\", "/");

    private static readonly string ExeDir =
        Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    // ===== トースト通知画像の一時ダウンロード =====
    // 画像はディスクに永続保存しない方針だが、パッケージ化されていないアプリでは
    // トースト通知が https:// のリモート画像を読み込めないため、表示直前だけ一時フォルダへ書き出す
    private static readonly System.Net.Http.HttpClient _toastImageHttp =
        new() { Timeout = TimeSpan.FromSeconds(ToastImageDownloadTimeoutSeconds) };

    private static readonly string ToastTempImageDir =
        Path.Combine(Path.GetTempPath(), DirToastTempImages);

    private static async Task<string?> DownloadToTempFileAsync(string url, string extension)
    {
        try
        {
            Directory.CreateDirectory(ToastTempImageDir);
            var bytes = await _toastImageHttp.GetByteArrayAsync(url).ConfigureAwait(false);
            var path  = Path.Combine(ToastTempImageDir, $"{Guid.NewGuid():N}{extension}");
            await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);
            return path;
        }
        catch { return null; }
    }

    private static void ScheduleTempFileCleanup(string path)
    {
        _ = Task.Delay(ToastTempImageCleanupDelayMs).ContinueWith(_ =>
        {
            try { File.Delete(path); } catch { }
        });
    }

    /// <summary>
    /// 一時画像フォルダの中身をすべて削除する。起動時に1回呼び、削除失敗や終了前の未削除で残った画像を回収する。
    /// 起動時点では表示途中の通知がないため、日時では絞り込まない。失敗は握り潰して続行する。
    /// </summary>
    public static void CleanupTempImages()
    {
        try
        {
            if (!Directory.Exists(ToastTempImageDir)) return;

            foreach (var path in Directory.EnumerateFiles(ToastTempImageDir))
            {
                try { File.Delete(path); }
                catch { }
            }
        }
        catch { }
    }

    /// <summary>埋め込みリソースの app.png を一時フォルダへ書き出し、そのパスを返す。失敗時は null。</summary>
    private static string? ExtractEmbeddedAppIconToTempFile()
    {
        try
        {
            var uri = new Uri(AppConstants.AppIconPngPackUri);
            var resourceStreamInfo = System.Windows.Application.GetResourceStream(uri);
            if (resourceStreamInfo == null) return null;

            using var resourceStream = resourceStreamInfo.Stream;
            Directory.CreateDirectory(ToastTempImageDir);
            var path = Path.Combine(ToastTempImageDir, $"{Guid.NewGuid():N}{ToastIconTempExtension}");
            using (var fs = File.Create(path))
                resourceStream.CopyTo(fs);

            ScheduleTempFileCleanup(path);
            return path;
        }
        catch { return null; }
    }

    // ===== タスクバー点滅 =====
    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }
    private const uint FLASHW_TRAY    = 2;
    private const uint FLASHW_TIMERNOFG = 12;

    /// <summary>タスクバーの点滅回数</summary>
    private const uint FlashTaskbarCount = 3;

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FLASHWINFO pfwi);

    /// <summary>メイン画面のタスクバーボタンを点滅させる。画面スレッドで呼ぶ（YTNotifier の通知ウィンドウ側からも使う）</summary>
    internal static void FlashTaskbar()
    {
        var win = System.Windows.Application.Current?.MainWindow;
        if (win == null) return;
        var hwnd = new WindowInteropHelper(win).Handle;
        if (hwnd == IntPtr.Zero) return;
        var info = new FLASHWINFO
        {
            cbSize    = (uint)Marshal.SizeOf<FLASHWINFO>(),
            hwnd      = hwnd,
            dwFlags   = FLASHW_TRAY | FLASHW_TIMERNOFG,
            uCount    = FlashTaskbarCount,
            dwTimeout = 0
        };
        FlashWindowEx(ref info);
    }

    // ============================================================
    // トースト通知クリック処理の登録
    // ============================================================

    /// <summary>トーストクリック時の動画オープン処理（View 側が起動時に設定する）</summary>
    public static Func<ChannelInfo, string?, Task>? OpenVideoFromToast { get; set; }

    /// <summary>トースト通知クリックハンドラを登録する（起動時に1回呼ぶ）</summary>
    public static void RegisterToastActivation(SettingsService settingsService, Action onChannelRead)
    {
        ToastNotificationManagerCompat.OnActivated += activatedArgs => OnToastActivated(activatedArgs, settingsService, onChannelRead);
    }

    private static void OnToastActivated(ToastNotificationActivatedEventArgsCompat eventArgs, SettingsService settingsService, Action onChannelRead)
    {
        var args = ToastArguments.Parse(eventArgs.Argument);
        if (!args.TryGetValue(ToastArgChannelId, out var channelId) || string.IsNullOrEmpty(channelId))
            return;

        System.Windows.Application.Current?.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                var ch = settingsService.Channels.GetChannelsSnapshot()
                    .FirstOrDefault(c => c.ChannelId == channelId);
                if (ch == null) return;

                if (ch.HasUnread)
                {
                    ch.HasUnread = false;
                    settingsService.Channels.UpdateChannelSilent(ch);
                    onChannelRead();
                }

                args.TryGetValue("videoId", out var toastVideoId);
                var toastUrl = !string.IsNullOrEmpty(toastVideoId)
                    ? YouTubeConstants.WatchUrlBase + toastVideoId
                    : null;
                if (OpenVideoFromToast != null)
                    await OpenVideoFromToast(ch, toastUrl);
            }
            catch (Exception ex) { AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message); }
        });
    }

    // ============================================================
    // トースト通知
    // ============================================================

    /// <summary>動画新着通知を表示する</summary>
    public static async Task ShowVideoNotificationAsync(
        SettingsService settingsService,
        string channelName, string videoTitle, string kindLabel, string videoUrl,
        string channelId = "", VideoKind kind = VideoKind.Video,
        string? channelThumbnailUrl = null, string? videoThumbnailUrl = null)
    {
        var tempFiles = new List<string>();
        try
        {
            var settings = settingsService.Settings;

            // ToastArguments は = を区切り文字に使うため URL をそのまま渡すと ?v= で解析が壊れる。
            // videoId のみ渡し、クリック時に URL を再構築する。
            var videoId = videoUrl.StartsWith(YouTubeConstants.WatchUrlBase)
                ? videoUrl.Substring(YouTubeConstants.WatchUrlBase.Length)
                : string.Empty;

            var builder = new ToastContentBuilder()
                .AddArgument("videoId", videoId)
                .AddArgument(ToastArgChannelId, channelId);

            if (settings.ToastStyle == ToastStyle.Thumbnail)
            {
                // ─── サムネイル通知 ──────────────────────────────────────
                // パッケージ化されていないアプリはリモート画像を直接読み込めないため、
                // 表示直前だけ一時フォルダへダウンロードし、表示後に削除する
                if (!string.IsNullOrEmpty(videoThumbnailUrl))
                {
                    var heroPath = await DownloadToTempFileAsync(videoThumbnailUrl, ToastThumbnailTempExtension).ConfigureAwait(false);
                    if (heroPath != null)
                    {
                        tempFiles.Add(heroPath);
                        try { builder.AddHeroImage(new Uri(ToFileUri(heroPath))); }
                        catch { }
                    }
                }
                await AddChannelIconAsync(builder, channelThumbnailUrl, tempFiles).ConfigureAwait(false);
                builder.AddAttributionText(channelName);
                builder.AddText(kindLabel);
                builder.AddText(videoTitle);
            }
            else
            {
                // ─── デフォルト通知 ──────────────────────────────────────
                await AddChannelIconAsync(builder, channelThumbnailUrl, tempFiles).ConfigureAwait(false);
                builder.AddText(string.Format(AppConstants.NotificationHeaderFormat, channelName, kindLabel));
                builder.AddText(videoTitle);
            }

            builder.AddAudio(null, silent: true);
            builder.Show();

            settingsService.UsageStats.AddNotificationCount();

            if (settings.NotificationSound)
                PlaySound(settingsService, kind);

            if (settings.FlashTaskbar)
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(FlashTaskbar);

            AppLogger.Log(LogMsg.NotificationSent, channelName, videoTitle);
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
        }
        finally
        {
            foreach (var path in tempFiles)
                ScheduleTempFileCleanup(path);
        }
    }

    /// <summary>チャンネルアイコンを一時フォルダへ取得し、通知の丸いアイコンとして設定する。取得・設定の失敗は無視する</summary>
    private static async Task AddChannelIconAsync(ToastContentBuilder builder, string? channelThumbnailUrl, List<string> tempFiles)
    {
        if (string.IsNullOrEmpty(channelThumbnailUrl)) return;

        var iconPath = await DownloadToTempFileAsync(channelThumbnailUrl, ToastIconTempExtension).ConfigureAwait(false);
        if (iconPath == null) return;

        tempFiles.Add(iconPath);
        try
        {
            builder.AddAppLogoOverride(
                new Uri(ToFileUri(iconPath)),
                ToastGenericAppLogoCrop.Circle);
        }
        catch { }
    }

    /// <summary>APIクォータ超過通知を表示する（ミュート状態に関わらず表示）</summary>
    public static void ShowQuotaExceededNotification(DateTime resumeAt)
    {
        try
        {
            var resumeStr = resumeAt.ToString(AppConstants.QuotaExceededResumeTimeFormat);
            new ToastContentBuilder()
                .AddArgument("url", BaseUrl)
                .AddText(AppConstants.QuotaExceededNotificationTitle)
                .AddText(string.Format(AppConstants.QuotaExceededNotificationBodyFormat, resumeStr))
                .AddAudio(null, silent: true)
                .Show();
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
        }
    }

    /// <summary>チャンネル復旧（BAN解除）通知を表示する（テキストのみ・無音）</summary>
    public static void ShowChannelRecoveredNotification(string channelName, string channelId)
    {
        try
        {
            new ToastContentBuilder()
                .AddArgument(ToastArgChannelId, channelId)
                .AddText(channelName)
                .AddText(AppConstants.ChannelRecoveredNotificationMessage)
                .AddAudio(null, silent: true)
                .Show();
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifyFailed, null, ex.Message);
        }
    }

    /// <summary>テスト通知を表示する（通知スタイルに従う）</summary>
    public static void ShowTestNotification(SettingsService settingsService)
    {
        var settings  = settingsService.Settings;
        var iconPath  = ExtractEmbeddedAppIconToTempFile();
        try
        {
            if (settings.ShowDesktopNotification)
            {
                var builder  = new ToastContentBuilder()
                    .AddArgument("url", BaseUrl);

                if (settings.ToastStyle == ToastStyle.Thumbnail)
                {
                    if (iconPath != null)
                    {
                        try { builder.AddHeroImage(new Uri(ToFileUri(iconPath))); }
                        catch { }
                        builder.AddAppLogoOverride(
                            new Uri(ToFileUri(iconPath)),
                            ToastGenericAppLogoCrop.Circle);
                    }
                    builder.AddAttributionText(AppConstants.AppName);
                    builder.AddText(string.Format(AppConstants.NotificationKindTagFormat, AppConstants.TestNotificationKindLabel));
                    builder.AddText(AppConstants.TestNotificationBodyText);
                }
                else
                {
                    if (iconPath != null)
                        builder.AddAppLogoOverride(
                            new Uri(ToFileUri(iconPath)),
                            ToastGenericAppLogoCrop.Circle);
                    builder.AddText(string.Format(AppConstants.NotificationHeaderFormat, AppConstants.AppName, AppConstants.TestNotificationKindLabel));
                    builder.AddText(AppConstants.TestNotificationBodyText);
                }

                builder.AddAudio(null, silent: true);
                builder.Show();
            }

            if (settings.NotificationSound)
                PlayTestSound(settingsService);

            AppLogger.Log(LogMsg.TestNotifySent);
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.TestNotifyFailedNS, null, ex.Message);
        }
    }

    // ============================================================
    // サウンド再生
    // ============================================================

    /// <summary>テスト用サウンドファイル名（PlayTestSound 内で複数回参照するためローカル定数化）</summary>
    private const string TestSoundFileName = "test.wav";

    /// <summary>
    /// Sounds フォルダ配下のサブフォルダ名一覧（通知音セット候補）を取得する。
    /// Sounds フォルダが存在しない場合は空リストを返す。
    /// </summary>
    public static List<string> GetAvailableSoundSets()
    {
        try
        {
            var soundsDir = Path.Combine(ExeDir, AppConstants.DirSounds);
            if (!Directory.Exists(soundsDir))
                return new List<string>();

            return Directory.GetDirectories(soundsDir)
                .Select(Path.GetFileName)
                .Where(name => !string.IsNullOrEmpty(name))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .Select(name => name!)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    /// <summary>
    /// 動画種別に応じた通知音を再生する
    /// Sounds\video.wav / short.wav / live.wav → なければ notify.wav → Asterisk
    /// </summary>
    public static void PlaySound(SettingsService settingsService, VideoKind kind = VideoKind.Video)
    {
        try
        {
            var soundsDir = Path.Combine(ExeDir, AppConstants.DirSounds);
            var kindFile  = kind switch
            {
                VideoKind.Short    => "short.wav",
                VideoKind.Live     => "live.wav",
                VideoKind.Premiere => "premiere.wav",
                _                  => "video.wav"
            };

            var soundSet = settingsService.Settings.NotificationSoundSet;
            if (!string.IsNullOrEmpty(soundSet))
            {
                var setPath = Path.Combine(soundsDir, soundSet, kindFile);
                if (File.Exists(setPath))
                {
                    using var setPlayer = new System.Media.SoundPlayer(setPath);
                    setPlayer.Play();
                    return;
                }
            }

            var customPath = Path.Combine(soundsDir, kindFile);
            if (File.Exists(customPath))
            {
                using var player = new System.Media.SoundPlayer(customPath);
                player.Play();
                return;
            }

            var sysMedia = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "Media", "notify.wav");
            if (File.Exists(sysMedia))
            {
                using var player = new System.Media.SoundPlayer(sysMedia);
                player.Play();
            }
            else
            {
                System.Media.SystemSounds.Asterisk.Play();
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifySoundFailed, null, ex.Message);
        }
    }

    /// <summary>
    /// テスト用サウンドを再生する
    /// Sounds\test.wav があれば優先、なければ PlaySound(settingsService) にフォールバック
    /// </summary>
    public static void PlayTestSound(SettingsService settingsService)
    {
        try
        {
            var soundsDir = Path.Combine(ExeDir, AppConstants.DirSounds);
            var soundSet  = settingsService.Settings.NotificationSoundSet;
            if (!string.IsNullOrEmpty(soundSet))
            {
                var setTestPath = Path.Combine(soundsDir, soundSet, TestSoundFileName);
                if (File.Exists(setTestPath))
                {
                    using var player = new System.Media.SoundPlayer(setTestPath);
                    player.Play();
                    return;
                }
            }

            var testPath = Path.Combine(soundsDir, TestSoundFileName);
            if (File.Exists(testPath))
            {
                using var player = new System.Media.SoundPlayer(testPath);
                player.Play();
                return;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotifySoundFailed, null, ex.Message);
        }
        PlaySound(settingsService);
    }
}
