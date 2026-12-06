using System.IO;
using Newtonsoft.Json;
using YTNotifier.Models;

namespace YTNotifier.Services;

/// <summary>
/// 通知した動画を新着履歴として残し、未確認の件数と確認済みへの切り替えを受け持つ。
/// 記録先は conf\notification_history.json（新しい順・最大 MaxEntryCount 件）。
/// 表示用の記録で失われても実害が小さいため、バックアップ・インポートの対象外とする。
/// 確認済みの履歴は、新着履歴の一覧を閉じたときに取り除かれる。
/// </summary>
public class NotificationHistoryService
{
    /// <summary>記録ファイル名（conf 直下）</summary>
    private const string FileNotificationHistory = "notification_history.json";

    /// <summary>上書き時に使う一時ファイルの拡張子</summary>
    private const string TempFileExtension = ".tmp";

    /// <summary>保持する件数。見返す用途には十分で、ファイルが肥大しない量。超えた分は古い順に捨てる</summary>
    internal const int MaxEntryCount = 50;

    /// <summary>登録前に使われたときの例外の文言</summary>
    private const string NotRegisteredMessage = "新着履歴サービスは起動処理で登録される前に使われました";

    /// <summary>2回目の登録をしようとしたときの例外の文言</summary>
    private const string AlreadyRegisteredMessage = "新着履歴サービスはすでに登録されています";

    private static NotificationHistoryService? _instance;

    /// <summary>アプリ全体で使う新着履歴サービス。起動処理で登録される</summary>
    public static NotificationHistoryService Instance
        => _instance ?? throw new InvalidOperationException(NotRegisteredMessage);

    /// <summary>起動処理から1回だけ呼び、アプリ全体で使う新着履歴サービスを登録する</summary>
    internal static void RegisterInstance(NotificationHistoryService instance)
    {
        if (_instance != null) throw new InvalidOperationException(AlreadyRegisteredMessage);
        _instance = instance;
    }

    private readonly SettingsService _settingsService;
    private readonly string _historyPath;

    /// <summary>現在時刻の取得元。アプリ本体は実際の時刻（TimeProvider.System）、テストでは固定した時計を渡す</summary>
    private readonly TimeProvider _timeProvider;

    // メモリ上の新着履歴（先頭ほど新しい）と、追加・保存の直列化用ロック（並列チャンネルチェックから同時に呼ばれる）
    private readonly List<NotificationHistoryEntry> _entries = new();
    private readonly object _historyLock = new();

    /// <summary>内容が変わったとき（追加・全件確認済み・確認済みの消去）に呼び出し元のスレッドで発火する。画面の更新は受け側で画面スレッドへ回す</summary>
    public event Action? HistoryChanged;

    internal NotificationHistoryService(SettingsService settingsService, TimeProvider timeProvider)
    {
        _settingsService = settingsService;
        _timeProvider    = timeProvider;
        _historyPath = Path.Combine(_settingsService.ConfDir, FileNotificationHistory);
    }

    /// <summary>
    /// 現在のローカル時刻。ローカル時刻の印（DateTimeKind.Local）を付けて返す
    /// </summary>
    private DateTime LocalNow => DateTime.SpecifyKind(_timeProvider.GetLocalNow().DateTime, DateTimeKind.Local);

    /// <summary>
    /// 起動時に1回だけ呼ぶ。ファイルを読み込んでメモリ上の新着履歴を作る。
    /// ファイルがない場合は空で始め、壊れている場合は警告ログを残して空で始める（例外は外に出さない）
    /// </summary>
    public void Load()
    {
        lock (_historyLock)
        {
            _entries.Clear();

            try
            {
                if (!File.Exists(_historyPath)) return;
                var json = File.ReadAllText(_historyPath, System.Text.Encoding.UTF8);
                var loadedEntries = JsonConvert.DeserializeObject<List<NotificationHistoryEntry>>(json);
                if (loadedEntries == null) return;

                _entries.AddRange(loadedEntries.Where(entry => entry != null).Take(MaxEntryCount));
            }
            catch (Exception ex)
            {
                // 読めない場合は空の状態で開始する（起動は止めない）
                _entries.Clear();
                AppLogger.Log(LogMsg.NotificationHistoryLoadFailed, null, ex.Message);
            }
        }
    }

