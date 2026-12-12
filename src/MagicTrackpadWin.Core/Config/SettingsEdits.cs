namespace MagicTrackpadWin.Core.Config;

/// <summary>1つのスイッチや選択欄では済まない設定の変更（アプリ別の登録、最初の状態に戻す）。</summary>
public static class SettingsEdits
{
    /// <summary>
    /// 実行ファイルの名前（カンマ区切りで複数可）から、アプリ別の登録を加える。
    /// 2本指ピンチは全体の設定を写し、方式だけを変える（なめらかな方式。全体がすでにそれなら Ctrl + ホイール）。
    /// </summary>
    /// <returns>加えられないときは、その理由。加えたら null。</returns>
    public static string? AddApp(AppSettings s, string? typed)
    {
        string names = Names(typed);
        var list = ProfileResolver.SplitProcessNames(names);
        if (list.Count == 0)
        {
            return "アプリの実行ファイルの名前を入れてください（例: lightroom.exe）。";
        }

        foreach (var profile in s.AppProfiles)
        {
            if (profile.ProcessNameList.FirstOrDefault(n => list.Contains(n, StringComparer.OrdinalIgnoreCase)) is { } same)
            {
                return $"「{same}」は、「{profile}」にもう登録されています。";
            }
        }

        var pinch = s.Clone().Pinch;
        pinch.TwoFinger.Enabled = true;
        pinch.TwoFinger.Mode = pinch.TwoFinger.Mode == ZoomMode.TouchPinch ? ZoomMode.CtrlWheel : ZoomMode.TouchPinch;
        pinch.ThreeFinger.Enabled = true;
        s.AppProfiles.Add(new AppProfile
        {
            Name = Path.GetFileNameWithoutExtension(names.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0]),
            ProcessNames = names,
            OverrideTwoFingerPinch = true,
            TwoFingerPinch = pinch.TwoFinger,
            ThreeFingerPinch = pinch.ThreeFinger,
        });
        return null;
    }

    /// <summary>全角で入れた文字を半角に直し、前後の空白を除く。</summary>
    public static string Names(string? typed) => (typed ?? string.Empty).Normalize(System.Text.NormalizationForm.FormKC).Replace('、', ',').Trim().Trim(',').Trim();

    /// <summary>アプリ別の登録が、いまは効かない理由。効いているか、自分で「使う」をオフにしているなら null。</summary>
    public static string? AppWarning(AppProfile profile, bool precisionTouchpad, WindowsTouchpadState windows)
    {
        if (!profile.Enabled)
        {
            return null;
        }

        if (profile.ProcessNameList.Count == 0)
        {
            return "対象のアプリが空なので、使われません。";
        }

        return profile.OverrideTwoFingerPinch && GestureCatalog.Owner(GestureKind.TwoFingerPinch, precisionTouchpad, windows) == GestureOwner.Windows
            ? $"いまは Windows が2本指ピンチを受け持っているため、2本指ピンチの設定は使われません。Windows の設定の「{GestureCatalog.Get(GestureKind.TwoFingerPinch).WindowsSetting}」をオフにすると使えます。"
            : null;
    }

    /// <summary>すべての設定を最初の状態に戻す。「ジェスチャ」の見せ方だけは、動きに関係しないので残す。</summary>
    public static void RestoreDefaults(AppSettings s)
    {
        var look = s.General.GesturesLayout;
        var fresh = new AppSettings();
        foreach (var property in typeof(AppSettings).GetProperties().Where(p => p.CanRead && p.CanWrite))
        {
            property.SetValue(s, property.GetValue(fresh));
        }

        s.General.GesturesLayout = look;
    }
}
