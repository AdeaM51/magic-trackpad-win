using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Devices;
using MagicTrackpadWin.Platform.Engine;
using MagicTrackpadWin.Platform.Hid;
using MagicTrackpadWin.Platform.Native;
using Microsoft.Win32;

namespace MagicTrackpadWin.Platform.SystemIntegration;

/// <summary>前面ウィンドウのプロセス名を返す（アプリ別プロファイル用。短時間キャッシュする）。</summary>
public sealed class ForegroundProcessProvider : IForegroundProcessProvider
{
    private uint _cachedPid;
    private string? _cachedName;
    private double _cachedAt = double.NegativeInfinity;

    public string? GetForegroundProcessName()
    {
        var hwnd = User32.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        User32.GetWindowThreadProcessId(hwnd, out uint pid);
        double now = MonotonicClock.NowMs;
        if (pid == _cachedPid && now - _cachedAt < 1000)
        {
            return _cachedName;
        }

        try
        {
            using var p = Process.GetProcessById((int)pid);
            _cachedName = p.ProcessName;
        }
        catch (ArgumentException)
        {
            _cachedName = null;
        }
        catch (InvalidOperationException)
        {
            _cachedName = null;
        }

        _cachedPid = pid;
        _cachedAt = now;
        return _cachedName;
    }
}

/// <summary>
/// カーソルの下にあるウィンドウのプロセス名を返す（合成タッチでスクロールするかの判定用）。
/// スタート画面を開いているとき、前面は SearchHost になるが、一覧の上は StartMenuExperienceHost になる。
/// 設定アプリなどは外枠が ApplicationFrameHost で中身が別プロセス（SystemSettings）なので、
/// 最上位のウィンドウではなく、カーソル直下のウィンドウのプロセスを返す。
/// </summary>
public sealed class CursorProcessProvider : ICursorProcessProvider
{
    private uint _cachedPid;
    private string? _cachedName;
    private double _cachedAt = double.NegativeInfinity;

    public string? GetProcessNameAtCursor()
    {
        if (!User32.GetCursorPos(out var p))
        {
            return null;
        }

        var hwnd = User32.WindowFromPoint(p);
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        User32.GetWindowThreadProcessId(hwnd, out uint pid);
        double now = MonotonicClock.NowMs;
        if (pid == _cachedPid && now - _cachedAt < 1000)
        {
            return _cachedName;
        }

        try
        {
            using var process = Process.GetProcessById((int)pid);
            _cachedName = process.ProcessName;
        }
        catch (ArgumentException)
        {
            _cachedName = null;
        }
        catch (InvalidOperationException)
        {
            _cachedName = null;
        }

        _cachedPid = pid;
        _cachedAt = now;
        return _cachedName;
    }
}

/// <summary>
/// ポインタ移動と物理クリックの担当を決める。自動モードでは、トラックパッド自身が通常マウス入力を
/// 出している間（他社ドライバー使用時やマルチタッチ未有効時）は本アプリからは出さず、二重移動を防ぐ。
/// </summary>
public sealed class PointerOwnershipMonitor : IPointerOwnership
{
    private readonly Func<PointerOwnership> _mode;
    private double _lastNativeMs = double.NegativeInfinity;

    public PointerOwnershipMonitor(Func<PointerOwnership> mode) => _mode = mode;

    public bool AppControlsPointer => _mode() switch
    {
        PointerOwnership.App => true,
        PointerOwnership.Device => false,
        _ => MonotonicClock.NowMs - Volatile.Read(ref _lastNativeMs) > 1500,
    };

    public bool NativeMouseRecentlyActive => MonotonicClock.NowMs - Volatile.Read(ref _lastNativeMs) <= 1500;

    public void ReportNativeMouseActivity() => Volatile.Write(ref _lastNativeMs, MonotonicClock.NowMs);
}

/// <summary>Windows 起動時の自動起動（HKCU\...\Run）。</summary>
[SupportedOSPlatform("windows")]
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MagicTrackpadWin";

    /// <summary>いま登録されている値。登録がなければ null。</summary>
    public static string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) as string;
    }

    public static void Set(bool enabled, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
        {
            key.SetValue(ValueName, StartupEntry.Command(exePath));
        }
        else if (key.GetValue(ValueName) is not null)
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}

/// <summary>同じトラックパッドを扱う他社ソフト（Magic Utilities など）の検出。</summary>
public static class OtherDriverDetector
{
    private static readonly string[] KnownProcesses =
    [
        "MagicTrackpadUtilities",
        "MagicUtilities_Service",
        "MagicMouseUtilities",
        "MagicKeyboardUtilities",
    ];

