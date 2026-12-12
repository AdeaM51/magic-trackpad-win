using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Actions;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.App.Forms.Pages;

/// <summary>画面の行を作る道具。設定の読み書きと、部品の見た目をつなぐ。</summary>
internal sealed class PageKit(IShell shell)
{
    private static readonly IReadOnlyList<Enum> Actions = [.. Enum.GetValues<ActionType>().Cast<Enum>()];

    public UiStyle Style => shell.Style;

    private AppSettings Settings => shell.Host.Settings;

    // ---- 見出しとまとまり ----

    public TitleBlock Title(string text, params IPart[] side) => new(Style, text, side);

    /// <summary>見出しのすぐ下の説明。</summary>
    public TextBlock Lead(string text) => Lead(() => text);

    public TextBlock Lead(Func<string> text) => new(Style, text, before: -6) { After = 16 };

    public Group Group(string? title, params IReadOnlyList<Block> rows) => new(Style, title, rows);

    // ---- 行 ----

    /// <summary>名前だけの行。</summary>
    public Row Plain(string label) => new(Style, label);

    /// <summary>スイッチの行。</summary>
    /// <param name="under">名前の下に並べるもの。</param>
    public Row Switch(string label, Func<AppSettings, bool> get, Action<AppSettings, bool> set, Func<Note?>? note = null, IReadOnlyList<Piece>? under = null) =>
        Toggle(label, () => get(Settings), on => shell.Change(s => set(s, on)), note, under);

    /// <summary>設定そのものではない、オンとオフの行。</summary>
    public Row Toggle(string label, Func<bool> get, Action<bool> set, Func<Note?>? note = null, IReadOnlyList<Piece>? under = null) =>
        new(Style, label, [new Piece(new SwitchPart(Style, label, get, set))], under) { Note = note };

    /// <summary>列挙から選ぶ行。</summary>
    public Row Choice<T>(string label, IReadOnlyList<T> values, Func<AppSettings, T> get, Action<AppSettings, T> set, Func<Note?>? note = null)
        where T : struct, Enum =>
        Line(label, note, new Piece(ChoiceOf(label, [.. values.Cast<Enum>()], s => get(s), (s, v) => set(s, (T)v))));

    /// <summary>決めた文から選ぶ行（列挙でない設定に使う）。</summary>
    public Row Pick(string label, IReadOnlyList<string> texts, Func<AppSettings, int> get, Action<AppSettings, int> set) =>
        Line(label, null, new Piece(new ChoicePart(Style, label, [.. texts.Select(t => new Choice(t, t))], () => get(Settings), i => shell.Change(s => set(s, i)))));

    /// <summary>ボタンの行。</summary>
    public Row Button(string label, string button, Action run, string? note = null) =>
        Line(label, Fixed(note), new Piece(new ButtonPart(Style, button, run) { AccessibleName = label == button ? label : $"{label} {button}" }));

    /// <summary>動作を選ぶ行。「キー入力」のときは、キーの表示も出す。</summary>
    public Row Action(string label, Func<AppSettings, ActionBinding> of, ChoiceLook look = ChoiceLook.Box, Func<Note?>? note = null) =>
        Line(label, note, ActionPieces(label, of, look, look == ChoiceLook.Box ? null : ActionText.Name));

    /// <summary>スライダーの行。</summary>
    /// <param name="owner">設定のうち、この項目が入っている部分を取り出す関数。</param>
    /// <param name="scale">目盛り。決めなければ、0.1 きざみ。</param>
    public SlideRow Slide(string label, Func<AppSettings, object> owner, string property, string? help = null, SliderScale? scale = null)
    {
        var field = SettingField.Of(owner(Settings).GetType(), property);
        var slider = new SliderPart(Style, label, scale ?? SliderScale.Of(field), () => field.GetNumber(owner(Settings)), v => shell.Change(s => field.SetNumber(owner(s), v)));
        return new SlideRow(Style, label, slider, help);
    }

