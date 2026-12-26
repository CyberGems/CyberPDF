using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI;

public partial class MainWindow
{
    private bool _isOnboardingOpen;

    /// <summary>
    /// Opens the three-step welcome guide on first launch or when replayed from Settings,
    /// persisting onboarding completion and scheduling the tray-pinning tip afterward on first run.
    /// </summary>
    internal void ShowOnboarding(bool isReplay)
    {
        if (IsDisposed || _isOnboardingOpen)
        {
            return;
        }

        _isOnboardingOpen = true;
        try
        {
            RestoreWindowForInteraction(settleImmediately: true);

            var wasFirstRun = !_settings.OnboardingCompleted;
            using var dialog = new OnboardingDialog(
                _settings,
                isReplay,
                theme =>
                {
                    _settings.Theme = theme;
                    Theme.Apply(theme);
                    ApplyTheme();
                    _store.Save(_settings);
                },
                tint =>
                {
                    _settings.AccentTint = AccentTints.Normalize(tint);
                    Theme.ApplyTint(_settings.AccentTint);
                    ApplyTheme();
                    _store.Save(_settings);
                },
                lang => ApplyLanguage(lang),
                () => _store.Save(_settings));

            ModalBackdrop.ShowDialog(this, dialog);

            if ((wasFirstRun || !isReplay) && !_settings.OnboardingCompleted)
            {
                _settings.OnboardingCompleted = true;
                _store.Save(_settings);
            }

            if (wasFirstRun && !isReplay)
            {
                _trayController?.NotifyOnboardingCompleted();
            }
        }
        finally
        {
            _isOnboardingOpen = false;
        }
    }

    internal OnboardingDialog CreateOnboardingDialogForProbe()
        => new(
            _settings,
            isReplay: true,
            theme =>
            {
                _settings.Theme = theme;
                Theme.Apply(theme);
                ApplyTheme();
            },
            tint =>
            {
                _settings.AccentTint = AccentTints.Normalize(tint);
                Theme.ApplyTint(_settings.AccentTint);
                ApplyTheme();
            },
            lang => ApplyLanguage(lang),
            () => { });
}
