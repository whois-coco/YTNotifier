using YTNotifier.Models;
using YTNotifier.Services;

namespace YTNotifier.Tests.Services;

/// <summary>通知ウィンドウをメイン画面内に出せるかの判定（AppNotificationPresenter.CanShowInMainWindow）と、同時表示の上限（AppNotificationSlotQueue）のテスト</summary>
public class AppNotificationPresenterTests
{
    /// <summary>同時に見せる最大件数（本体の値をそのまま使う）</summary>
    private const int MaxVisibleNotificationCount = AppNotificationPresenter.MaxVisibleNotificationCount;

    // ===== メイン画面内に出せるかの判定 =====

    [Fact]
    public void CanShowInMainWindow_表示中で最小化されていなければ出せる()
    {
        var state = new MainWindowDisplayState(IsVisible: true, IsMinimized: false);

        Assert.True(AppNotificationPresenter.CanShowInMainWindow(state));
    }

    [Fact]
    public void CanShowInMainWindow_最小化中は出せない()
    {
        var state = new MainWindowDisplayState(IsVisible: true, IsMinimized: true);

        Assert.False(AppNotificationPresenter.CanShowInMainWindow(state));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CanShowInMainWindow_非表示は最小化の有無によらず出せない(bool isMinimized)
    {
        var state = new MainWindowDisplayState(IsVisible: false, IsMinimized: isMinimized);

        Assert.False(AppNotificationPresenter.CanShowInMainWindow(state));
    }

    // ===== 同時表示の上限 =====

    [Fact]
    public void SlotQueue_上限までは待たずに出す()
    {
        var slotQueue = new AppNotificationSlotQueue<string>(MaxVisibleNotificationCount);

        Assert.True(slotQueue.TryEnqueue("first"));
        Assert.True(slotQueue.TryEnqueue("second"));
        Assert.True(slotQueue.TryEnqueue("third"));
        Assert.Equal(MaxVisibleNotificationCount, slotQueue.VisibleCount);
        Assert.Equal(0, slotQueue.WaitingCount);
    }

    [Fact]
    public void SlotQueue_4件目は待たされ1件消えると出る()
    {
        var slotQueue = new AppNotificationSlotQueue<string>(MaxVisibleNotificationCount);
        slotQueue.TryEnqueue("first");
        slotQueue.TryEnqueue("second");
        slotQueue.TryEnqueue("third");

        var isFourthShownImmediately = slotQueue.TryEnqueue("fourth");

        Assert.False(isFourthShownImmediately);
        Assert.Equal(1, slotQueue.WaitingCount);

        var hasNext = slotQueue.TryReleaseAndDequeue(out var nextItem);

        Assert.True(hasNext);
        Assert.Equal("fourth", nextItem);
        Assert.Equal(MaxVisibleNotificationCount, slotQueue.VisibleCount);
        Assert.Equal(0, slotQueue.WaitingCount);
    }

    [Fact]
    public void SlotQueue_待っているものは来た順に出る()
    {
        var slotQueue = new AppNotificationSlotQueue<string>(MaxVisibleNotificationCount);
        slotQueue.TryEnqueue("first");
        slotQueue.TryEnqueue("second");
        slotQueue.TryEnqueue("third");
        slotQueue.TryEnqueue("fourth");
        slotQueue.TryEnqueue("fifth");

        slotQueue.TryReleaseAndDequeue(out var firstReleasedNext);
        slotQueue.TryReleaseAndDequeue(out var secondReleasedNext);

        Assert.Equal("fourth", firstReleasedNext);
        Assert.Equal("fifth", secondReleasedNext);
    }

    [Fact]
    public void SlotQueue_待っているものがなければ消えても次は出ず表示中の件数が減る()
    {
        var slotQueue = new AppNotificationSlotQueue<string>(MaxVisibleNotificationCount);
        slotQueue.TryEnqueue("first");
        slotQueue.TryEnqueue("second");

        var hasNext = slotQueue.TryReleaseAndDequeue(out var nextItem);

        Assert.False(hasNext);
        Assert.Null(nextItem);
        Assert.Equal(1, slotQueue.VisibleCount);
    }
}
