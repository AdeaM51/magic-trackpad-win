using System.Text;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Devices;
using MagicTrackpadWin.Platform.Hid;
using MagicTrackpadWin.Platform.SystemIntegration;

namespace MagicTrackpadWin.App;

internal static class Program
{
    /// <summary>
    /// 起動オプション:
    ///   (なし)              トレイに常駐して動作する
    ///   --minimized         起動時の通知を出さない（自動起動用）
    ///   --diagnose          画面を出さずに診断して終了する（下記の CLI 診断）
    ///   --open settings|diagnostics  起動時に窓を開く（settings:全般 のように画面の名前も付けられる。diagnostics は「診断とログ」）
    ///   --exit-after N      N 秒後に通常の終了処理で終了する（動作確認の自動化用）
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--diagnose", StringComparer.OrdinalIgnoreCase))
        {
            return DiagnoseCli.Run(args);
        }

        using var mutex = new Mutex(true, @"Local\MagicTrackpadWin.SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show("MagicTrackpadWin はすでに起動しています。タスクトレイのアイコンから操作してください。", "MagicTrackpadWin", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        AppHost host;
        try
        {
            host = new AppHost();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"起動に失敗しました。\n\n{ex.Message}", "MagicTrackpadWin", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        Application.ThreadException += (_, e) =>
        {
            host.Log.Error("UI", "画面処理で予期しないエラーが発生しました。", e.Exception);
            MessageBox.Show($"予期しないエラーが発生しました。動作は続けます。\n\n{e.Exception.Message}\n\n詳細はログを確認してください。", "MagicTrackpadWin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                host.Log.Error("Fatal", "致命的なエラーが発生しました。", ex);
            }
        };

        bool minimized = args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        using var context = new TrayApplicationContext(host, minimized);
        int? exitAfter = int.TryParse(DiagnoseCli.Arg(args, "--exit-after"), out var seconds) ? seconds : null;
        context.ApplyStartupOptions(DiagnoseCli.Arg(args, "--open"), exitAfter);
        Application.Run(context);
        return 0;
    }
}

/// <summary>
/// 画面を出さずに診断する（窓を開けないときや、スクリプトから自動で確かめるときに使う）。
/// 例: MagicTrackpadWin.exe --diagnose --capture 10 --enable --out report.txt
///   --capture N  N 秒間タッチデータを受信して数える（0 なら列挙のみ）
///   --enable     受信前にマルチタッチ有効化のフィーチャーレポートを送る
///   --out PATH   レポートの保存先（既定: %LOCALAPPDATA%\MagicTrackpadWin\diagnostics-日時.txt）
/// 終了コード: 0 = 正常（受信あり、または列挙のみ）/ 1 = トラックパッドなし / 2 = 受信なし / 3 = 例外
/// </summary>
internal static class DiagnoseCli
{
    public static int Run(string[] args)
    {
        var paths = new AppPaths();
        string outPath = Arg(args, "--out") ?? Path.Combine(paths.DataDirectory, $"diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        int capture = int.TryParse(Arg(args, "--capture"), out var c) ? Math.Clamp(c, 0, 600) : 0;
        bool enable = args.Contains("--enable", StringComparer.OrdinalIgnoreCase);
        var memory = new MemoryLog(500);
        var extra = new List<string>();
        int exitCode = 0;
        try
        {
            var cols = HidEnumerator.EnumerateTrackpadCollections();
            var touch = cols.Where(SupportedDevices.IsTouchCollection).Where(x => x.CanOpenForRead).OrderBy(x => x.IsBluetooth ? 0 : 1).FirstOrDefault();
            if (touch is null)
            {
                exitCode = 1;
                extra.Add("結果: タッチデータ用の入力口が見つかりません。");
            }
            else if (capture > 0)
            {
                exitCode = Capture(touch, cols.Where(x => x.InstanceKey == touch.InstanceKey).ToArray(), capture, enable, memory, extra);
            }
        }
        catch (Exception ex)
        {
            exitCode = 3;
            extra.Add($"例外: {ex}");
        }

        extra.AddRange(memory.Entries.Snapshot().Select(e => e.ToString()));
        var report = DiagnosticReport.Build(null, paths.SettingsPath, paths.LogDirectory, null, extra);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
            File.WriteAllText(outPath, report, new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 3;
        }

        return exitCode;
    }

    private static int Capture(HidDeviceInfo touch, IReadOnlyList<HidDeviceInfo> siblings, int seconds, bool enable, ILog log, List<string> extra)
    {
        using var device = AppleTrackpadDevice.Open(touch, siblings, log);
        if (enable)
        {
            var result = device.EnableMultitouch();
            extra.Add($"マルチタッチ有効化: {(result.Success ? "成功" : "失敗")}");
            extra.AddRange(result.Attempts.Select(a => "  " + a));
        }

        int reports = 0, frames = 0, maxFingers = 0;
        var samples = new List<string>();
        var start = DateTime.Now;
        device.ReportReceived += r =>
        {
            Interlocked.Increment(ref reports);
            if (AppleTrackpadReportParser.TryParse(r, (DateTime.Now - start).TotalMilliseconds, DeviceGeometry.MagicTrackpad2, out var f) && f is not null)
            {
                Interlocked.Increment(ref frames);
                lock (samples)
                {
                    maxFingers = Math.Max(maxFingers, f.Contacts.Count(x => x.IsDown));
                    if (samples.Count < 8)
                    {
                        samples.Add($"  {Convert.ToHexString(r)}");
                        samples.Add("    → " + string.Join(" | ", f.Contacts.Select(x => $"#{x.Id} ({x.X:0.0},{x.Y:0.0})mm M{x.TouchMajor} {(x.IsDown ? "down" : "up")}")) + $" ボタン={f.ButtonPressed}");
                    }
                }
            }
        };
        device.StartReading();
        Thread.Sleep(TimeSpan.FromSeconds(seconds));
        extra.Add($"受信: {seconds} 秒間でレポート {reports} 件（タッチとして解析 {frames} 件、最大 {maxFingers} 本指）");
        lock (samples)
        {
            extra.AddRange(samples);
        }

        return reports > 0 ? 0 : 2;
    }

    public static string? Arg(string[] args, string name)
    {
        int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
