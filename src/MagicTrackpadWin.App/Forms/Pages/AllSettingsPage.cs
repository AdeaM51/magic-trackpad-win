using MagicTrackpadWin.App.Forms.Ui;
using MagicTrackpadWin.Core.Config;
using MagicTrackpadWin.Core.Ui;

namespace MagicTrackpadWin.App.Forms.Pages;

/// <summary>「すべての項目」の画面。分類を選んで、設定の値をそのまま変える。行は、設定の項目から自動で作る。</summary>
internal sealed class AllSettingsPage : Page
{
    private readonly PageMemory _memory;
    private readonly TouchSizes _sizes = new();

    public AllSettingsPage(IShell shell, PageMemory memory)
        : base(shell)
    {
        _memory = memory;
        var sections = SettingSections.All;
        var pick = new ChoicePart(shell.Style, "分類", [.. sections.Select(x => new Choice(x.Title, x.Title))], () => sections.ToList().IndexOf(Now), i => Show(sections[i]));
        Main.Add(
            Kit.Title("すべての項目", pick),
            Kit.Lead("細かい値をそのまま変えられます。ふだんは「ジェスチャ」で十分です。"),
            new SlotBlock(shell.Style, () => Now.Title, Groups));
    }

    private SettingSection Now => _memory.Section ?? SettingSections.All[0];

    public override void ShowTouch()
    {
        if (Now.Owner(Host.Settings) is PalmRejectionSettings && _sizes.Update(Host.EngineHost.LastFrame))
        {
            Main.Arrange(); // 文の幅が変わる
        }
    }

    private void Show(SettingSection section)
    {
        _memory.Section = section;
        Shell.Turn();
        Main.Sync();
        Main.ScrollToTop();
    }

    private IReadOnlyList<Block> Groups()
    {
        var groups = Now.Groups();
        int unit = Kit.UnitWidth(groups.SelectMany(g => g.Fields));
        return [.. groups.Select(g => new Group(Shell.Style, g.Title, [.. g.Fields.SelectMany(f => Rows(g, f, unit))]) { Note = () => g.Note })];
    }

    private IEnumerable<RowBlock> Rows(SettingGroup group, SettingField field, int unitWidth)
    {
        yield return Kit.Field(group.Owner, field, unitWidth: unitWidth);
        if (field.Name == nameof(PalmRejectionSettings.MaxTouchMajor))
        {
            yield return new Row(Shell.Style, "いま触れている指の大きさ", [new Piece(() => _sizes.Text)])
            {
                Indent = 24,
                Note = () => new Note("触れている間は左の指から順に、離したあとはいちばん大きかった値を出します。"),
            };
        }
    }
}
