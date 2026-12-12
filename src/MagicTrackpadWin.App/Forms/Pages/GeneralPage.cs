using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.App.Forms.Pages;

/// <summary>「全般」の画面。</summary>
internal sealed class GeneralPage : Page
{
    public GeneralPage(IShell shell)
        : base(shell)
    {
        Main.Add(
            Kit.Title("全般"),
            Kit.Group(
                "起動と通知",
                Kit.Switch(
                    "PC の起動時に自動で始める",
                    s => s.General.StartWithWindows,
                    (s, on) => s.General.StartWithWindows = on,
                    () => Host.Settings.General.StartWithWindows ? null : new Note("オフのままだと、PC を再起動したあとはジェスチャが止まったままになります。", Warning: true)),
                Kit.Switch("接続が切れたとき・戻ったときに知らせる", s => s.General.ShowNotifications, (s, on) => s.General.ShowNotifications = on)),
            Kit.Group(
                "動作",
                Kit.Toggle(
                    "ジェスチャを使う",
                    () => !Host.Paused,
                    on => Host.SetPaused(!on),
                    () => new Note("オフにすると、メニューの「一時停止」と同じ状態になります。")),
                Kit.Choice(
                    "ポインタの担当",
                    [PointerOwnership.Auto, PointerOwnership.App, PointerOwnership.Device],
                    s => s.General.PointerOwnership,
                    (s, v) => s.General.PointerOwnership = v),
                Kit.Choice(
                    "ログの詳しさ",
                    [LogLevelSetting.Info, LogLevelSetting.Debug, LogLevelSetting.Trace, LogLevelSetting.Warning, LogLevelSetting.Error],
                    s => s.General.LogLevel,
                    (s, v) => s.General.LogLevel = v)),
            Kit.Group(
                "設定のファイル",
                Kit.Button("保存場所", "フォルダを開く", () => Dialogs.OpenFolder(Host.Paths.SettingsDirectory)),
                Kit.Button("すべての設定", "最初の状態に戻す", RestoreDefaults)));
    }

    private void RestoreDefaults()
    {
        if (Dialogs.Confirm("すべての設定を、最初の状態に戻します。アプリ別の登録も消えます。\n\n戻したあとで、画面の下に出る「元に戻す」を押すと、いまの設定に戻せます。"))
        {
            Shell.Change(SettingsEdits.RestoreDefaults);
        }
    }
}