    public static IReadOnlyList<string> RunningConflicts()
    {
        var found = new List<string>();
        foreach (var name in KnownProcesses)
        {
            var procs = Process.GetProcessesByName(name);
            if (procs.Length > 0)
            {
                found.Add(name);
            }

            foreach (var p in procs)
            {
                p.Dispose();
            }
        }

        return found;
    }

    public static string? BuildWarning()
    {
        var conflicts = RunningConflicts();
        return conflicts.Count == 0
            ? null
            : $"Magic Utilities（{string.Join(", ", conflicts)}）が動作中です。同じ操作が二重に行われたり、タッチデータが本アプリに届かなかったりする可能性があります。";
    }
}

/// <summary>診断レポート（不具合を調べるためのテキスト）。公開の場に貼られることがあるので、Windows の利用者名は伏せる。</summary>
public static class DiagnosticReport
{
    public static string Build(DeviceStatus? status, string settingsPath, string logDirectory, string? engineState, IReadOnlyList<string>? extra = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== MagicTrackpadWin 診断レポート ===");
        sb.AppendLine($"日時: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"バージョン: {typeof(DiagnosticReport).Assembly.GetName().Version}");
        sb.AppendLine($"OS: {Environment.OSVersion.VersionString} / 64bit={Environment.Is64BitProcess}");
        sb.AppendLine($"設定ファイル: {settingsPath}");
        sb.AppendLine($"ログフォルダ: {logDirectory}");
        sb.AppendLine();
        sb.AppendLine("--- 他社ソフト ---");
        sb.AppendLine(OtherDriverDetector.BuildWarning() ?? "検出なし");
        sb.AppendLine();
        sb.AppendLine("--- 対応トラックパッドの HID コレクション ---");
        try
        {
            var cols = HidEnumerator.EnumerateTrackpadCollections();
            if (cols.Count == 0)
            {
                sb.AppendLine("見つかりません（ペアリング・電源・Bluetooth を確認）");
            }

            foreach (var c in cols)
            {
                sb.AppendLine($"* {c.Describe()} タッチ候補={(SupportedDevices.IsTouchCollection(c) ? "はい" : "いいえ")}");
                sb.AppendLine($"  {c.Path}");
            }
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            sb.AppendLine($"列挙に失敗: {ex.Message}");
        }

        sb.AppendLine();
        sb.AppendLine("--- PTP ドライバーの入口（Raw Input） ---");
        var ptps = PtpRawInputReceiver.EnumerateTrackpads();
        if (ptps.Count == 0)
        {
            sb.AppendLine("見つかりません（PTP ドライバー未導入、または未接続）");
        }

        foreach (var p in ptps)
        {
            sb.AppendLine($"* {p.Description}");
            sb.AppendLine($"  {p.Name}");
        }

        if (status is not null)
        {
            sb.AppendLine();
            sb.AppendLine("--- 接続状況 ---");
            sb.AppendLine($"状態: {DeviceSupervisor.Describe(status.State)}");
            sb.AppendLine($"受け取り方: {DeviceSupervisor.Describe(status.InputMethod)}");
            sb.AppendLine($"デバイス: {status.DeviceDescription ?? "-"}");
            sb.AppendLine($"マルチタッチ有効化: {(status.MultitouchConfirmed ? "成功" : "未確認")}");
            foreach (var a in status.EnableAttempts)
            {
                sb.AppendLine($"  試行: {a}");
            }

            sb.AppendLine($"受信レポート数: {status.ReportsReceived}（タッチ {status.TouchFrames} / 対象外 {status.IgnoredReports}）");
            sb.AppendLine($"最終受信: {status.LastReportAt?.ToString("HH:mm:ss.fff") ?? "なし"}");
            sb.AppendLine($"最終レポート(16進): {status.LastRawHex ?? "なし"}");
            sb.AppendLine($"マルチタッチ再有効化の回数: {status.ModeLostRecoveries}");
            sb.AppendLine($"最後のエラー: {status.LastError ?? "なし"}");
        }

        if (engineState is not null)
        {
            sb.AppendLine($"ジェスチャ状態: {engineState}");
        }

        if (extra is not null)
        {
            sb.AppendLine();
            foreach (var line in extra)
            {
                sb.AppendLine(line);
            }
        }

        return UserNameMask.Hide(sb.ToString(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.UserName);
    }
}
