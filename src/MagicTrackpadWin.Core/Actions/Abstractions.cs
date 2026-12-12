using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.Core.Actions;

/// <summary>OS へ入力を送る窓口（Windows 実装は Platform の SendInputInjector）。</summary>
public interface IInputInjector
{
    void MovePointer(int dx, int dy);
    void Wheel(int vertical, int horizontal);
    void Button(MouseButtonKind button, bool down);
    void Click(MouseButtonKind button, int count = 1);
    void SendChord(KeyChord chord);

    /// <summary>Ctrl を押したままホイールを送る（Ctrl の押下と解放を1回の送信にまとめる）。</summary>
    void CtrlWheel(int delta);

    /// <summary>押されたままの修飾キー・マウスボタンをすべて離す（終了時・異常時の安全策）。</summary>
    void ReleaseAll();
}

/// <summary>前面ウィンドウのプロセス名（拡張子なし）を返す。</summary>
public interface IForegroundProcessProvider
{
    string? GetForegroundProcessName();
}

/// <summary>ポインタ移動と物理クリックを本アプリが出してよいか。</summary>
public interface IPointerOwnership
{
    bool AppControlsPointer { get; }
}

public sealed class FixedPointerOwnership : IPointerOwnership
{
    public FixedPointerOwnership(bool appControls) => AppControlsPointer = appControls;

    public bool AppControlsPointer { get; }
}

public sealed record ZoomContext(PinchGestureSettings Settings, int Fingers, string? ProcessName);

/// <summary>ピンチ1回分のズームを実行する方式ごとの実装。</summary>
public interface IZoomBackend
{
    ZoomMode Mode { get; }

    void Begin(ZoomContext context, double nowMs);

    /// <summary>logDelta は感度・反転を適用済みの ln(倍率)。正ならズームイン。</summary>
    void Update(double logDelta, double nowMs);

    void End(double nowMs);

    bool NeedsTick { get; }

    void Tick(double nowMs);

    /// <summary>ズーム状態を元に戻す（画面全体ズームの解除など）。対応しない方式は何もしない。</summary>
    void ResetView();
}

public interface IZoomBackendProvider
{
    IZoomBackend? Get(ZoomMode mode);

    IEnumerable<IZoomBackend> All { get; }
}

public sealed class ZoomBackendProvider : IZoomBackendProvider
{
    private readonly Dictionary<ZoomMode, IZoomBackend> _backends = new();

    public ZoomBackendProvider(IEnumerable<IZoomBackend> backends)
    {
        foreach (var b in backends)
        {
            _backends[b.Mode] = b;
        }
    }

    public IEnumerable<IZoomBackend> All => _backends.Values;

    public IZoomBackend? Get(ZoomMode mode) => _backends.GetValueOrDefault(mode);
}
