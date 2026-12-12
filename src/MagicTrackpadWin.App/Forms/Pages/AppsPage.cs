using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;

namespace MagicTrackpadWin.App.Forms.Pages;

/// <summary>「アプリ別」の画面。登録したアプリを使っている間だけ、ピンチの動きを変える。</summary>
internal sealed class AppsPage : Page
{
    /// <summary>「細かい判定の調整」を開いている場所の名前の、先頭の部分。後ろに登録の番号を付ける。</summary>
    private const string TuningPlace = "app";

    private readonly PageMemory _memory;
    private readonly ButtonPart _add;
    private readonly ButtonPart _addFirst;
    private readonly InputPart _input;

    /// <summary>登録ごとの箱の部品。［外す］は箱のいちばん上にあるので、箱まで動かすときの目印にもなる。</summary>
    private readonly List<(ButtonPart Remove, ChoicePart Mode)> _boxes = [];
    private bool _adding;
    private string _typed = string.Empty;

    public AppsPage(IShell shell, PageMemory memory)
        : base(shell)
    {
        _memory = memory;
        var style = shell.Style;
        _add = new ButtonPart(style, "アプリを追加", StartAdding) { When = () => Count > 0 && !_adding };
        _addFirst = new ButtonPart(style, "アプリを追加", StartAdding, ButtonLook.Main);
        _input = new InputPart(style, "追加するアプリの実行ファイル名", 0, () => _typed, typed => _typed = typed);
        _input.Entered += Add;
        Main.Add(
            Kit.Title("アプリ別", _add),
            Kit.Lead("決めたアプリを使っている間だけ、ピンチの動きを変えられます。"),
            new CardBlock(style, "まだ登録がありません", "例: Lightroom だけ、なめらかなズームにする", _addFirst) { When = () => Count == 0 && !_adding },
            new CardBlock(
                style,
                null,
                "ピンチの方式を変えたいアプリの実行ファイル名を入力してください。複数あるときはカンマで区切ります。",
                new ButtonPart(style, "追加する", Add, ButtonLook.Main),
                new ButtonPart(style, "やめる", StopAdding))
            {
                Input = _input,
                Example = "例: lightroom.exe（Lightroom）、photoshop.exe（Photoshop）",
                When = () => _adding,
            },
            new SlotBlock(style, () => $"{Count}", Boxes));
    }

    private int Count => Host.Settings.AppProfiles.Count;

    private void StartAdding()
    {
        (_adding, _typed) = (true, Count == 0 ? "lightroom.exe" : string.Empty);
        Main.Sync();
        Main.ScrollToTop();
        _input.Begin();
    }

    private void StopAdding()
    {
        _adding = false;
        Shell.Turn(); // 加えられない理由が出ていたら消す
        Main.Sync();
        SelectAdd();
    }

    private void Add()
    {
        int before = Count;
        string? refusal = null;
        Shell.Change(s => refusal = SettingsEdits.AddApp(s, _typed));
        if (refusal is not null)
        {
            Shell.Say(refusal, warning: true);
            _input.Begin();
        }
        else if (Count > before)
        {
            _adding = false;
            _memory.OpenTuning.Remove($"{TuningPlace}{before}");
            Main.Sync();
            var (top, mode) = _boxes[before];
            Main.ScrollTo(top);
            mode.Begin(); // 加えたアプリでいちばん変えたいのは、ズームの方式
        }
    }

    private void Remove(int index)
    {
        _memory.OpenTuning.RemoveWhere(p => p.StartsWith(TuningPlace, StringComparison.Ordinal)); // 後ろの登録の番号がずれる
        Shell.Change(s => s.AppProfiles.RemoveAt(index));
        SelectAdd();
    }

    /// <summary>押したボタンが消えるので、キーボードの選択を「アプリを追加」（追加中なら入力欄）へ移す。</summary>
    private void SelectAdd()
    {
        if (_adding)
        {
            _input.Begin();
        }
        else
        {
            Main.ScrollToTop();
            (Count > 0 ? _add : _addFirst).Focus();
        }
    }

