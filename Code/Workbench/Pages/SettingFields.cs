// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench.Commands;
using Fluxion.Workbench.Interface;
using Fluxion.Workbench.Look;
using Fluxion.Workbench.Settings;

namespace Fluxion.Workbench.Pages;

/// <summary>Draws the field of a setting, on the page of the settings and wherever else one is to be chosen: as a plugin draws it (<see cref="SettingFieldAttribute"/>), where one does,
/// else as its shape asks.
/// <code>if (Shell.Settings.Find(Looks.ThemeSetting) is { } theme) Shell.SettingFields.Draw(ui, theme);</code></summary>
public sealed class SettingFields
{
    /// <summary>The accents offered beside the one the theme comes with.</summary>
    private static readonly Color[] Accents = [Color.Hex(0xFF9B57), Color.Hex(0x94A8FF), Color.Hex(0xF57FB0), Color.Hex(0xA2C63C), Color.Hex(0xE8E8E8)];

    private readonly Shell _shell;
    private readonly RowObjects<SettingFieldAttribute, SettingDrawer> _ofPlugins;
    private readonly RowObjects<SettingHintAttribute, Func<string?>> _hints;
    /// <summary>Those of the workbench's own settings that want more than the field of their shape, by the setting's id.</summary>
    private readonly Dictionary<string, SettingDrawer> _own;

    internal SettingFields(Shell shell)
    {
        (_shell, _ofPlugins, _hints) = (shell, new(shell.Editor), new(shell.Editor));
        _own = new()
        {
            [Looks.ThemeSetting] = (ui, setting, place) => OneOf(ui, (Setting<string>)setting, place, _shell.Looks.All),
            [Keys.SetSetting] = (ui, setting, place) => OneOf(ui, (Setting<string>)setting, place, _shell.Keys.All),
            [Looks.AccentSetting] = (ui, setting, place) => Accent(ui, (Setting<string>)setting, place),
            [Shell.LanguageSetting] = (ui, setting, place) => Language(ui, (Setting<string>)setting, place),
        };
    }

    /// <summary>The languages there are words in, each by its own name: a row of the kind "words" for each.</summary>
    internal (string Id, string Name)[] Languages => [.. _shell.Editor.Rows<WordsAttribute>().Select(row => (Id: row.Text("language") ?? "", Name: row.Text("title") ?? row.Text("language") ?? ""))
        .Where(each => each.Id.Length > 0).DistinctBy(each => each.Id)];

    /// <summary>The field that is drawn now has room for the value only: what else a plugin offers with it is left out.</summary>
    public bool IsValueAlone { get; private set; }

    /// <summary>Draws it in the room there is, without its name.</summary>
    public void Draw(PanelUi ui, Setting setting, SettingPlace place = SettingPlace.User, bool valueAlone = false)
    {
        using var scope = ui.Scope(setting.Id);
        IsValueAlone = valueAlone;
        foreach (var draw in (SettingDrawer?[])[OfPlugin(setting), _own.GetValueOrDefault(setting.Id)])
            if (draw is not null && ui.Guarded(draw, "drawing the field of a setting", each => draw(each, setting, place))) return;
        DrawByShape(ui, setting, place);
    }

    /// <summary>What is used while a setting is empty.</summary>
    internal string? HintOf(Setting setting)
    {
        if (RowFor<SettingHintAttribute>(setting) is not { } row || _hints.Of(row) is not { } ask) return null;
        return PluginCalls.Ask(ask, "saying what is used while a setting is empty", null, ask);
    }

    private PluginRow? RowFor<T>(Setting setting) where T : RowAttribute =>
        _shell.Editor.Rows<T>().FirstOrDefault(row => CommandTable.Whole(row, row.Text("setting") ?? "") == setting.Id);

    private SettingDrawer? OfPlugin(Setting setting) => RowFor<SettingFieldAttribute>(setting) is { } row ? _ofPlugins.Of(row) : null;