    /// <summary>設定の項目から、種類に合った行を作る。名前・補足・単位・範囲は <see cref="SettingField"/> が持っている。</summary>
    /// <param name="owner">設定のうち、この項目が入っている部分を取り出す関数。</param>
    /// <param name="values">列挙の項目で選べる値。決めなければ、すべて。</param>
    /// <param name="unitWidth">数値の項目で、単位のために空ける幅（画素）。上下の行で入力欄の位置をそろえるため。</param>
    /// <param name="textWidth">文字の項目で、右の端に置く入力欄の幅（拡大率100%のとき）。0 なら、行の下に幅いっぱいに置く。</param>
    public RowBlock Field(Func<AppSettings, object> owner, SettingField field, IReadOnlyList<Enum>? values = null, int unitWidth = 0, int textWidth = 0)
    {
        string label = field.Label;
        var note = Fixed(field.Help);
        object Get(AppSettings s) => field.Property.GetValue(owner(s))!;
        void Set(AppSettings s, object value) => field.Property.SetValue(owner(s), value);
        if (field.IsNumber)
        {
            var input = InputPart.Number(Style, field, () => field.GetNumber(owner(Settings)), v => shell.Change(s => field.SetNumber(owner(s), v)), text => shell.Say(text, warning: true));
            return Line(label, note, new Piece(input), new Piece(field.Unit) { MinWidth = unitWidth, Before = 8 });
        }

        if (field.Type == typeof(bool))
        {
            return Switch(label, s => (bool)Get(s), (s, on) => Set(s, on), note);
        }

        if (field.Type.IsEnum)
        {
            return Line(label, note, new Piece(ChoiceOf(label, values ?? field.Values, s => (Enum)Get(s), Set)));
        }

        if (field.Type == typeof(ActionBinding))
        {
            return Action(label, s => (ActionBinding)Get(s), note: note);
        }

        string Shown() => field.GetText(owner(Settings));
        void Type(string typed)
        {
            if (field.TryParseText(typed, out var value, out var error))
            {
                shell.Change(s => Set(s, value));
            }
            else
            {
                shell.Say($"「{label}」は変えていません。{error}", warning: true);
            }
        }

        if (field.TextFormat == TextFormat.Keys)
        {
            return Line(label, note, new Piece(new KeyPart(Style, label, () => (string)Get(Settings), Type)));
        }

        var text = new InputPart(Style, label, textWidth, Shown, Type);
        return textWidth > 0 ? Line(label, note, new Piece(text)) : new WideRow(Style, label, text, field.Help.Length == 0 ? null : field.Help);
    }

    /// <summary>項目の行を並べて作る。数値の入力欄は、単位の幅をそろえて縦に並ぶようにする。</summary>
    /// <param name="unitWidth">単位のために空ける幅（<see cref="UnitWidth"/>）。決めなければ、この項目の中でいちばん広いもの。</param>
    public IReadOnlyList<RowBlock> Fields(IReadOnlyList<TuningItem> items, int? unitWidth = null)
    {
        int unit = unitWidth ?? UnitWidth(items.Select(i => i.Field));
        return [.. items.Select(i => Field(i.Owner, i.Field, i.Values, unit))];
    }

    /// <summary>数値の項目の、いちばん広い単位の幅（画素）。</summary>
    public int UnitWidth(IEnumerable<SettingField> fields) =>
        fields.Where(f => f.IsNumber).Select(f => UiText.Width(f.Unit, Style.Font())).DefaultIfEmpty(0).Max();

    // ---- 細かい判定の調整 ----