    // ---- 登録ごとの箱 ----

    private IReadOnlyList<Block> Boxes()
    {
        _boxes.Clear();
        return [.. Enumerable.Range(0, Count).SelectMany(Box)];
    }

    private IReadOnlyList<Block> Box(int index)
    {
        var remove = new ButtonPart(Shell.Style, "外す", () => Remove(index)) { Spoken = () => $"「{Of(Host.Settings)}」を外す" };
        var two = PinchRows(nameof(AppProfile.OverrideTwoFingerPinch), p => p.OverrideTwoFingerPinch, p => p.TwoFingerPinch);
        var three = PinchRows(nameof(AppProfile.OverrideThreeFingerPinch), p => p.OverrideThreeFingerPinch, p => p.ThreeFingerPinch);
        _boxes.Add((remove, two.Mode));
        return
        [
            new Group(
                Shell.Style,
                null,
                [
                    Kit.Switch(FieldOf(nameof(AppProfile.Enabled)).Label, s => Of(s).Enabled, (s, on) => Of(s).Enabled = on, Warning),
                    Kit.Field(Of, FieldOf(nameof(AppProfile.Name)), textWidth: 240),
                    Kit.Field(Of, FieldOf(nameof(AppProfile.ProcessNames))),
                    .. two.Rows,
                    .. three.Rows,
                ])
            {
                Caption = () => Of(Host.Settings).ToString(),
                Side = remove,
            },
            .. Kit.Tuning(_memory, $"{TuningPlace}{index}", () => GestureTuning.ForApp(Of, Host.Settings)),
        ];

        // 登録が減った直後に、消える前の入力欄が確定しても落ちないようにする。
        AppProfile Of(AppSettings s) => s.AppProfiles.ElementAtOrDefault(index) ?? new AppProfile();

        static SettingField FieldOf(string name) => SettingField.Of(typeof(AppProfile), name);

        Note? Warning() =>
            SettingsEdits.AppWarning(Of(Host.Settings), Host.SharingWithWindows, Host.WindowsTouchpad) is { } text ? new Note(text, Warning: true) : null;

        // 「変える」のスイッチと、オンの間だけ下に出す行。
        (IReadOnlyList<RowBlock> Rows, ChoicePart Mode) PinchRows(string change, Func<AppProfile, bool> changed, Func<AppProfile, PinchGestureSettings> pinch)
        {
            PinchGestureSettings Pinch(AppSettings s) => pinch(Of(s));
            PinchGestureSettings Now() => Pinch(Host.Settings);
            RowBlock Inner(RowBlock row, Func<bool> when)
            {
                row.Indent = 24;
                row.When = () => changed(Of(Host.Settings)) && when();
                return row;
            }

            static SettingField PinchField(string name) => SettingField.Of(typeof(PinchGestureSettings), name);
            var sensitivity = PinchField(nameof(PinchGestureSettings.Sensitivity));
            var mode = Inner(Kit.Field(Pinch, PinchField(nameof(PinchGestureSettings.Mode))), () => Now().Enabled);
            return (
                [
                    Kit.Field(Of, FieldOf(change)),
                    Inner(
                        Kit.Switch(
                            PinchField(nameof(PinchGestureSettings.Enabled)).Label,
                            s => Pinch(s).Enabled,
                            (s, on) => Pinch(s).Enabled = on,
                            () => new Note("オフにすると、このアプリを使っている間は、ピンチしても何も起きません。")),
                        () => true),
                    mode,
                    Inner(Kit.Slide(sensitivity.Label, Pinch, sensitivity.Name, sensitivity.Help), () => Now() is { Enabled: true, Mode: not ZoomMode.Disabled }),
                ],
                mode.AllParts().OfType<ChoicePart>().Single());
        }
    }
}