    private void DrawByShape(PanelUi ui, Setting setting, SettingPlace place)
    {
        var (least, most) = setting.Range;
        var isRange = !double.IsInfinity(least) && !double.IsInfinity(most);
        var look = new NumberLook { Least = least, Most = most, Step = setting.Step > 0 ? setting.Step : setting.Shape == SettingShape.Whole ? 1 : 0, Unit = setting.Unit };
        switch (setting)
        {
            case Setting<bool> on:
            {
                var value = on.Value;
                if (setting.Says is null ? ui.OnOff("value", ref value) : ui.Switch("value", ref value)) on.Set(value, place);
                if (setting.Says is { } says) ui.Paragraph(says);
                break;
            }
            case Setting<int> whole:
            {
                double value = whole.Value;
                if (isRange ? ui.Slider("value", ref value, least, most, look) : ui.Number("value", ref value, look)) whole.Set((int)Math.Round(value), place);
                break;
            }
            case Setting<double> number:
            {
                var value = number.Value;
                if (isRange ? ui.Slider("value", ref value, least, most, look) : ui.Number("value", ref value, look)) number.Set(value, place);
                break;
            }
            case Setting<Color> color:
            {
                var value = color.Value;
                if (ui.ColorField("value", ref value)) color.Set(value, place);
                break;
            }
            case Setting<string> { Choices.Count: 0 } text:
            {
                var value = text.Value;
                if (ui.TextField("value", ref value, new() { Hint = HintOf(setting) })) text.Set(value, place);
                if (setting.Shape is SettingShape.File or SettingShape.Folder && ui.Tool("choose", Icons.FolderOpen, raised: true, tip: _shell.Words[setting.Shape == SettingShape.Folder ? "fluxion.settings.choose-folder" : "fluxion.settings.choose-file"])) _ = Choose(text, HintOf(setting), place);
                break;
            }
            default:
            {
                var names = setting.Choices;
                var now = setting switch { Setting<string> text => text.Value, _ => "" };
                var chosen = names.ToList().FindIndex(choice => choice.Name.Equals(now, StringComparison.OrdinalIgnoreCase));
                if (setting.AsButtons ? ui.OneOfFew("value", ref chosen, [.. names.Select(choice => choice.Title)]) : ui.Choice("value", ref chosen, [.. names.Select(choice => choice.Title)])) _shell.Settings.Set(setting, names[chosen].Name, place);
                break;
            }
        }
    }

    /// <summary>Has the system's dialog choose the file or folder, beginning where the one there is stands.</summary>
    private async Task Choose(Setting<string> setting, string? used, SettingPlace place)
    {
        var isFolder = setting.Shape == SettingShape.Folder;
        var now = setting.Value.Length > 0 ? setting.Value : used;
        var folder = isFolder ? now : Path.GetDirectoryName(now);
        if (await _shell.AskFiles(new Platform.DialogOptions { Folder = isFolder, Title = setting.Title, InitialFolder = Directory.Exists(folder) ? folder : null }) is [var chosen, ..]) setting.Set(chosen, place);
    }

    /// <summary>A setting that names one of the plugins' rows.</summary>
    private void OneOf(PanelUi ui, Setting<string> setting, SettingPlace place, IEnumerable<PluginRow> rows)
    {
        var all = rows.OrderBy(row => row.Order).ToArray();
        var chosen = Array.FindIndex(all, row => row.Id == setting.Value);
        if (ui.Choice("value", ref chosen, [.. all.Select(row => row.Title(_shell.Words))])) setting.Set(all[chosen].Id, place);
    }

    private void Language(PanelUi ui, Setting<string> setting, SettingPlace place)
    {
        var chosen = Array.FindIndex(Languages, each => each.Id == setting.Value);
        if (ui.Choice("value", ref chosen, [.. Languages.Select(each => each.Name)])) setting.Set(Languages[chosen].Id, place);
    }

    private void Accent(PanelUi ui, Setting<string> setting, SettingPlace place)
    {
        var (now, own) = (_shell.Looks.Theme.Accent, _shell.Looks.AsItComes.Accent);
        using (ui.Row(gap: 0, grow: false))
        {
            if (ui.Swatch("own", own, now.ToHex() == own.ToHex())) setting.Set("", place);
            foreach (var color in Accents)
                if (ui.Swatch(color.ToHex(), color, now.ToHex() == color.ToHex())) setting.Set(color.ToHex(), place);
        }
        ui.Space(4);
        if (ui.ColorButton("other", _shell.Words["fluxion.settings.other"], ref now)) setting.Set(now.ToHex(), place);
    }
}
