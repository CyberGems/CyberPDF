using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class SettingsDialogSearchTests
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

    private static void WithDialog(Action<SettingsDialog, AppSettings> test)
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            var previousTint = Theme.CurrentTint;
            var previousIntensity = Theme.CurrentIntensity;
            try
            {
                Strings.Current = Languages.English;
                Theme.Apply(AppTheme.Default, AccentTints.Cyan, AccentTints.DefaultIntensity);
                var settings = new AppSettings { Language = "en" };
                using var dialog = new SettingsDialog(
                    settings,
                    theme =>
                    {
                        settings.Theme = theme;
                        Theme.Apply(theme, settings.AccentTint, settings.ColorIntensity);
                    },
                    tint =>
                    {
                        settings.AccentTint = tint;
                        Theme.Apply(settings.Theme, tint, settings.ColorIntensity);
                    },
                    language =>
                    {
                        settings.Language = language.Code;
                        Strings.Current = language;
                    },
                    () => { });
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-4000, -4000);
                dialog.Show();
                Application.DoEvents();
                test(dialog, settings);
                if (!dialog.IsDisposed)
                {
                    dialog.Close();
                    Application.DoEvents();
                }
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme, previousTint, previousIntensity);
            }
        });
    }

    private static void Click(Control control)
    {
        typeof(Control)
            .GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, [EventArgs.Empty]);
        Application.DoEvents();
    }

    [Fact]
    public void OpeningFocusesSearchFieldAndCtrlFSelectsCurrentQuery()
    {
        WithDialog((dialog, _) =>
        {
            Assert.True(dialog.SearchField.Focused);
            Assert.Equal("Search settings", dialog.SearchField.AccessibleName);
            Assert.Equal("Search settings…", dialog.SearchField.CueText);
            Assert.Equal("Clear search", dialog.SearchClearButton.AccessibleName);

            dialog.SearchField.Text = "theme";
            Application.DoEvents();
            dialog.SearchField.Select(0, 0);
            Assert.True(dialog.HandleCommandKey(Keys.Control | Keys.F));
            Assert.Equal(dialog.SearchField.TextLength, dialog.SearchField.SelectionLength);

            dialog.SearchField.Text = string.Empty;
            Application.DoEvents();
            var restore = dialog.MainControlForEntryForTest("general.restoreSession");
            Assert.NotNull(restore);
            restore!.Focus();
            Application.DoEvents();
            Assert.False(dialog.SearchField.Focused);

            Assert.True(dialog.HandleCommandKey(Keys.Control | Keys.F));
            Assert.True(dialog.SearchField.Focused);
        });
    }

    [Fact]
    public void TypingSearchMatchesAcrossSectionsAndActivatingRevealsRealControl()
    {
        WithDialog((dialog, _) =>
        {
            dialog.SearchField.Text = "language";
            Application.DoEvents();

            Assert.True(dialog.SearchActive);
            Assert.True(dialog.ResultsPanelVisible);
            Assert.False(dialog.BodyPanelVisible);
            Assert.Equal(2, dialog.SearchResults.Count);
            Assert.Contains(dialog.SearchResults, entry => entry.Id == "general.welcomeGuide" && entry.Section == 0);
            var languageEntry = dialog.SearchResults.Single(entry => entry.Id == "general.language");
            Assert.Equal(0, languageEntry.Section);
            Assert.Equal("2 settings match", dialog.SearchStatusLabel.Text);
            Assert.True(dialog.SearchClearButton.Visible);

            dialog.ResultsView.SelectedIndex = dialog.SearchResults.ToList().IndexOf(languageEntry);
            Assert.True(dialog.ActivateSelectedSearchResult());

            Assert.False(dialog.SearchActive);
            Assert.Equal(0, dialog.ActiveSection);
            Assert.Equal(string.Empty, dialog.SearchField.Text);
            Assert.True(dialog.BodyPanelVisible);
            Assert.False(dialog.ResultsPanelVisible);
            Assert.Equal(string.Empty, dialog.SearchStatusLabel.Text);
            var target = dialog.MainControlForEntryForTest("general.language");
            Assert.NotNull(target);
            Assert.True(target!.Focused);
        });
    }

    [Fact]
    public void NoResultsShowsCountAndMessageAndClearRestoresPreviousSection()
    {
        WithDialog((dialog, _) =>
        {
            dialog.SetActiveSectionForTest(2);
            Assert.Equal(2, dialog.ActiveSection);

            dialog.SearchField.Text = "zzzznotasetting";
            Application.DoEvents();

            Assert.True(dialog.SearchActive);
            Assert.Empty(dialog.SearchResults);
            Assert.Equal("0 settings match", dialog.SearchStatusLabel.Text);
            Assert.Equal("No settings match your search.", dialog.SearchEmptyLabel.Text);
            Assert.True(dialog.SearchEmptyLabel.Visible);
            Assert.False(dialog.ResultsView.Visible);
            Assert.True(dialog.SearchClearButton.Visible);

            Click(dialog.SearchClearButton);

            Assert.False(dialog.SearchActive);
            Assert.Equal(string.Empty, dialog.SearchField.Text);
            Assert.False(dialog.SearchClearButton.Visible);
            Assert.Equal(2, dialog.ActiveSection);
            Assert.True(dialog.BodyPanelVisible);
            Assert.False(dialog.ResultsPanelVisible);
            Assert.Equal(string.Empty, dialog.SearchStatusLabel.Text);
            Assert.False(dialog.SearchEmptyLabel.Visible);
            Assert.True(dialog.SearchField.Focused);
        });
    }

    [Fact]
    public void WhitespaceQueryKeepsNormalViewAndEscapeLayersClearThenClose()
    {
        WithDialog((dialog, _) =>
        {
            dialog.SearchField.Text = "   ";
            Application.DoEvents();
            Assert.False(dialog.SearchActive);
            Assert.True(dialog.BodyPanelVisible);
            Assert.False(dialog.ResultsPanelVisible);
            Assert.True(dialog.SearchClearButton.Visible);

            Assert.True(dialog.HandleDialogKeyDown(Keys.Escape));
            Assert.True(dialog.Visible);
            Assert.Equal(string.Empty, dialog.SearchField.Text);
            Assert.False(dialog.SearchClearButton.Visible);
            Assert.True(dialog.SearchField.Focused);

            Assert.True(dialog.HandleDialogKeyDown(Keys.Escape));
            Application.DoEvents();
            Assert.False(dialog.Visible);
        });
    }

    [Fact]
    public void DialogKeyOverridesRouteSearchShortcuts()
    {
        WithDialog((dialog, _) =>
        {
            var processCmdKey = typeof(SettingsDialog)
                .GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var onKeyDown = typeof(SettingsDialog)
                .GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!;

            dialog.SearchField.Text = "toggle between";
            Application.DoEvents();
            dialog.SearchField.Select(0, 0);
            Assert.True((bool)processCmdKey.Invoke(dialog, [new Message(), Keys.Control | Keys.F])!);
            Assert.Equal(dialog.SearchField.TextLength, dialog.SearchField.SelectionLength);

            Assert.True((bool)processCmdKey.Invoke(dialog, [new Message(), Keys.Enter])!);
            Assert.False(dialog.SearchActive);
            Assert.Equal(1, dialog.ActiveSection);
            Assert.Equal(string.Empty, dialog.SearchField.Text);

            dialog.SearchField.Text = "theme";
            Application.DoEvents();
            onKeyDown.Invoke(dialog, [new KeyEventArgs(Keys.Escape)]);
            Assert.True(dialog.Visible);
            Assert.Equal(string.Empty, dialog.SearchField.Text);
            onKeyDown.Invoke(dialog, [new KeyEventArgs(Keys.Escape)]);
            Application.DoEvents();
            Assert.False(dialog.Visible);
        });
    }

    [Fact]
    public void ArrowKeysAndEnterActivateTheSelectedResult()
    {
        WithDialog((dialog, _) =>
        {
            dialog.SearchField.Text = "toggle between";
            Application.DoEvents();
            Assert.Single(dialog.SearchResults);
            Assert.Equal("appearance.theme", dialog.SearchResults[0].Id);

            Assert.True(dialog.HandleCommandKey(Keys.Down));
            Assert.True(dialog.HandleCommandKey(Keys.Up));
            Assert.True(dialog.HandleCommandKey(Keys.Enter));

            Assert.False(dialog.SearchActive);
            Assert.Equal(1, dialog.ActiveSection);
            var target = dialog.MainControlForEntryForTest("appearance.theme");
            Assert.NotNull(target);
            Assert.True(target!.Focused);
        });
    }

    [Fact]
    public void LanguageChangeUpdatesSearchCopyAndRequeriesCurrentLanguage()
    {
        WithDialog((dialog, _) =>
        {
            dialog.SearchField.Text = "language";
            Application.DoEvents();
            Assert.NotEmpty(dialog.SearchResults);

            dialog.SelectLanguageForTest(Languages.Spanish);
            Application.DoEvents();

            Assert.Equal("Buscar ajustes", dialog.SearchField.AccessibleName);
            Assert.Equal("Buscar ajustes…", dialog.SearchField.CueText);
            Assert.Equal("Limpiar búsqueda", dialog.SearchClearButton.AccessibleName);
            Assert.Equal("0 ajustes coinciden", dialog.SearchStatusLabel.Text);
            Assert.Equal("Ningún ajuste coincide con tu búsqueda.", dialog.SearchEmptyLabel.Text);
            Assert.Empty(dialog.SearchResults);

            dialog.SearchField.Text = "idioma";
            Application.DoEvents();
            Assert.Contains(dialog.SearchResults, entry => entry.Id == "general.language");
            Assert.Contains(dialog.SearchResults, entry => entry.Id == "general.welcomeGuide");
            Assert.Equal("2 ajustes coinciden", dialog.SearchStatusLabel.Text);
        });
    }

    [Fact]
    public void WelcomeGuideButtonClosesSettingsAndRequestsReplay()
    {
        WithDialog((dialog, _) =>
        {
            var button = dialog.MainControlForEntryForTest("general.welcomeGuide");
            Assert.NotNull(button);
            Assert.Equal("Show quick setup", button!.AccessibleName);

            Click(button);

            Assert.True(dialog.ReplayOnboardingRequested);
            Assert.True(dialog.IsDisposed);
        });
    }

    [Fact]
    public void SearchSurfaceUsesThemeTokensInAllThemes()
    {
        WithDialog((dialog, _) =>
        {
            dialog.SearchField.Text = "theme";
            Application.DoEvents();

            foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
            {
                Theme.Apply(theme, AccentTints.Cyan);
                dialog.RefreshContentForTest();

                Assert.Equal(Theme.Canvas, dialog.SearchHost.BackColor);
                Assert.Equal(Theme.Canvas, dialog.SearchField.BackColor);
                Assert.Equal(Theme.Text, dialog.SearchField.ForeColor);
                Assert.Equal(Theme.Canvas, dialog.SearchClearButton.BackColor);
                Assert.Equal(Theme.Bg, dialog.ResultsPanel.BackColor);
                Assert.Equal(Theme.Bg, dialog.ResultsView.BackColor);
                Assert.Equal(Theme.TextMuted, dialog.SearchStatusLabel.ForeColor);
                Assert.Equal(Theme.TextMuted, dialog.SearchEmptyLabel.ForeColor);

                using var bitmap = new Bitmap(dialog.ResultsView.Width, dialog.ResultsView.Height);
                dialog.ResultsView.DrawToBitmap(bitmap, dialog.ResultsView.ClientRectangle);
                Assert.True(bitmap.Width > 0 && bitmap.Height > 0);
            }
        });
    }
}
