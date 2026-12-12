using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.App.Forms;

/// <summary>画面（右側の中身）から、窓に頼むこと。</summary>
internal interface IShell
{
    AppHost Host { get; }

    UiStyle Style { get; }

    /// <summary>設定を変えて、すぐに反映する。保存できなかったときの知らせと、下の帯の「元に戻す」も出す。</summary>
    void Change(Action<AppSettings> change);

    /// <summary>「元に戻す」の対象にしない変更（ジェスチャの見せ方など、動きに関係しないもの）。</summary>
    void ChangeLook(Action<AppSettings> change);

    /// <summary>下の帯で知らせる。</summary>
    /// <param name="warning">注意の色で出すか（入力の間違いなど）。</param>
    void Say(string text, bool warning = false);

    /// <summary>画面の中で見る所を変えたので（本数の切り替えなど）、下の帯を消す。</summary>
    void Turn();

    /// <summary>左の項目を選んだのと同じように、画面を切り替える。</summary>
    void Open(WindowPage page);
}