    /// <summary>「細かい判定の調整」のボタンと、開いている間だけ出す項目。</summary>
    /// <param name="memory">開いているかを覚えておく所。</param>
    /// <param name="place">覚えておくための、場所の名前。</param>
    /// <param name="groups">いま出す項目。空なら、ボタンも出さない。</param>
    public IReadOnlyList<Block> Tuning(PageMemory memory, string place, Func<IReadOnlyList<TuningGroup>> groups)
    {
        ButtonPart button = null!;
        button = new ButtonPart(Style, string.Empty, Turn, ButtonLook.Link) { Caption = () => IsOpen() ? "細かい判定の調整を閉じる" : "細かい判定の調整" };
        return
        [
            new PartBlock(Style, button) { When = Any, After = 14 },
            new SlotBlock(Style, Key, Opened) { When = () => IsOpen() && Any() },
        ];

        bool IsOpen() => memory.OpenTuning.Contains(place);

        bool Any() => groups().Count > 0;

        string Key() => string.Join('/', groups().Select(g => $"{g.Title}:{string.Join(',', g.Items.Select(i => i.Field.Name))}"));

        IReadOnlyList<Block> Opened()
        {
            var now = groups();
            int unit = UnitWidth(now.SelectMany(g => g.Items).Select(i => i.Field));
            return
            [
                new TextBlock(Style, () => "ふだんは変えなくて大丈夫です。思いどおりに動かないときだけ、少しずつ変えてください。", 12.5, 18.75, before: -8, left: 2) { After = 12 },
                .. now.Select(g => new Group(Style, g.Title, TuningRows(g, unit)) { Note = () => g.Note }),
            ];
        }

        void Turn()
        {
            bool open = memory.OpenTuning.Add(place) || !memory.OpenTuning.Remove(place);
            var sheet = button.Sheet()!;
            sheet.Sync();
            if (open)
            {
                sheet.ScrollTo(button);
            }
        }
    }

    private IReadOnlyList<RowBlock> TuningRows(TuningGroup group, int unitWidth)
    {
        // 感度だけは、よく変えるのでスライダーにする。
        var slides = group.Items.Where(i => i.Field.Name == nameof(PinchGestureSettings.Sensitivity)).ToList();
        return [.. slides.Select(i => Slide(i.Field.Label, i.Owner, i.Field.Name, i.Field.Help)), .. Fields([.. group.Items.Except(slides)], unitWidth)];
    }

    // ---- 部品 ----

    /// <summary>動作の選択肢と、キーの表示。</summary>
    /// <param name="caption">閉じているときの文字。決めなければ、動作の名前。</param>
    /// <param name="before">左のものとの間（拡大率100%のとき）。決めなければ、並べる側の間隔。</param>
    public Piece[] ActionPieces(string name, Func<AppSettings, ActionBinding> of, ChoiceLook look, Func<ActionBinding, string>? caption = null, double? before = null)
    {
        ActionBinding Now() => of(Settings);
        KeyPart key = new(Style, $"{name}のキー", () => Now().Keys, TypeKeys, () => Now().Type == ActionType.KeyChord);
        var choice = ChoiceOf(name, Actions, s => of(s).Type, Choose, look, caption is null ? null : () => caption(Now()), AskForKeys);
        return [new Piece(choice) { Before = before }, new Piece(key)];

        void Choose(AppSettings s, Enum type) => of(s).Type = (ActionType)type;

        void AskForKeys()
        {
            if (Now() is { Type: ActionType.KeyChord, Keys.Length: 0 })
            {
                key.Begin(); // キーがまだ決まっていないので、そのまま入力してもらう
            }
        }

        void TypeKeys(string typed)
        {
            if (ActionText.TryParseKeys(typed, out var keys, out var error))
            {
                shell.Change(s => of(s).Keys = keys);
            }
            else
            {
                shell.Say($"キーは変えていません。{error}", warning: true);
            }
        }
    }

    /// <summary>列挙から選ぶ部品。</summary>
    /// <param name="chosen">選び直して、設定に反映したあとにすること。</param>
    private ChoicePart ChoiceOf(
        string name,
        IReadOnlyList<Enum> values,
        Func<AppSettings, Enum> get,
        Action<AppSettings, Enum> set,
        ChoiceLook look = ChoiceLook.Box,
        Func<string>? caption = null,
        Action? chosen = null) =>
        new(
            Style,
            name,
            [.. values.Select(Ui.Choice.Of)],
            () => values.ToList().IndexOf(get(Settings)),
            i =>
            {
                shell.Change(s => set(s, values[i]));
                chosen?.Invoke();
            },
            look,
            caption);

    private Row Line(string label, Func<Note?>? note, params Piece[] controls) => new(Style, label, controls) { Note = note };

    private static Func<Note?>? Fixed(string? text) => string.IsNullOrEmpty(text) ? null : () => new Note(text);
}
