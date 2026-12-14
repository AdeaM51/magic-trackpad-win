using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Input;

namespace MagicTrackpadWin.Platform.Tests;

public class PointerHoldTests
{
    // フックは必要な間だけ付け、放したとき・期限が切れたとき・片付けたときに外す。
    // 実際に付けるので、試験の間の一瞬（合わせて1秒以内）だけ、マウスの移動が止まることがある。
    [Fact]
    public void HookIsInstalledOnlyWhileNeeded()
    {
        using var hold = new PointerHold(NullLog.Instance);
        hold.Release(linger: false); // 一度も止めていなければ、何も起きない
        Assert.False(hold.IsHooked);

        hold.Hold();
        Assert.True(SpinWait.SpinUntil(() => hold.IsHooked, 2000));
        hold.Release(linger: false);
        Assert.True(SpinWait.SpinUntil(() => !hold.IsHooked, 2000));

        hold.Hold(); // 放されないまま（期限切れ）
        Assert.True(SpinWait.SpinUntil(() => hold.IsHooked, 2000));
        Assert.True(SpinWait.SpinUntil(() => !hold.IsHooked, 2000));

        hold.Hold();
        Assert.True(SpinWait.SpinUntil(() => hold.IsHooked, 2000));
        hold.Dispose();
        Assert.False(hold.IsHooked);
        hold.Hold(); // 片付けたあとは、付け直さない
        Assert.False(hold.IsHooked);
    }
}
