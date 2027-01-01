using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// Guards the unified appearance picker in Settings and in the welcome guide:
/// one shared card with the theme row on top and the tint row below, standard
/// titles and helpers, ten colour-only swatches with localized tooltip and
/// accessible name, and theme cards announced with their visible caption.
/// </summary>
public sealed class AppearancePickerTests
{
    private static readonly string[] CanonicalTintOrder =
    [
        AccentTints.Cyan,
        AccentTints.Blue,
        AccentTints.Violet,
        AccentTints.Pink,
        AccentTints.Rose,
        AccentTints.Red,
        AccentTints.Coral,
        AccentTints.Amber,
        AccentTints.Green,
        AccentTints.Silver,
    ];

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

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    private static string LabelText(Control root, string key)
    {
        var labels = Field<IEnumerable>(root, "_localizedLabels");
        foreach (var entry in labels)
        {
            var fields = entry!.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var label = fields.First(f => f.FieldType == typeof(Label)).GetValue(entry) as Label;
            var entryKey = fields.First(f => f.FieldType == typeof(string)).GetValue(entry) as string;
            if (entryKey == key && label is not null)
            {
                return label.Text;
            }
        }
        throw new InvalidOperationException($"No localized label registered for key {key}");
    }

    private static void WithSettingsDialog(
        Action<SettingsDialog, AppSettings> test,
        Action<int>? onIntensityPreview = null,
        Action<int>? onIntensityChanged = null)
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
                    () => { },
                    null,
                    onIntensityPreview ?? (intensity => Theme.Apply(Theme.CurrentTheme, Theme.CurrentTint, intensity)),
                    onIntensityChanged ?? (intensity => Theme.Apply(Theme.CurrentTheme, Theme.CurrentTint, intensity)));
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

    [Fact]
    public void SettingsUsesOneCardWithStandardCopyAndTenTooltipSwatches()
    {
        WithSettingsDialog((dialog, _) =>
        {
            dialog.SetActiveSectionForTest(1);
            Application.DoEvents();

            Assert.Equal("Interface Theme", LabelText(dialog, "Theme"));
            Assert.Equal("Toggle between CyberPDF, Gray and Light Theme", LabelText(dialog, "ThemeDesc"));
            Assert.Equal("Theme accent color", LabelText(dialog, "AccentTint"));
            Assert.Equal("Choose the main color that defines the overall tone", LabelText(dialog, "AccentTintDesc"));
            Assert.Equal("Accent Intensity", LabelText(dialog, "AccentIntensityLabel"));
            Assert.Equal("Strength of the accent color across the interface.", LabelText(dialog, "AccentIntensityDesc"));
            Assert.Equal("Soft", LabelText(dialog, "AccentIntensitySoft"));
            Assert.Equal("Original", LabelText(dialog, "AccentIntensityMax"));

            var card = Field<Control>(dialog, "_bodyPanel");
            var themeCards = Field<IEnumerable>(dialog, "_themeCards").Cast<ThemeCard>().ToList();
            var swatches = Field<IEnumerable>(dialog, "_tintCards").Cast<TintSwatch>().ToList();
            var slider = Field<AppearanceIntensitySlider>(dialog, "_intensitySlider");
            var valueLabel = Field<Label>(dialog, "_intensityValueLabel");
            Assert.Equal(3, themeCards.Count);
            Assert.Equal(CanonicalTintOrder, swatches.Select(s => s.TintId));

            foreach (Control control in themeCards.Cast<Control>().Concat(swatches).Append(slider))
            {
                Assert.Same(card, control.Parent);
            }
            var logicalBounds = Field<Dictionary<Control, Rectangle>>(dialog, "_logicalBounds");
            Assert.True(logicalBounds.ContainsKey(valueLabel));
            Assert.True(themeCards.Max(c => c.Bottom) < swatches.Min(s => s.Top),
                "the theme row sits above the tint row inside the shared card");
            Assert.True(swatches.Max(s => s.Bottom) < slider.Top,
                "the intensity slider sits below the tint row inside the shared card");
            Assert.Equal(100, slider.Value);
            Assert.Equal("100%", valueLabel.Text);
            Assert.Equal(AccessibleRole.Slider, slider.AccessibleRole);
            Assert.Equal("Accent Intensity", slider.AccessibleName);
            Assert.True(slider.TabStop);

            Assert.Equal(
                ["CyberPDF", Strings.Get("ThemeGray"), Strings.Get("ThemeLight")],
                themeCards.Select(c => c.CardText));
            Assert.Equal(themeCards.Select(c => c.CardText), themeCards.Select(c => c.AccessibleName));

            foreach (var swatch in swatches)
            {
                var label = Strings.Get(AccentTints.LabelKey(swatch.TintId));
                Assert.Equal(label, swatch.AccessibleName);
                Assert.Equal(AccessibleRole.RadioButton, swatch.AccessibleRole);
                Assert.True(swatch.TabStop);
            }

            var toolTip = Field<ThemedToolTip>(dialog, "_toolTip");
            Assert.Equal(swatches.Count, toolTip.Count);

            // Selecting a swatch persists it and repaints the live accent.
            var previous = Theme.CurrentTheme;
            var pink = swatches.Single(s => s.TintId == AccentTints.Pink);
            var click = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            click.Invoke(pink, [EventArgs.Empty]);
            Application.DoEvents();
            Assert.Equal(AccentTints.Pink, Theme.CurrentTint);
            Assert.Equal(Theme.AccentOf(previous, AccentTints.Pink), Theme.Accent);
        });
    }

    [Fact]
    public void SettingsLocalizesStandardCopyCardsAndSwatchesInEveryLanguage()
    {
        WithSettingsDialog((dialog, _) =>
        {
            dialog.SetActiveSectionForTest(1);
            Application.DoEvents();
            var themeCards = Field<IEnumerable>(dialog, "_themeCards").Cast<ThemeCard>().ToList();
            var swatches = Field<IEnumerable>(dialog, "_tintCards").Cast<TintSwatch>().ToList();

            foreach (var language in Languages.All)
            {
                dialog.SelectLanguageForTest(language);
                Application.DoEvents();

                Assert.Equal(Strings.Get("Theme", language), LabelText(dialog, "Theme"));
                Assert.Equal(Strings.Get("ThemeDesc", language), LabelText(dialog, "ThemeDesc"));
                Assert.Equal(Strings.Get("AccentTint", language), LabelText(dialog, "AccentTint"));
                Assert.Equal(Strings.Get("AccentTintDesc", language), LabelText(dialog, "AccentTintDesc"));
                Assert.Equal(Strings.Get("AccentIntensityLabel", language), LabelText(dialog, "AccentIntensityLabel"));
                Assert.Equal(Strings.Get("AccentIntensityDesc", language), LabelText(dialog, "AccentIntensityDesc"));
                Assert.Equal(Strings.Get("AccentIntensitySoft", language), LabelText(dialog, "AccentIntensitySoft"));
                Assert.Equal(Strings.Get("AccentIntensityMax", language), LabelText(dialog, "AccentIntensityMax"));
                Assert.Equal(Strings.Get("AccentIntensityLabel", language), Field<AppearanceIntensitySlider>(dialog, "_intensitySlider").AccessibleName);
                Assert.Equal(Strings.Get("ThemeDefault", language), themeCards[0].CardText);
                Assert.Equal(Strings.Get("ThemeGray", language), themeCards[1].CardText);
                Assert.Equal(Strings.Get("ThemeLight", language), themeCards[2].CardText);
                foreach (var card in themeCards)
                {
                    Assert.Equal(card.CardText, card.AccessibleName);
                }
                foreach (var swatch in swatches)
                {
                    Assert.Equal(Strings.Get(AccentTints.LabelKey(swatch.TintId), language), swatch.AccessibleName);
                }
            }
        });
    }

    [Fact]
    public void SettingsIntensitySliderPreviewsCommitsAndJumpsOnClick()
    {
        var previews = new List<int>();
        var commits = new List<int>();
        WithSettingsDialog(
            (dialog, settings) =>
            {
                dialog.SetActiveSectionForTest(1);
                Application.DoEvents();
                var slider = Field<AppearanceIntensitySlider>(dialog, "_intensitySlider");
                var valueLabel = Field<Label>(dialog, "_intensityValueLabel");

                slider.JumpToForTest(slider.ClientSize.Width / 2);
                Application.DoEvents();
                Assert.Equal(50, slider.Value);
                Assert.Equal("50%", valueLabel.Text);
                Assert.Equal(50, settings.ColorIntensity);
                Assert.Equal(50, Theme.CurrentIntensity);
                Assert.Contains(50, previews);
                Assert.Contains(50, commits);

                slider.ApplyKeyForTest(Keys.Right);
                Application.DoEvents();
                Assert.Equal(55, slider.Value);
                Assert.Equal("55%", valueLabel.Text);
                Assert.Equal(55, settings.ColorIntensity);

                slider.ApplyKeyForTest(Keys.End);
                Application.DoEvents();
                Assert.Equal(100, slider.Value);
                Assert.Equal("100%", valueLabel.Text);

                slider.JumpToForTest(0);
                Application.DoEvents();
                Assert.Equal(0, slider.Value);
                Assert.Equal("0%", valueLabel.Text);
                Assert.Equal(0, settings.ColorIntensity);
            },
            intensity =>
            {
                previews.Add(intensity);
                Theme.Apply(Theme.CurrentTheme, Theme.CurrentTint, intensity);
            },
            intensity =>
            {
                commits.Add(intensity);
                Theme.Apply(Theme.CurrentTheme, Theme.CurrentTint, intensity);
            });
    }

    [Fact]
    public void OnboardingUsesTheSameSharedCardStandardCopyAndTenSwatches()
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
                using var dialog = new OnboardingDialog(settings, false, _ => { }, _ => { }, _ => { }, () => { });

                var themeCards = Field<IEnumerable>(dialog, "_themeCards").Cast<ThemeCard>().ToList();
                var swatches = Field<IEnumerable>(dialog, "_tintSwatches").Cast<TintSwatch>().ToList();
                Assert.Equal(3, themeCards.Count);
                Assert.Equal(CanonicalTintOrder, swatches.Select(s => s.TintId));
                foreach (Control control in themeCards.Cast<Control>().Concat(swatches))
                {
                    Assert.Same(Field<Control>(dialog, "_bodyPanel"), control.Parent);
                }
                Assert.True(themeCards.Max(c => c.Bottom) < swatches.Min(s => s.Top),
                    "the theme row sits above the tint row inside the shared card");

                Assert.Equal(Strings.Get("Theme"), Field<Label>(dialog, "_themeHeader").Text);
                Assert.Equal(Strings.Get("ThemeDesc"), Field<Label>(dialog, "_themeHelper").Text);
                Assert.Equal(Strings.Get("AccentTint"), Field<Label>(dialog, "_tintHeader").Text);
                Assert.Equal(Strings.Get("AccentTintDesc"), Field<Label>(dialog, "_tintHelper").Text);

                foreach (var language in Languages.All)
                {
                    Strings.Current = language;
                    dialog.GetType()
                        .GetMethod("RefreshContent", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(dialog, null);

                    Assert.Equal(Strings.Get("Theme", language), Field<Label>(dialog, "_themeHeader").Text);
                    Assert.Equal(Strings.Get("ThemeDesc", language), Field<Label>(dialog, "_themeHelper").Text);
                    Assert.Equal(Strings.Get("AccentTint", language), Field<Label>(dialog, "_tintHeader").Text);
                    Assert.Equal(Strings.Get("AccentTintDesc", language), Field<Label>(dialog, "_tintHelper").Text);
                    Assert.Equal(Strings.Get("ThemeDefault", language), themeCards[0].CardText);
                    Assert.Equal(Strings.Get("ThemeGray", language), themeCards[1].CardText);
                    Assert.Equal(Strings.Get("ThemeLight", language), themeCards[2].CardText);
                    foreach (var themeCard in themeCards)
                    {
                        Assert.Equal(themeCard.CardText, themeCard.AccessibleName);
                    }
                    foreach (var swatch in swatches)
                    {
                        Assert.Equal(Strings.Get(AccentTints.LabelKey(swatch.TintId), language), swatch.AccessibleName);
                        Assert.Equal(AccessibleRole.RadioButton, swatch.AccessibleRole);
                        Assert.True(swatch.TabStop);
                    }
                }

                Assert.Equal(swatches.Count, Field<ThemedToolTip>(dialog, "_toolTip").Count);
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme, previousTint, previousIntensity);
            }
        });
    }
}
