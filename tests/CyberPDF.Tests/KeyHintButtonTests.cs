using System.Drawing;
using System.Reflection;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// The dialog action bar standard: the primary action shows the Enter return
/// glyph, the cancel action shows Esc as text, and the badge never replaces
/// the localized accessible name or the handler that owns the key.
/// </summary>
public sealed class KeyHintButtonTests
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
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
        return result;
    }

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    private static void RaiseKey(Control control, Keys key)
        => typeof(Control)
            .GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, [new KeyEventArgs(key)]);

    [Fact]
    public void KeyHintButton_PaintsBadgeAndKeepsAccessibleName()
    {
        RunSta(() =>
        {
            var button = new KeyHintButton
            {
                Text = "Accept",
                AccessibleName = "Accept",
                KeyLabel = "↵",
                Size = new Size(160, 34),
            };
            Assert.True(button.ShowKeyHint);
            Assert.Equal("Accept", button.AccessibleName);
            Assert.Equal(AccessibleRole.PushButton, button.AccessibleRole);
            Assert.True(button.TabStop);
            button.Dispose();
            return true;
        });
    }

    [Fact]
    public void KeyHintButton_HidesBadgeWhenKeyLabelIsEmpty()
    {
        RunSta(() =>
        {
            var button = new KeyHintButton { Text = "Close", AccessibleName = "Close" };
            Assert.False(button.ShowKeyHint);
            button.Dispose();
            return true;
        });
    }

    [Fact]
    public void KeyHintButton_EnterAndSpaceActivateTheButton()
    {
        RunSta(() =>
        {
            var button = new KeyHintButton
            {
                Text = "Accept",
                KeyLabel = "↵",
                Size = new Size(160, 34),
            };
            var clicks = 0;
            button.Click += (_, _) => clicks++;

            RaiseKey(button, Keys.Enter);
            Assert.Equal(1, clicks);
            RaiseKey(button, Keys.Space);
            Assert.Equal(2, clicks);
            RaiseKey(button, Keys.Tab);
            Assert.Equal(2, clicks);

            button.Dispose();
            return true;
        });
    }

    [Fact]
    public void KeyHintButton_MeasureWidthGrowsWithTheKeyToken()
    {
        RunSta(() =>
        {
            var button = new KeyHintButton { Text = "Accept" };
            var withoutKey = button.MeasureWidth(1f);
            button.KeyLabel = "Esc";
            var withKey = button.MeasureWidth(1f);
            Assert.True(withKey > withoutKey, $"expected {withKey} > {withoutKey}");
            button.Dispose();
            return true;
        });
    }

    [Fact]
    public void KeyHintButton_ChipTokensStayDistinctInEveryTheme()
    {
        var previousTheme = Theme.CurrentTheme;
        var previousTint = Theme.CurrentTint;
        try
        {
            foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
            {
                Theme.Apply(theme, AccentTints.Cyan);
                Assert.NotEqual(Theme.Surface.ToArgb(), Theme.TextMuted.ToArgb());
                Assert.NotEqual(Theme.SurfaceAlt.ToArgb(), Theme.BorderStrong.ToArgb());
                Assert.NotEqual(Theme.Text.ToArgb(), Theme.TextMuted.ToArgb());
            }
        }
        finally
        {
            Theme.Apply(previousTheme, previousTint);
        }
    }

    [Fact]
    public void UpdateNotice_EnterRunsPrimaryOnlyWhenVisibleAndEscapeDismisses()
    {
        RunSta(() =>
        {
            using var window = new UpdateNoticeWindow();
            window.CreateControl();
            var update = new UpdateCheckResult(
                new Version(0, 3, 1),
                new Version(0, 4, 0),
                "0.4.0",
                "https://github.com/CyberGems/CyberPDF/releases/tag/v0.4.0",
                "https://github.com/CyberGems/CyberPDF/releases/download/v0.4.0/CyberPDF-Setup-0.4.0.exe",
                "CyberPDF-Setup-0.4.0.exe",
                null,
                "What's new",
                DateTimeOffset.UtcNow,
                false,
                UpdateCheckStatus.Available);

            var downloads = 0;
            var installs = 0;
            var later = 0;
            window.DownloadRequested += (_, _) => downloads++;
            window.InstallRequested += (_, _) => installs++;
            window.LaterRequested += (_, _) => later++;

            window.Render(update, UpdateNoticePhase.Available, default, false, null);
            RaiseKey(window, Keys.Enter);
            Assert.Equal(1, downloads);
            Assert.Equal(0, installs);

            window.Render(update, UpdateNoticePhase.Ready, default, false, null);
            RaiseKey(window, Keys.Enter);
            Assert.Equal(1, installs);

            window.Render(update, UpdateNoticePhase.Downloading, new UpdateDownloadProgress(50, 100), false, null);
            RaiseKey(window, Keys.Enter);
            Assert.Equal(1, downloads);
            Assert.Equal(1, installs);

            RaiseKey(window, Keys.Escape);
            Assert.Equal(1, later);
            return true;
        });
    }

    [Fact]
    public void PasswordDialog_UsesTheSharedKeyHintButton()
    {
        RunSta(() =>
        {
            var password = new PasswordDialog("document.pdf", wrongPassword: false);
            var accept = Field<KeyHintButton>(password, "_acceptButton");
            var cancel = Field<KeyHintButton>(password, "_cancelButton");
            Assert.Equal("↵", accept.KeyLabel);
            Assert.Equal("Esc", cancel.KeyLabel);
            password.Dispose();
            return true;
        });
    }
}
