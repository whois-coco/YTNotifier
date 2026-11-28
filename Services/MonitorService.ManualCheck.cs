using YTNotifier.Models;

namespace YTNotifier.Services;

// 部分クラス: 手動実行（一括・1件・BAN再確認）
public partial class MonitorService
{
    /// <summary>カード「🔄 最新情報取得」で他チェック完了を待つ最大時間（秒）</summary>
    private const int ChannelManualCheckMaxWaitSeconds = 90;
    /// <summary>上記待機中に _isChecking を再取得しにいく間隔（ミリ秒）</summary>
    private const int ChannelManualCheckPollIntervalMs = 250;

    /// <summary>実行中の巡回が終わるまで待つ（最大 ChannelManualCheckMaxWaitSeconds 秒）。終わっていれば true、待ちきれなければ false</summary>
    public async Task<bool> WaitForCheckIdleAsync()
    {
        // 巡回中の印は取得せず、立っていないことを確かめるだけにする
        var waitUntil = LocalNow.AddSeconds(ChannelManualCheckMaxWaitSeconds);
        while (Volatile.Read(ref _isChecking) != 0)
        {
            if (LocalNow >= waitUntil) return false;
            await Task.Delay(ChannelManualCheckPollIntervalMs);
        }
        return true;
    }

    public Task<bool> ManualCheckAsync()
        => CheckAllChannelsAsync(forceAll: true);

    /// <summary>クォータ停止中でなければ、他のチェックの完了を待って実行権を取る。取れたら true</summary>
    private async Task<bool> TryBeginManualChannelCheckAsync()
    {
        lock (_quotaLock)
        {
            if (_quotaSuspendedUntil.HasValue && LocalNow < _quotaSuspendedUntil.Value)
                return false;
        }

        var waitUntil = LocalNow.AddSeconds(ChannelManualCheckMaxWaitSeconds);
        while (Interlocked.CompareExchange(ref _isChecking, 1, 0) != 0)
        {
            if (LocalNow >= waitUntil) return false;
            await Task.Delay(ChannelManualCheckPollIntervalMs);
        }
        return true;
    }

    /// <summary>指定した1チャンネルだけを即時チェックする（チャンネルカードの「最新情報取得」用）。
    /// 他のチェックが実行中の場合は完了を待ってから実行する。</summary>
    public async Task<bool> ManualCheckChannelAsync(ChannelInfo channel)
    {
        if (channel is null || channel.IsDormant) return false;

        if (!await TryBeginManualChannelCheckAsync()) return false;
        try
        {
            await CheckChannelAsync(channel);
        }
        finally
        {
            Interlocked.Exchange(ref _isChecking, 0);
        }
        return true;
    }

    /// <summary>BAN中の1チャンネルの存在を再確認する。解除された場合は続けて動画チェックまで行う。
    /// 他のチェックが実行中の場合は完了を待ってから実行する。</summary>
    public async Task<bool> RecheckBannedChannelAsync(ChannelInfo channel)
    {
        if (channel is null || channel.IsDormant || !channel.State.IsBanned
            || !string.IsNullOrEmpty(channel.TestDataPath)) return false;

        if (!await TryBeginManualChannelCheckAsync()) return false;
        try
        {
            var banResults = await CheckBannedOrHandleQuotaAsync(new[] { channel.ChannelId });
            if (banResults == null) return false;

            if (banResults.TryGetValue(channel.ChannelId, out var isBanned)
                && ApplyBanResult(channel, isBanned))
            {
                await CheckChannelAsync(channel);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _isChecking, 0);
        }
        return true;
    }
}
