using System.ComponentModel;
using System.Runtime.InteropServices;
using MagicTrackpadWin.Core.Input;
using MagicTrackpadWin.Core.Logging;
using MagicTrackpadWin.Platform.Hid;
using MagicTrackpadWin.Platform.Native;
using Microsoft.Win32.SafeHandles;

namespace MagicTrackpadWin.Platform.Devices;

public sealed record MultitouchEnableResult(bool Success, IReadOnlyList<string> Attempts);

/// <summary>
/// 1台のトラックパッドとの HID 通信（マルチタッチ有効化とレポート読み取り）。
/// 読み取りは独自用途（vendor-defined）のコレクションを共有モードで開くため、他のアプリの動作を妨げない。
/// </summary>
public sealed class AppleTrackpadDevice : IDisposable
{
    private const string Category = "Device";
    private readonly ILog _log;
    private readonly SafeFileHandle _handle;
    private readonly FileStream _stream;
    private CancellationTokenSource? _cts;
    private Task? _readTask;

    private AppleTrackpadDevice(HidDeviceInfo info, IReadOnlyList<HidDeviceInfo> siblings, SafeFileHandle handle, ILog log)
    {
        Info = info;
        Siblings = siblings;
        _handle = handle;
        _log = log;
        _stream = new FileStream(handle, FileAccess.Read, 1, isAsync: true);
    }

    public HidDeviceInfo Info { get; }

    public IReadOnlyList<HidDeviceInfo> Siblings { get; }

    /// <summary>レポート受信（読み取りスレッドから呼ばれる）。配列は呼び出し後に再利用されないので保持してよい。</summary>
    public event Action<byte[]>? ReportReceived;

    /// <summary>読み取りエラー（切断など）。1回だけ通知される。</summary>
    public event Action<Exception>? ReadFailed;

    public static AppleTrackpadDevice Open(HidDeviceInfo info, IReadOnlyList<HidDeviceInfo> siblings, ILog log)
    {
        var handle = HidEnumerator.OpenForRead(info.Path, overlapped: true);
        if (handle.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(err, $"タッチデータの入力口を開けませんでした（エラー {err}: {new Win32Exception(err).Message}）。");
        }

        // 取りこぼしを減らすため、HID の受信バッファを増やす（失敗しても続行）。
        HidNative.HidD_SetNumInputBuffers(handle, 64);
        return new AppleTrackpadDevice(info, siblings, handle, log);
    }

    /// <summary>
    /// マルチタッチレポート（0x31）を有効にする。Linux と同じフィーチャーレポート F1 02 01 を、
    /// 同じデバイスの各コレクションに順に送り、どれかが成功すれば成功とみなす。
    /// </summary>
    public MultitouchEnableResult EnableMultitouch()
    {
        var attempts = new List<string>();
        var payload = AppleTrackpadReportParser.EnableMultitouchBluetooth;
        var targets = Siblings.OrderBy(s => s.FeatureReportLength >= payload.Length ? 0 : 1).ToList();
        foreach (var target in targets)
        {
            foreach (var access in new[] { 0u, Kernel32.GENERIC_READ | Kernel32.GENERIC_WRITE })
            {
                using var h = Kernel32.CreateFile(target.Path, access, Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE, IntPtr.Zero, Kernel32.OPEN_EXISTING, 0, IntPtr.Zero);
                string label = $"UsagePage 0x{target.UsagePage:X4}/0x{target.Usage:X4}（アクセス {(access == 0 ? "なし" : "読み書き")}）";
                if (h.IsInvalid)
                {
                    attempts.Add($"{label}: 開けません（エラー {Marshal.GetLastWin32Error()}）");
                    continue;
                }

                // 送る長さは「そのままの 3 バイト」と「コレクションのフィーチャー長に 0 埋め」の両方を試す。
                var lengths = new[] { payload.Length, Math.Max(payload.Length, target.FeatureReportLength) }.Distinct();
                foreach (int length in lengths)
                {
                    var buffer = new byte[length];
                    payload.CopyTo(buffer, 0);
                    if (HidNative.HidD_SetFeature(h, buffer, buffer.Length))
                    {
                        attempts.Add($"{label} {length}バイト: 成功");
                        _log.Info(Category, $"マルチタッチを有効化しました: {label}");
                        return new MultitouchEnableResult(true, attempts);
                    }

                    attempts.Add($"{label} {length}バイト: 失敗（エラー {Marshal.GetLastWin32Error()}）");
                }
            }
        }

        _log.Warn(Category, "マルチタッチ有効化のフィーチャーレポートが受け付けられませんでした: " + string.Join(" / ", attempts));
        return new MultitouchEnableResult(false, attempts);
    }

    /// <summary>
    /// 任意のフィーチャーレポートを送る（クリックの感触の設定用）。各レポートについて、
    /// 同じデバイスのコレクションへ順に送り、最初に受け付けられたところで次へ進む。
    /// </summary>
    public IReadOnlyList<string> SendFeatureReports(IReadOnlyList<byte[]> reports) => SendFeatureReports(Siblings, reports);

    /// <summary>指定したコレクションへフィーチャーレポートを送る（PTP 接続時は同じ機器の HID コレクションへ送る）。</summary>
    public static IReadOnlyList<string> SendFeatureReports(IReadOnlyList<HidDeviceInfo> targets, IReadOnlyList<byte[]> reports)
    {
        var results = new List<string>();
        foreach (var report in reports)
        {
            string hex = Convert.ToHexString(report);
            bool sent = false;
            foreach (var target in targets)
            {
                using var h = Kernel32.CreateFile(target.Path, 0, Kernel32.FILE_SHARE_READ | Kernel32.FILE_SHARE_WRITE, IntPtr.Zero, Kernel32.OPEN_EXISTING, 0, IntPtr.Zero);
                if (h.IsInvalid)
                {
                    continue;
                }

                var buffer = new byte[Math.Max(report.Length, target.FeatureReportLength)];
                report.CopyTo(buffer, 0);
                if (HidNative.HidD_SetFeature(h, buffer, buffer.Length))
                {
                    results.Add($"{hex}: 送信成功（UsagePage 0x{target.UsagePage:X4}）");
                    sent = true;
                    break;
                }
            }

            if (!sent)
            {
                results.Add($"{hex}: どのコレクションにも受け付けられませんでした（エラー {Marshal.GetLastWin32Error()}）");
            }
        }

        return results;
    }

    public void StartReading()
    {
        if (_readTask is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _readTask = Task.Factory.StartNew(() => ReadLoopAsync(token), token, TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
    }

    private async Task ReadLoopAsync(CancellationToken token)
    {
        int length = Math.Max(Info.InputReportLength, 2);
        try
        {
            while (!token.IsCancellationRequested)
            {
                var buffer = new byte[length];
                int read = await _stream.ReadAsync(buffer.AsMemory(0, length), token).ConfigureAwait(false);
                if (read <= 0)
                {
                    throw new IOException("デバイスからの読み取りが終了しました。");
                }

                if (read < length)
                {
                    Array.Resize(ref buffer, read);
                }

                try
                {
                    ReportReceived?.Invoke(buffer);
                }
                catch (Exception ex)
                {
                    _log.Error(Category, "受信レポートの処理中にエラーが発生しました。", ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or UnauthorizedAccessException)
        {
            if (!token.IsCancellationRequested)
            {
                ReadFailed?.Invoke(ex);
            }
        }
    }

    public void Dispose()
    {
        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            _stream.Dispose();
        }
        catch (IOException)
        {
        }

        _handle.Dispose();
        try
        {
            _readTask?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        _cts?.Dispose();
    }
}
