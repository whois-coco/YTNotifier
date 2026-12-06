namespace YTNotifier.Constants;

internal static class AppConstants
{
    public const string AppName          = "YTNotifier";
    public const string AppVersion       = "0.9.7";
    public const string DirLogs          = "logs";
    public const string DirSounds        = "Sounds";
    public const string FileApiKey              = "api_key.dat";
    public const string FileGeminiApiKey        = "gemini_api_key.dat";

    /// <summary>設定ファイル群を置くフォルダ名（アプリデータフォルダ直下）</summary>
    public const string DirConf          = "conf";
    /// <summary>バックアップ関連ファイルを置くフォルダ名（アプリデータフォルダ直下）</summary>
    public const string DirBackup        = "bkup";
    public const string FileConfig             = "config.json";
    public const string FileChannels           = "channels.json";
    public const string FileCategories         = "categories.json";
    public const string FileDormantCategories  = "dormant_categories.json";
    public const string FileState              = "state.json";
    public const string FileRecentUploads      = "recent_uploads.json.gz";
    public const string FileReportHistory      = "report_history.json";
    /// <summary>終了時に自動保存するバックアップのファイル名</summary>
    public const string FileAutoBackup         = "auto_backup.ytbk";

    /// <summary>Gemini 要約に使用するモデル名</summary>
    public const string GeminiModelName = "gemini-3.5-flash-lite";
    public const string BackupFileFilter     = "YTNotifierバックアップ (*.ytbk)|*.ytbk";

    /// <summary>全曜日ビットマスク（bit0=日〜bit6=土）</summary>
    public const int AllDaysMask = 0b1111111;

    /// <summary>曜日指定なし（旧形式の全曜日）。読み込み時に AllDaysMask へ変換するが、計算では念のため全曜日として扱う</summary>
    public const int LegacyAllDaysValue = 0;

    /// <summary>曜日1文字の並び（日〜土）。DayOfWeek の数値（日=0〜土=6）と、曜日ビットマスクのビット位置（bit0=日〜bit6=土）の両方と同じ順</summary>
    public const string WeekdayChars = "日月火水木金土";

    /// <summary>無効化されたコントロールの不透明度</summary>
    public const double DisabledControlOpacity = 0.3;

    /// <summary>種別タブ（動画・Short・ライブ）の数。FocusSlots の要素数とは一致しない（1種別に複数スロットを持てる）</summary>
    public const int KindSlotCount = 3;

    /// <summary>種別スロットの表示ラベル（動画・Short・ライブ）。
    /// 種別タブの並び順</summary>
    public static readonly string[] KindSlotLabels = { "動画", "Short", "ライブ" };

    /// <summary>種別スロットの種別。順序は KindSlotLabels と一致する</summary>
    public static readonly VideoKind[] KindSlotKinds =
        { VideoKind.Video, VideoKind.Short, VideoKind.Live };

    /// <summary>レポートの集計対象日数（履歴の保持期間と、レポート表示の日数の双方で使う）</summary>
    public const int ReportDays = 7;

    /// <summary>1週間の日数</summary>
    public const int DaysPerWeek = 7;

    /// <summary>ログ保存期間の「無制限」（削除しない）を表す値</summary>
    public const int LogRetentionUnlimitedDays = -1;

    /// <summary>時間指定の監視間隔で「30秒」を表す保存値（IntervalMinutes == 0）</summary>
    public const int FocusSlotThirtySecondIntervalMinutes = 0;

    /// <summary>API使用量バーの端のセグメントに付ける角丸</summary>
    public const double QuotaBarCornerRadius = 4;

    /// <summary>チャンネル数表記の単位文字列（タイトルバー表示用）</summary>
    public const string ChannelCountUnitSuffix = "ch";

    /// <summary>ログ引数に使う、設定が有効な状態の表記</summary>
    public const string LogOnText = "ON";

    /// <summary>ログ引数に使う、設定が無効な状態の表記</summary>
    public const string LogOffText = "OFF";

    /// <summary>ログ引数に使う、折り畳んだ状態の表記（カテゴリ・サイドバー）</summary>
    public const string LogCollapsedText = "折り畳み";

    /// <summary>ログ引数に使う、展開した状態の表記（カテゴリ・サイドバー）</summary>
    public const string LogExpandedText = "展開";

    /// <summary>カテゴリに属さないチャンネルのまとまりの名称（見出し行・ログ引数）</summary>
    public const string UncategorizedLabel = "未分類";

    /// <summary>「カテゴリを移動」メニューの、未分類へ移す項目の表記（値は「（未分類）」）</summary>
    public const string UncategorizedMenuLabel = "(" + UncategorizedLabel + ")";

    // ===== 通知の文言（トースト通知と YTNotifier の通知ウィンドウの双方で使う） =====

    /// <summary>埋め込みリソースのアプリアイコン（PNG）の場所</summary>
    public const string AppIconPngPackUri = "pack://application:,,,/Resources/app.png";

    /// <summary>デフォルト通知の見出しの書式（{0}=チャンネル名など {1}=種別）</summary>
    public const string NotificationHeaderFormat = "{0}  [{1}]";

    /// <summary>サムネイル通知の種別表記の書式（{0}=種別）。テスト通知で使う</summary>
    public const string NotificationKindTagFormat = "[{0}]";

    /// <summary>テスト通知の種別</summary>
    public const string TestNotificationKindLabel = "テスト";

    /// <summary>テスト通知の本文</summary>
    public const string TestNotificationBodyText = "通知テスト：正常に動作しています";

    /// <summary>チェック回数の上限到達通知の1行目</summary>
    public const string QuotaExceededNotificationTitle = "チェック回数の上限に到達しました。";

    /// <summary>チェック回数の上限到達通知の2行目の書式（{0}=再開時刻）</summary>
    public const string QuotaExceededNotificationBodyFormat = "{0} まで監視が止まります。";

    /// <summary>チェック回数の上限到達通知の再開時刻の書式</summary>
    public const string QuotaExceededResumeTimeFormat = "HH:mm";

    /// <summary>チャンネル復旧通知の本文</summary>
    public const string ChannelRecoveredNotificationMessage = "チャンネルが再び利用可能になりました。";

    /// <summary>
    /// プラグイン拡張リージョンID → 設定画面・ログで見せる日本語名。
    /// リージョンIDは Plugin.dll（<c>PluginProtocol.Regions</c>）が正。ここに無いIDは表示対象外。
    /// 動画詳細ポップアップ側とプラグイン設定ページの双方から参照するため共有定数として置く。
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> PluginRegionDisplayNames =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [YTNotifier.Plugin.PluginProtocol.Regions.VideoDetailActions] = "動画詳細ポップアップ",
        };

    private static readonly TimeZoneInfo _pacificTz =
        TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");

    /// <summary>現在のクォータ日付キー（太平洋時間の日付）を返す</summary>
    public static string GetQuotaDayKey()
        => GetQuotaDayKey(DateTime.UtcNow);

    /// <summary>指定した UTC 時刻を「今」として、クォータ日付キー（太平洋時間の日付）を返す</summary>
    public static string GetQuotaDayKey(DateTime utcNow)
    {
        var nowPt = TimeZoneInfo.ConvertTimeFromUtc(utcNow, _pacificTz);
        return nowPt.Date.ToString("yyyy-MM-dd");
    }
}
