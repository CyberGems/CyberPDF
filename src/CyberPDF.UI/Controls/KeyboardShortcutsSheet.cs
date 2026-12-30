using System.Globalization;
using System.Text;
using CyberPDF.Common.I18n;

namespace CyberPDF.UI.Controls;

internal sealed record ShortcutEntry(string Id, string Label, IReadOnlyList<string> Chords);

internal sealed record ShortcutGroup(string Id, string Label, IReadOnlyList<ShortcutEntry> Entries);

/// <summary>
/// Single source for the in-app keyboard shortcuts sheet. Fixed combinations
/// mirror <see cref="MainWindow"/>'s key dispatcher and <see cref="PageViewer"/>;
/// CyberPDF registers no global hotkeys, so the list has no global group.
/// </summary>
internal static class KeyboardShortcutsSheet
{
    internal static IReadOnlyList<ShortcutGroup> Build()
    {
        return new[]
        {
            new ShortcutGroup("general", Strings.Get("ShortcutsGroupGeneral"), new[]
            {
                Entry("open", Strings.Get("OpenFile"), "Ctrl+O"),
                Entry("save-as", Strings.Get("SaveAs"), "Ctrl+S"),
                Entry("extract-pages", Strings.Get("ExtractPages"), "Ctrl+E"),
                Entry("print", Strings.Get("Print"), "Ctrl+P"),
                Entry("properties", Strings.Get("DocumentProperties"), "Ctrl+D"),
                Entry("reload", Strings.Get("ReloadDocument"), "F5"),
                Entry("settings", Strings.Get("Settings"), "Ctrl+,"),
                Entry("about", Strings.Get("AboutTitle"), "F1"),
                Entry("theme", Strings.Get("ChangeTheme"), "Alt+T"),
                Entry("dark-page", Strings.Get("DarkPageMode"), "Alt+N"),
                Entry("more", Strings.Get("MoreOptions"), "Alt+M"),
                Entry("fullscreen", Strings.Get("ShortcutsFullscreen"), "F11"),
                Entry("shortcuts", Strings.Get("ShortcutsSheetTitle"), "Ctrl+/")
            }),
            new ShortcutGroup("navigation", Strings.Get("ShortcutsGroupNavigation"), new[]
            {
                Entry("zoom-in", Strings.Get("ZoomIn"), "Ctrl++"),
                Entry("zoom-out", Strings.Get("ZoomOut"), "Ctrl+-"),
                Entry("zoom-reset", Strings.Get("ZoomReset"), "Ctrl+0"),
                Entry("fit-width", Strings.Get("FitWidth"), "Alt+W"),
                Entry("fit-page", Strings.Get("FitPage"), "Alt+P"),
                Entry("go-to-page", Strings.Get("GoToPage"), "Ctrl+G"),
                Entry("new-tab", Strings.Get("NewTabTitle"), "Ctrl+T"),
                Entry("next-tab", Strings.Get("ShortcutsNextTab"), "Ctrl+Tab"),
                Entry("previous-tab", Strings.Get("ShortcutsPreviousTab"), "Ctrl+Shift+Tab"),
                Entry("reopen-tab", Strings.Get("TabsReopen"), "Ctrl+Shift+T"),
                Entry("close-tab", Strings.Get("ShortcutsCloseTabWindow"), "Ctrl+W"),
                Entry("zoom-wheel", Strings.Get("ShortcutsZoomWheel"), "Ctrl+Wheel"),
                Entry("scroll-horizontal", Strings.Get("ShortcutsScrollHorizontal"), "Shift+Wheel"),
                Entry("side-panel", Strings.Get("ToggleSidePanel"), "F4"),
                Entry("scroll", Strings.Get("ShortcutsScrollPage"), "PageUp", "PageDown"),
                Entry("first-last", Strings.Get("ShortcutsFirstLastPage"), "Home", "End")
            }),
            new ShortcutGroup("tools", Strings.Get("ShortcutsGroupTools"), new[]
            {
                Entry("hand", Strings.Get("HandTool"), "Alt+H"),
                Entry("select", Strings.Get("SelectTool"), "Alt+S"),
                Entry("highlight", Strings.Get("Highlight"), "Alt+L"),
                Entry("bookmark", Strings.Get("ShortcutsToggleBookmark"), "Ctrl+B"),
                Entry("copy", Strings.Get("Copy"), "Ctrl+C"),
                Entry("select-all", Strings.Get("SelectAll"), "Ctrl+A"),
                Entry("rotate-right", Strings.Get("RotateRight"), "Ctrl+R"),
                Entry("rotate-left", Strings.Get("RotateLeft"), "Alt+R"),
                Entry("undo-page-edit", Strings.Get("ShortcutsUndoPageEdit"), "Ctrl+Z"),
                Entry("redo-page-edit", Strings.Get("ShortcutsRedoPageEdit"), "Ctrl+Shift+Z", "Ctrl+Y")
            }),
            new ShortcutGroup("search", Strings.Get("ShortcutsGroupSearch"), new[]
            {
                Entry("find", Strings.Get("Search"), "Ctrl+F"),
                Entry("search-field-enter", Strings.Get("ShortcutsSearchFieldNavigate"), "Enter", "Shift+Enter"),
                Entry("next-match", Strings.Get("SearchNext"), "F3"),
                Entry("previous-match", Strings.Get("SearchPrevious"), "Shift+F3"),
                Entry("clear", Strings.Get("SearchClear"), "Esc")
            }),
            new ShortcutGroup("dialogs", Strings.Get("ShortcutsGroupDialogs"), new[]
            {
                Entry("close-layer", Strings.Get("ShortcutsCloseLayer"), "Esc"),
                Entry("focus", Strings.Get("ShortcutsMoveFocus"), "Tab", "Shift+Tab"),
                Entry("default-action", Strings.Get("ShortcutsDefaultAction"), "Enter"),
                Entry("menu-navigate", Strings.Get("ShortcutsMenuNavigate"), "↑", "↓", "←", "→"),
                Entry("menu-activate", Strings.Get("ShortcutsMenuActivate"), "Enter", "Space")
            })
        };
    }

    internal static IReadOnlyList<ShortcutGroup> Filter(IReadOnlyList<ShortcutGroup> groups, string? query)
    {
        var needle = Normalize(query);
        if (needle.Length == 0) return groups;

        var filtered = new List<ShortcutGroup>();
        foreach (var group in groups)
        {
            if (Normalize(group.Label).Contains(needle, StringComparison.Ordinal))
            {
                filtered.Add(group);
                continue;
            }

            var entries = group.Entries.Where(entry =>
                Normalize(entry.Label).Contains(needle, StringComparison.Ordinal)
                || entry.Chords.Any(chord => Normalize(chord).Contains(needle, StringComparison.Ordinal))).ToArray();
            if (entries.Length > 0)
            {
                filtered.Add(group with { Entries = entries });
            }
        }

        return filtered;
    }

    internal static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var rune in decomposed.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(rune.ToString().ToLowerInvariant());
        }
        return builder.ToString();
    }

    private static ShortcutEntry Entry(string id, string label, params string[] chords) =>
        new(id, label, chords);
}
