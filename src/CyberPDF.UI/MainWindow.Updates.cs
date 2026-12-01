using System.Diagnostics;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;

namespace CyberPDF.UI;

public sealed partial class MainWindow
{
    private CancellationTokenSource? _updateLifetime;
    private Task<UpdateCheckResult>? _updateCheckTask;
    private UpdateCheckResult? _pendingUpdate;
    private UpdateNoticeWindow? _updateNotice;
    private CancellationTokenSource? _updateDownload;
    private UpdateNoticePhase _updatePhase = UpdateNoticePhase.Available;
    private UpdateDownloadProgress _updateProgress;
    private string? _updatePackage;
    private string? _updateError;
    private bool _updateCheckedThisSession;

    private async void ScheduleStartupUpdateCheck()
    {
        if (_updateCheckedThisSession || !_settings.AutoCheckForUpdates)
        {
            return;
        }

        _updateCheckedThisSession = true;
        _updateLifetime ??= new CancellationTokenSource();
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3), _updateLifetime.Token);
            await CheckForUpdatesAsync(manual: false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Startup update check failed: {ex}");
        }
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (!manual && !_settings.AutoCheckForUpdates)
        {
            return;
        }

        _updateLifetime ??= new CancellationTokenSource();
        var check = _updateCheckTask ??= UpdateService.CheckForUpdatesAsync(_updateLifetime.Token);
        UpdateCheckResult result;
        try
        {
            result = await check;
        }
        finally
        {
            if (ReferenceEquals(_updateCheckTask, check))
            {
                _updateCheckTask = null;
            }
        }

        if (IsDisposed || _forceExit)
        {
            return;
        }

        if (!result.IsUpdateAvailable)
        {
            if (manual)
            {
                ShowUpdateResultMessage(result);
            }
            return;
        }

        if (!manual &&
            string.Equals(result.LatestVersionLabel, _settings.SkippedUpdateVersion, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _pendingUpdate = result;
        _updatePackage = null;
        _updatePhase = UpdateNoticePhase.Available;
        _updateProgress = default;
        _updateError = null;
        ShowUpdateNotice(activate: manual);
    }

    private async void CheckForUpdatesFromTray()
    {
        await CheckForUpdatesAsync(manual: true);
    }

    private void ShowUpdateResultMessage(UpdateCheckResult result)
    {
        var message = result.Status switch
        {
            UpdateCheckStatus.UpToDate => Strings.Format("UpToDate", AppVersion.Format()),
            UpdateCheckStatus.PackageUnavailable => Strings.Get("UpdatePackageUnavailable"),
            _ => Strings.Get("UpdateError"),
        };
        MessageBox.Show(
            this,
            message,
            Strings.Get("CheckUpdates"),
            MessageBoxButtons.OK,
            result.Status == UpdateCheckStatus.UpToDate ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void ShowUpdateNotice(bool activate)
    {
        if (_pendingUpdate is null)
        {
            return;
        }

        if (_updateNotice is null)
        {
            var notice = new UpdateNoticeWindow();
            notice.DownloadRequested += (_, _) => _ = DownloadPendingUpdateAsync();
            notice.InstallRequested += (_, _) => InstallPendingUpdate();
            notice.CancelDownloadRequested += (_, _) => CancelUpdateDownload();
            notice.SkipRequested += (_, _) => SkipPendingUpdate();
            notice.LaterRequested += (_, _) => _updateNotice?.Hide();
            notice.ReleaseRequested += (_, _) => OpenUpdateRelease();
            notice.FormClosed += (_, _) => _updateNotice = null;
            _updateNotice = notice;
        }

        RenderUpdateNotice();
        _updateNotice.Present(this, activate);
    }

    private void RenderUpdateNotice()
    {
        if (_pendingUpdate is null || _updateNotice is null)
        {
            return;
        }

        var error = string.IsNullOrWhiteSpace(_updateError) ? null : Strings.Get(_updateError);
        _updateNotice.Render(
            _pendingUpdate,
            _updatePhase,
            _updateProgress,
            _updateDownload?.IsCancellationRequested == true,
            error);
    }

    private async Task DownloadPendingUpdateAsync()
    {
        if (_pendingUpdate is not { } update)
        {
            return;
        }

        if (update.IsPortable)
        {
            try
            {
                UpdateService.OpenReleasePage(update.DownloadUrl ?? update.ReleaseUrl);
            }
            catch (Exception ex)
            {
                ReportUpdateError("UpdateOpenReleaseFailed", ex);
            }
            return;
        }

        if (string.IsNullOrWhiteSpace(update.DownloadUrl) || string.IsNullOrWhiteSpace(update.AssetName))
        {
            ReportUpdateError("UpdateDownloadFailed", null);
            return;
        }

        _updateDownload?.Cancel();
        _updateDownload?.Dispose();
        _updateDownload = CancellationTokenSource.CreateLinkedTokenSource(
            _updateLifetime?.Token ?? CancellationToken.None);
        var download = _updateDownload;
        _updatePhase = UpdateNoticePhase.Downloading;
        _updateProgress = default;
        _updateError = null;
        RenderUpdateNotice();

        var progress = new Progress<UpdateDownloadProgress>(value =>
        {
            if (!ReferenceEquals(_updateDownload, download) || download.IsCancellationRequested)
            {
                return;
            }
            _updateProgress = value;
            RenderUpdateNotice();
        });

        try
        {
            _updatePackage = await UpdateService.DownloadUpdateAsync(
                update.DownloadUrl,
                update.AssetName,
                update.Sha256,
                progress,
                download.Token);
            _updatePhase = UpdateNoticePhase.Ready;
        }
        catch (OperationCanceledException)
        {
            _updatePhase = UpdateNoticePhase.Available;
            _updatePackage = null;
        }
        catch (Exception ex)
        {
            ReportUpdateError("UpdateDownloadFailed", ex);
            return;
        }
        finally
        {
            if (ReferenceEquals(_updateDownload, download))
            {
                _updateDownload = null;
                download.Dispose();
            }
        }

        if (!IsDisposed)
        {
            RenderUpdateNotice();
        }
    }

    private void InstallPendingUpdate()
    {
        if (string.IsNullOrWhiteSpace(_updatePackage) || !File.Exists(_updatePackage))
        {
            ReportUpdateError("UpdateInstallFailed", null);
            return;
        }

        try
        {
            _updatePhase = UpdateNoticePhase.Installing;
            RenderUpdateNotice();
            UpdateService.LaunchInstaller(_updatePackage);
            ForceExitApplication();
        }
        catch (Exception ex)
        {
            ReportUpdateError("UpdateInstallFailed", ex);
        }
    }

    private void SkipPendingUpdate()
    {
        if (_pendingUpdate is not { } update)
        {
            return;
        }

        var previous = _settings.SkippedUpdateVersion;
        _settings.SkippedUpdateVersion = update.LatestVersionLabel;
        try
        {
            _store.Save(_settings);
            _updateNotice?.Hide();
        }
        catch (Exception ex)
        {
            _settings.SkippedUpdateVersion = previous;
            ReportUpdateError("UpdateSkipFailed", ex);
        }
    }

    private void CancelUpdateDownload()
    {
        _updateDownload?.Cancel();
        RenderUpdateNotice();
    }

    private void OpenUpdateRelease()
    {
        if (_pendingUpdate is not { } update)
        {
            return;
        }

        try
        {
            UpdateService.OpenReleasePage(update.ReleaseUrl);
        }
        catch (Exception ex)
        {
            ReportUpdateError("UpdateOpenReleaseFailed", ex);
        }
    }

    private void ReportUpdateError(string key, Exception? ex)
    {
        if (ex is not null)
        {
            Debug.WriteLine($"Update action failed: {ex}");
        }
        _updateError = key;
        _updatePhase = UpdateNoticePhase.Error;
        RenderUpdateNotice();
    }

    private void DisposeUpdateState()
    {
        _updateLifetime?.Cancel();
        _updateLifetime?.Dispose();
        _updateLifetime = null;
        _updateDownload?.Cancel();
        _updateDownload?.Dispose();
        _updateDownload = null;
        _updateNotice?.Dispose();
        _updateNotice = null;
    }
}
