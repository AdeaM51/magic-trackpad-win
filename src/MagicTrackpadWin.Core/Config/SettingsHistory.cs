namespace MagicTrackpadWin.Core.Config;

/// <summary>
/// 「元に戻す」のための履歴。変更の前の設定を積み、1回で直前の変更1つを戻す。
/// 画面で変えた分も、メニューのスイッチで変えた分も、同じ履歴に入れる（アプリを終了すると消える）。
/// </summary>
public sealed class SettingsHistory
{
    private readonly int _capacity;
    private readonly List<AppSettings> _before = [];

    public SettingsHistory(int capacity = 50)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _capacity = capacity;
    }

    public bool CanUndo => _before.Count > 0;

    public int Count => _before.Count;

    /// <summary>変更の前の設定を積む。上限を超えたら古いものから捨てる。</summary>
    public void Push(AppSettings before)
    {
        _before.Add(before.Clone());
        if (_before.Count > _capacity)
        {
            _before.RemoveAt(0);
        }
    }

    /// <summary>直前の変更の前の設定を取り出す。なければ null。</summary>
    public AppSettings? Pop()
    {
        if (_before.Count == 0)
        {
            return null;
        }

        var last = _before[^1];
        _before.RemoveAt(_before.Count - 1);
        return last;
    }

    /// <summary>
    /// 「元に戻す」の対象にしない変更（一時停止、ジェスチャの見せ方など）を、積んである設定にも反映する。
    /// こうしないと、別の変更を戻したときに、その変更まで一緒に戻ってしまう。
    /// </summary>
    public void Rewrite(Action<AppSettings> change)
    {
        foreach (var s in _before)
        {
            change(s);
        }
    }

    /// <summary>変更後の設定を作る（範囲の補正つき）。中身が変わらなければ null。元の設定は変えない。</summary>
    public static AppSettings? Change(AppSettings current, Action<AppSettings> change)
    {
        var next = current.Clone();
        change(next);
        SettingsValidator.Normalize(next);
        return SettingsSerializer.Serialize(next) == SettingsSerializer.Serialize(current) ? null : next;
    }
}