    /// <summary>
    /// 通知した動画を新着履歴の先頭（新しい側）へ未確認として1件足し、保持件数を超えた分を捨ててすぐに保存する
    /// </summary>
    public void Add(ChannelInfo channel, VideoInfo video)
    {
        var entry = new NotificationHistoryEntry
        {
            VideoId      = video.VideoId,
            ChannelId    = channel.ChannelId,
            ChannelName  = channel.ChannelName,
            Title        = video.Title,
            Kind         = video.Kind,
            KindLabel    = video.KindLabel,
            ThumbnailUrl = video.ThumbnailUrl,
            NotifiedAt   = LocalNow,
            IsConfirmed  = false,
        };

        lock (_historyLock)
        {
            _entries.Insert(0, entry);
            if (_entries.Count > MaxEntryCount)
                _entries.RemoveRange(MaxEntryCount, _entries.Count - MaxEntryCount);
            SaveLocked();
        }

        HistoryChanged?.Invoke();
    }

    /// <summary>新着履歴の写し（新しい順）を返す。返した写しを変更してもサービス側の内容は変わらない</summary>
    public List<NotificationHistoryEntry> GetSnapshot()
    {
        lock (_historyLock)
        {
            return _entries.Select(CopyEntry).ToList();
        }
    }

    /// <summary>未確認の件数を返す</summary>
    public int GetUnconfirmedCount()
    {
        lock (_historyLock)
        {
            return _entries.Count(entry => !entry.IsConfirmed);
        }
    }

    /// <summary>全件を確認済みにして保存する。未確認が1件もなければ何もしない</summary>
    public void MarkAllConfirmed()
    {
        lock (_historyLock)
        {
            var unconfirmedEntries = _entries.Where(entry => !entry.IsConfirmed).ToList();
            if (unconfirmedEntries.Count == 0) return;

            foreach (var unconfirmedEntry in unconfirmedEntries)
                unconfirmedEntry.IsConfirmed = true;
            SaveLocked();
        }

        HistoryChanged?.Invoke();
    }

    /// <summary>
    /// 確認済みの履歴をすべて取り除いて保存し、取り除いた件数を返す。確認済みが1件もなければ何もせず 0 を返す。
    /// 一覧を開く時点で全件を確認済みにしているため、一覧を閉じたときに呼ぶと表示した分だけが消える
    /// </summary>
    public int RemoveConfirmed()
    {
        int removedCount;
        lock (_historyLock)
        {
            removedCount = _entries.RemoveAll(entry => entry.IsConfirmed);
            if (removedCount == 0) return 0;

            SaveLocked();
        }

        HistoryChanged?.Invoke();
        return removedCount;
    }

    private static NotificationHistoryEntry CopyEntry(NotificationHistoryEntry source)
    {
        return new NotificationHistoryEntry
        {
            VideoId      = source.VideoId,
            ChannelId    = source.ChannelId,
            ChannelName  = source.ChannelName,
            Title        = source.Title,
            Kind         = source.Kind,
            KindLabel    = source.KindLabel,
            ThumbnailUrl = source.ThumbnailUrl,
            NotifiedAt   = source.NotifiedAt,
            IsConfirmed  = source.IsConfirmed,
        };
    }

    /// <summary>
    /// メモリ上の新着履歴をファイルへ書き出す。一時ファイルへ書いてから差し替えることで、
    /// 途中でプロセスが終了しても元ファイルが破損しないようにする。
    /// 失敗しても例外は外に出さず、メモリ上の内容は保つ。ロックを保持した状態で呼ぶこと
    /// </summary>
    private void SaveLocked()
    {
        try
        {
            var json     = JsonConvert.SerializeObject(_entries, Formatting.Indented);
            var tempPath = _historyPath + TempFileExtension;
            File.WriteAllText(tempPath, json, System.Text.Encoding.UTF8);
            File.Move(tempPath, _historyPath, overwrite: true);
        }
        catch (Exception ex)
        {
            AppLogger.Log(LogMsg.NotificationHistorySaveFailed, null, ex.Message);
        }
    }
}
