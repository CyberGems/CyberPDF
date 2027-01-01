using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class OnboardingDialogTests
{
    private static T RunSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = action();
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
        return result;
    }

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    private static bool Selectable(Control control)
        => (bool)typeof(Control)
            .GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, [ControlStyles.Selectable])!;

    private static void RaiseKey(Control control, Keys key)
        => typeof(Control)
            .GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, [new KeyEventArgs(key)]);

    private static void RaiseFormKey(OnboardingDialog dialog, Keys key)
        => typeof(Control)
            .GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(dialog, [new KeyEventArgs(key)]);

    [Fact]
    public void ClampToWorkArea_KeepsDialogInsideAvailableWorkArea()
    {
        var area = new Rectangle(0, 0, 1024, 728);

        // A high-DPI dialog taller than the work area shrinks to the margin and
        // stays inside the usable desktop.
        var tall = OnboardingDialog.ClampToWorkArea(new Rectangle(47, 28, 930, 816), area);
        Assert.Equal(930, tall.Width);
        Assert.Equal(696, tall.Height);
        Assert.True(tall.Left >= 16);
        Assert.True(tall.Top >= 16);
        Assert.True(tall.Right <= area.Right - 16);
        Assert.True(tall.Bottom <= area.Bottom - 16);

        // A dialog centered on an owner near a screen edge is pulled back in.
        var shifted = OnboardingDialog.ClampToWorkArea(new Rectangle(-120, -60, 620, 544), area);
        Assert.Equal(new Rectangle(16, 16, 620, 544), shifted);

        // A tiny work area still returns a valid, fully contained rectangle.
        var tinyArea = new Rectangle(5, 7, 30, 30);
        var tiny = OnboardingDialog.ClampToWorkArea(new Rectangle(0, 0, 620, 544), tinyArea);
        Assert.True(tiny.Width >= 1 && tiny.Height >= 1);
        Assert.True(tiny.Left >= tinyArea.Left && tiny.Right <= tinyArea.Right);
        Assert.True(tiny.Top >= tinyArea.Top && tiny.Bottom <= tinyArea.Bottom);
    }

    [Fact]
    public void OnboardingControls_AreFocusableKeyboardOperableAndNamed()
    {
        RunSta(() =>
        {
            Strings.Current = Languages.Default;
            Theme.Apply(AppTheme.Default);
            var settings = new AppSettings { OnboardingCompleted = false };
            using var dialog = new OnboardingDialog(settings, false, _ => { }, _ => { }, _ => { }, () => { });

            var next = Field<Control>(dialog, "_nextButton");
            var themeCard = ((IEnumerable)Field<object>(dialog, "_themeCards")).Cast<Control>().First();
            var language = ((IEnumerable)Field<object>(dialog, "_langButtons")).Cast<Control>().First();
            var tint = ((IEnumerable)Field<object>(dialog, "_tintSwatches")).Cast<Control>().First();
            var step = ((IEnumerable)Field<object>(dialog, "_stepPills")).Cast<Control>().First();

            Assert.True(next.TabStop);
            Assert.True(Selectable(next));
            Assert.Equal(AccessibleRole.PushButton, next.AccessibleRole);
            Assert.True(themeCard.TabStop);
            Assert.True(Selectable(themeCard));
            Assert.Equal(AccessibleRole.RadioButton, themeCard.AccessibleRole);
            Assert.True(language.TabStop);
            Assert.True(Selectable(language));
            Assert.Equal(AccessibleRole.PushButton, language.AccessibleRole);
            Assert.True(tint.TabStop);
            Assert.True(Selectable(tint));
            Assert.Equal(AccessibleRole.StaticText, step.AccessibleRole);
            Assert.Equal(Strings.Format("OnboardingStepProgress", 1, 3, Strings.Get("OnboardingStep1")), step.AccessibleName);

            var themeClicks = 0;
            themeCard.Click += (_, _) => themeClicks++;
            RaiseKey(themeCard, Keys.Enter);
            RaiseKey(themeCard, Keys.Space);
            themeCard.AccessibilityObject.DoDefaultAction();
            Assert.Equal(3, themeClicks);

            var nextClicks = 0;
            next.Click += (_, _) => nextClicks++;
            RaiseKey(next, Keys.Enter);
            RaiseKey(next, Keys.Space);
            next.AccessibilityObject.DoDefaultAction();
            Assert.Equal(3, nextClicks);

            return 0;
        });
    }

    [Fact]
    public void ModalBackdrop_CoversOwnerAndDimsByTheme()
    {
        RunSta(() =>
        {
            using var owner = new Form
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-4000, -4000),
                Size = new Size(900, 600),
                FormBorderStyle = FormBorderStyle.None,
            };
            owner.Show();

            Theme.Apply(AppTheme.Default, AccentTints.Cyan);
            using (var backdrop = ModalBackdrop.CreateBackdrop(owner))
            {
                Assert.Same(owner, backdrop.Owner);
                Assert.Equal(owner.Bounds, backdrop.Bounds);
                Assert.Equal(FormBorderStyle.None, backdrop.FormBorderStyle);
                Assert.False(backdrop.ShowInTaskbar);
                Assert.False(backdrop.MinimizeBox);
                Assert.False(backdrop.MaximizeBox);
                Assert.False(backdrop.TopMost);
                Assert.Equal(Color.Black.ToArgb(), backdrop.BackColor.ToArgb());
                Assert.Equal(ModalBackdrop.DarkDimOpacity, backdrop.Opacity, 2);

                var peekable = Assert.IsType<ModalBackdrop.BackdropForm>(backdrop);
                peekable.Peek(60_000);
                Assert.Equal(0, peekable.Opacity);
                peekable.RestoreDim();
                Assert.Equal(ModalBackdrop.DarkDimOpacity, peekable.Opacity, 2);

                peekable.HoldPeek();
                Assert.Equal(0, peekable.Opacity);
                peekable.Peek(60_000);
                Assert.Equal(0, peekable.Opacity);
                peekable.ReleasePeek(0);
                Assert.Equal(ModalBackdrop.DarkDimOpacity, peekable.Opacity, 2);
            }

            Theme.Apply(AppTheme.Light, AccentTints.Cyan);
            using (var backdrop = ModalBackdrop.CreateBackdrop(owner))
            {
                Assert.Equal(ModalBackdrop.LightDimOpacity, backdrop.Opacity, 2);
            }

            owner.Close();
            return 0;
        });
    }

    [Fact]
    public void EnterAdvancesStepsAndCompletes_WhileEscapeCompletesFromAnyStep()
    {
        RunSta(() =>
        {
            Strings.Current = Languages.Default;
            Theme.Apply(AppTheme.Default);
            var settings = new AppSettings { OnboardingCompleted = false };
            var saves = 0;
            using (var dialog = new OnboardingDialog(settings, false, _ => { }, _ => { }, _ => { }, () => saves++))
            {
                RaiseFormKey(dialog, Keys.Enter);
                Assert.Equal(1, dialog.CurrentStep);
                RaiseFormKey(dialog, Keys.Enter);
                Assert.Equal(2, dialog.CurrentStep);
                RaiseFormKey(dialog, Keys.Enter);
                Assert.True(settings.OnboardingCompleted);
                Assert.Equal(1, saves);
            }

            var replaySettings = new AppSettings { OnboardingCompleted = true };
            var replaySaves = 0;
            using (var replay = new OnboardingDialog(replaySettings, true, _ => { }, _ => { }, _ => { }, () => replaySaves++))
            {
                RaiseFormKey(replay, Keys.Escape);
                Assert.True(replaySettings.OnboardingCompleted);
                Assert.Equal(0, replaySaves);
            }

            return 0;
        });
    }
}
