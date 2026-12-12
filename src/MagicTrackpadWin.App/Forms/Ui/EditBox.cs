namespace MagicTrackpadWin.App.Forms.Ui;

/// <summary>部品の枠の中に置く、枠のない入力欄。</summary>
internal sealed class EditBox : TextBox
{
    private readonly Font _font;

    /// <param name="name">読み上げるときの名前。</param>
    public EditBox(string name, Font font)
    {
        _font = font;
        (AccessibleName, Font) = (name, font);
        BorderStyle = BorderStyle.None;
        (ForeColor, BackColor) = (UiStyle.Ink, UiStyle.Surface);
        ImeMode = ImeMode.Off;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // アプリを起動したあとで拡大率が変わっていると、WinForms がその比で文字を拡大し直す。渡された文字は、もう今の拡大率に合っている。
        Font = _font;
    }
}
