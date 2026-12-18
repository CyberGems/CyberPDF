using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class OnboardingLayoutTests
{
    private static T RunSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { result = action(); }
            catch (Exception ex) { failure = ex; }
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

    [Fact]
    public void StepsFitHeaderFooterAndScrollableBodyInEveryLanguageAndTheme()
    {
        RunSta(() =>
        {
            var cases = Languages.All.Select(language => (language, theme: AppTheme.Default))
                .Concat(new[]
                {
                    (Languages.Find("de")!, AppTheme.Light),
                    (Languages.Find("fr")!, AppTheme.Gray),
                    (Languages.Find("pt-BR")!, AppTheme.Light),
                });

            foreach (var (language, theme) in cases)
            {
                Strings.Current = language;
                Theme.Apply(theme, AccentTints.Cyan);
                var settings = new AppSettings { Language = language.Code };
                using var dialog = new OnboardingDialog(settings, false, _ => { }, _ => { }, _ => { }, () => { });
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(20, 20);
                dialog.Show();
                Application.DoEvents();

                var header = Field<Control>(dialog, "_header");
                var body = Field<ScrollableControl>(dialog, "_bodyPanel");
                var footer = Field<Control>(dialog, "_footer");
                var skip = Field<Control>(dialog, "_skipButton");
                var back = Field<Control>(dialog, "_backButton");
                var next = Field<Control>(dialog, "_nextButton");
                var layoutScale = dialog.DeviceDpi <= 0 ? 1f : dialog.DeviceDpi / 96f;
                Assert.Equal((int)Math.Round(600 * layoutScale), dialog.ClientSize.Width);

                for (var step = 0; step < 3; step++)
                {
                    dialog.SelectStep(step);
                    Application.DoEvents();
                    Assert.Equal(step, dialog.CurrentStep);
                    Assert.True(body.AutoScroll);
                    var verticalScrollbarWidth = SystemInformation.VerticalScrollBarWidth;

                    foreach (Control pill in (IEnumerable)Field<object>(dialog, "_stepPills"))
                    {
                        Assert.True(pill.Left >= 0, $"{language.Code} step {step}: pill left");
                        Assert.True(pill.Right <= header.ClientSize.Width, $"{language.Code} step {step}: pill overflows header");
                    }

                    if (skip.Visible)
                    {
                        Assert.True(skip.Left >= 0 && skip.Right <= footer.ClientSize.Width, $"{language.Code} step {step}: skip overflows footer");
                        Assert.True(skip.Right <= back.Left, $"{language.Code} step {step}: skip overlaps back");
                    }
                    if (back.Visible)
                    {
                        Assert.True(back.Right <= next.Left, $"{language.Code} step {step}: back overlaps next");
                    }
                    Assert.True(next.Right <= footer.ClientSize.Width, $"{language.Code} step {step}: next overflows footer");
                    Assert.True(next.Left >= 0 && next.Right <= footer.ClientSize.Width, $"{language.Code} step {step}: next outside footer");

                    var maxBottom = 0;
                    foreach (Control child in body.Controls)
                    {
                        if (!child.Visible)
                        {
                            continue;
                        }
                        Assert.True(child.Left >= 0, $"{language.Code} step {step}: {child.GetType().Name} has negative left");
                        Assert.True(
                            child.Right <= body.ClientSize.Width,
                            $"{language.Code} step {step}: {child.GetType().Name} right {child.Right} exceeds body width {body.ClientSize.Width}");
                        maxBottom = Math.Max(maxBottom, child.Bottom);
                    }
                    Assert.True(
                        maxBottom <= Math.Max(body.ClientSize.Height, body.AutoScrollMinSize.Height) + 1,
                        $"{language.Code} step {step}: content bottom {maxBottom} exceeds scrollable height {body.AutoScrollMinSize.Height} (client {body.ClientSize.Height}, scrollbar {verticalScrollbarWidth})");
                    if (!body.VerticalScroll.Visible)
                    {
                        var trailingSpace = body.ClientSize.Height - maxBottom;
                        Assert.InRange(trailingSpace, 0, (int)Math.Round(24 * layoutScale));
                    }
                }

                // Step 1's default-PDF row must not overlap the rows below even
                // when its button stacks above the description.
                dialog.SelectStep(1);
                Application.DoEvents();
                var defaultBtn = Field<Control>(dialog, "_defaultPdfBtn");
                var defaultDesc = Field<Control>(dialog, "_defaultPdfDesc");
                var restoreTitle = Field<Control>(dialog, "_restoreTitle");
                var rememberTitle = Field<Control>(dialog, "_rememberTitle");
                Assert.True(defaultBtn.Bottom <= restoreTitle.Top, $"{language.Code}: default PDF control overlaps restore row");
                Assert.True(defaultDesc.Bottom <= restoreTitle.Top, $"{language.Code}: default PDF description overlaps restore row");
                Assert.True(restoreTitle.Bottom <= rememberTitle.Top, $"{language.Code}: restore row overlaps remember row");

                dialog.Close();
            }

            return 0;
        });
    }
}
