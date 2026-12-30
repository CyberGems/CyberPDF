using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class KeyboardShortcutsSheetTests
{
    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    [Fact]
    public void BuildGroupsCoverEveryFixedShortcutOnce()
    {
        var previous = Strings.Current;
        try
        {
            Strings.Current = Languages.English;
            var groups = KeyboardShortcutsSheet.Build();

            Assert.Equal(["general", "navigation", "tools", "search", "dialogs"], groups.Select(group => group.Id));
            Assert.DoesNotContain(groups, group => group.Id == "global");

            var entries = groups.SelectMany(group => group.Entries).ToArray();
            Assert.NotEmpty(entries);
            Assert.Equal(entries.Length, entries.Select(entry => entry.Id).Distinct(StringComparer.Ordinal).Count());
            Assert.All(entries, entry =>
            {
                Assert.False(string.IsNullOrWhiteSpace(entry.Label));
                Assert.DoesNotContain("{", entry.Label);
                Assert.NotEmpty(entry.Chords);
                Assert.All(entry.Chords, chord => Assert.False(string.IsNullOrWhiteSpace(chord)));
            });

            var byId = entries.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
            Assert.Equal(["Ctrl+/"], byId["shortcuts"].Chords);
            Assert.Equal(["Ctrl+Shift+T"], byId["reopen-tab"].Chords);
            Assert.Equal(["Ctrl+Shift+Tab"], byId["previous-tab"].Chords);
            Assert.Equal(["F11"], byId["fullscreen"].Chords);
            Assert.Equal(["Ctrl+Wheel"], byId["zoom-wheel"].Chords);
            Assert.Equal(["Shift+Wheel"], byId["scroll-horizontal"].Chords);
            Assert.Equal(["Enter", "Shift+Enter"], byId["search-field-enter"].Chords);
            Assert.Equal(["Ctrl+O"], byId["open"].Chords);
            Assert.Equal(["Esc"], byId["clear"].Chords);
            Assert.Equal(["PageUp", "PageDown"], byId["scroll"].Chords);
        }
        finally
        {
            Strings.Current = previous;
        }
    }

    [Fact]
    public void BuildLocalizesEveryGroupAndLabelInAllSixLanguages()
    {
        var previous = Strings.Current;
        try
        {
            foreach (var language in Languages.All)
            {
                Strings.Current = language;
                var groups = KeyboardShortcutsSheet.Build();
                Assert.Equal(5, groups.Count);
                Assert.All(groups, group =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(group.Label));
                    Assert.DoesNotContain("{", group.Label);
                    Assert.All(group.Entries, entry =>
                    {
                        Assert.False(string.IsNullOrWhiteSpace(entry.Label));
                        Assert.DoesNotContain("{", entry.Label);
                    });
                });
            }
        }
        finally
        {
            Strings.Current = previous;
        }
    }

    [Fact]
    public void FilterMatchesAccentInsensitivelyAcrossLabelsAndChords()
    {
        var previous = Strings.Current;
        try
        {
            Strings.Current = Languages.Spanish;
            var groups = KeyboardShortcutsSheet.Build();

            var accentlessGroup = KeyboardShortcutsSheet.Filter(groups, "busqueda");
            Assert.Single(accentlessGroup);
            Assert.Equal("search", accentlessGroup[0].Id);

            var navigation = KeyboardShortcutsSheet.Filter(groups, "navegacion");
            Assert.Single(navigation);
            Assert.Equal("navigation", navigation[0].Id);

            var chord = KeyboardShortcutsSheet.Filter(groups, "ctrl+o");
            var entry = Assert.Single(chord.SelectMany(group => group.Entries));
            Assert.Equal("open", entry.Id);

            Assert.Empty(KeyboardShortcutsSheet.Filter(groups, "zzzz-no-match"));
            Assert.Equal(groups, KeyboardShortcutsSheet.Filter(groups, "   "));
        }
        finally
        {
            Strings.Current = previous;
        }
    }

    [Fact]
    public void DialogSearchesWithThemedFieldAndEscapeLayersClearThenClose()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            var previousTint = Theme.CurrentTint;
            try
            {
                Strings.Current = Languages.English;
                Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                using var dialog = new KeyboardShortcutsDialog
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                };
                dialog.Show();
                Application.DoEvents();

                Assert.Equal("Keyboard shortcuts", dialog.Text);
                Assert.Equal(AccessibleRole.Dialog, dialog.AccessibleRole);
                Assert.IsType<UndoableTextBox>(dialog.SearchField);
                Assert.True(dialog.SearchField.Focused);
                Assert.Equal("Search keyboard shortcuts...", dialog.SearchField.CueText);
                Assert.Equal("Search keyboard shortcuts...", dialog.SearchField.AccessibleName);
                Assert.True(dialog.VisibleGroups.Count == 5);

                dialog.SearchField.Text = "zoom";
                Application.DoEvents();
                var filtered = Assert.Single(dialog.VisibleGroups);
                Assert.Equal("navigation", filtered.Id);
                Assert.Equal(["zoom-in", "zoom-out", "zoom-wheel"], filtered.Entries.Select(entry => entry.Id));

                dialog.SearchField.Text = "zzzz-no-match";
                Application.DoEvents();
                Assert.Empty(dialog.VisibleGroups);

                dialog.SearchField.Text = "zoom";
                Application.DoEvents();
                Assert.True(dialog.HandleDialogKeyDown(Keys.Escape));
                Assert.True(dialog.Visible);
                Assert.Equal(string.Empty, dialog.SearchField.Text);
                Assert.Equal(5, dialog.VisibleGroups.Count);
                Assert.True(dialog.SearchField.Focused);

                Assert.True(dialog.HandleDialogKeyDown(Keys.Escape));
                Application.DoEvents();
                Assert.False(dialog.Visible);
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme, previousTint);
            }
        });
    }

    [Fact]
    public void DialogFollowsTheThemePalette()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            var previousTint = Theme.CurrentTint;
            try
            {
                Strings.Current = Languages.English;
                foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var dialog = new KeyboardShortcutsDialog();
                    Assert.Equal(Theme.Bg.ToArgb(), dialog.BackColor.ToArgb());
                    Assert.Equal(Theme.Canvas.ToArgb(), dialog.SearchField.BackColor.ToArgb());
                    Assert.Equal(Theme.Text.ToArgb(), dialog.SearchField.ForeColor.ToArgb());
                }
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme, previousTint);
            }
        });
    }
}
