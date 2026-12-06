using Google.GenAI;
using Google.GenAI.Types;
using System.IO;
using YTNotifier.Constants;

namespace YTNotifier.Services;

/// <summary>Gemini API（gemini-3.5-flash-lite）を使った動画要約サービス</summary>
public static class GeminiSummaryService
{
    /// <summary>Gemini へ動画を渡す際の固定 mime_type</summary>
    private const string GeminiVideoMimeType = "video/mp4";

    /// <summary>Gemini API リクエストのタイムアウト（分）</summary>
    private const int GeminiRequestTimeoutMinutes = 3;

    /// <summary>Gemini API の問い合わせ先の版（ライブラリ 2.0 で既定が v1 に変わったため、従来の v1beta に固定する）</summary>
    private const string GeminiApiVersion = "v1beta";

    /// <summary>Gemini 要約リクエストのプロンプト（1行目=主題、2行目以降=詳細要約）</summary>
    private const string GeminiSummaryPromptText =
        "この動画の内容を要約してください。1行目に「ざっくり言うとどんな動画か」が一言でわかる見出しを、" +
        "2行目以降に箇条書き（「・」始まり）で8〜10行程度の要約を記載してください。" +
        "1行目は「要約しますと」「この動画の内容は以下の通りです」のような前置きを含めず、内容そのものを直接書いてください。";

    /// <summary>Gemini 要約リクエストの思考レベル（Minimal=最小限の思考で高速化。gemini-3.x は thinkingBudget 非対応のため thinkingLevel を使う）</summary>
    private static readonly ThinkingLevel GeminiThinkingLevel = ThinkingLevel.Minimal;

    /// <summary>音声中心の要約実験用：動画フレームのサンプリング頻度（fps）を極小化</summary>
    private const double GeminiAudioOnlyFps = 0.1;

    /// <summary>旧バージョンが作成した要約結果キャッシュファイルの名前（現行は要約結果を永続化しない）</summary>
    private const string LegacySummaryCacheFileName = "gemini_summary_cache.json";

    /// <summary>クォータ超過メッセージに表示するリセット目安時刻のフォーマット（例："9月12日0時"）</summary>
    private const string GeminiQuotaResetTimeDisplayFormat = "M月d日H時";

    /// <summary>旧バージョンが残した要約結果キャッシュファイル（本体・.tmp）を削除する。現行は毎回要約し直すため残存ファイルは不要。起動時に一度だけ呼ぶ</summary>
    public static void CleanupLegacySummaryCache(string appDataDir)
    {
        foreach (var path in new[]
        {
            Path.Combine(appDataDir, LegacySummaryCacheFileName),
            Path.Combine(appDataDir, LegacySummaryCacheFileName + ".tmp"),
        })
        {
            try { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
            catch { }
        }
    }

    /// <summary>Gemini API のエラー分類に使う HTTP ステータスコード</summary>
    private const int HttpStatusForbidden       = 403;
    private const int HttpStatusTooManyRequests = 429;

    private static string ClassifyClientError(ClientError ex)
    {
        if (ex.StatusCode == HttpStatusForbidden) return $"Gemini APIキーが無効または権限がありません(HTTP {ex.StatusCode})";
        if (ex.StatusCode == HttpStatusTooManyRequests)
        {
            var resetAt = QuotaResetTimeHelper.GetNextQuotaResetTime();
            return $"Gemini APIの利用上限に達しました。{resetAt.ToString(GeminiQuotaResetTimeDisplayFormat)}頃にリセットされる見込みです。しばらく時間をおくか、翌日以降に再試行してください";
        }
        return $"Gemini API エラー(HTTP {ex.StatusCode}: {ex.Message})";
    }

    private static string ClassifyServerError(ServerError ex)
        => $"Gemini サーバーエラー(HTTP {ex.StatusCode})";

    private static string ClassifyNetworkException(Exception ex) => ex switch
    {
        TaskCanceledException                 => "リクエストがタイムアウトしました",
        System.Net.Http.HttpRequestException  => $"ネットワークエラー: {ex.Message}",
        _                                      => ex.Message
    };

    /// <summary>動画IDを元に Gemini API へ要約をリクエストする（onChunk が渡された場合、受信済みテキストを都度通知する）</summary>
    public static async Task<GeminiSummaryResult> SummarizeVideoAsync(string apiKey, string videoId, UsageStatsStore usageStats, Action<string>? onChunk = null)
    {
        try
        {
            AppLogger.Log(LogMsg.GeminiSummaryRequested, null, videoId);
            usageStats.AddGeminiRequest();

            using var client = new Client(apiKey: apiKey, httpOptions: new HttpOptions
            {
                Timeout = (int)TimeSpan.FromMinutes(GeminiRequestTimeoutMinutes).TotalMilliseconds,
                ApiVersion = GeminiApiVersion
            });

            var content = new Content
            {
                Parts = new List<Part>
                {
                    new() { FileData = new FileData
                    {
                        FileUri  = $"{YouTubeConstants.WatchUrlBase}{videoId}",
                        MimeType = GeminiVideoMimeType
                    }, VideoMetadata = new VideoMetadata { Fps = GeminiAudioOnlyFps } },
                    new() { Text = GeminiSummaryPromptText }
                }
            };

            var config = new GenerateContentConfig
            {
                ThinkingConfig  = new ThinkingConfig { ThinkingLevel = GeminiThinkingLevel },
                MediaResolution = MediaResolution.MediaResolutionLow
            };

            var textBuilder = new System.Text.StringBuilder();
            await foreach (var chunk in client.Models.GenerateContentStreamAsync(AppConstants.GeminiModelName, content, config))
            {
                if (string.IsNullOrEmpty(chunk.Text)) continue;
                textBuilder.Append(chunk.Text);
                onChunk?.Invoke(textBuilder.ToString());
            }

            var text = textBuilder.ToString();
            if (string.IsNullOrWhiteSpace(text))
                return new GeminiSummaryResult { Success = false, ErrorMessage = "要約結果が空でした" };

            var lines    = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var headline = lines.Length > 0 ? lines[0] : text;
            var detail   = lines.Length > 1 ? string.Join("\n", lines[1..]) : string.Empty;

            AppLogger.Log(LogMsg.GeminiSummarySucceeded, null, videoId);
            return new GeminiSummaryResult { Success = true, Headline = headline, Detail = detail };
        }
        catch (ClientError cex)
        {
            var msg = ClassifyClientError(cex);
            AppLogger.Log(LogMsg.GeminiSummaryFailed, null, videoId, msg);
            return new GeminiSummaryResult { Success = false, ErrorMessage = msg };
        }
        catch (ServerError sex)
        {
            var msg = ClassifyServerError(sex);
            AppLogger.Log(LogMsg.GeminiSummaryFailed, null, videoId, msg);
            return new GeminiSummaryResult { Success = false, ErrorMessage = msg };
        }
        catch (Exception ex)
        {
            var msg = ClassifyNetworkException(ex);
            AppLogger.Log(LogMsg.GeminiSummaryFailed, null, videoId, msg);
            return new GeminiSummaryResult { Success = false, ErrorMessage = msg };
        }
    }
}
