using System.Drawing.Imaging;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Theming;

namespace CyberPDF.UI;

/// <summary>
/// Hidden screenshot mode (<c>CyberPDF.exe --shot out.png file.pdf</c>). Asks the
/// window to paint itself into a bitmap and saves it, which verifies the real
/// painting code on any machine without depending on what is visible on the
/// desktop, on window z-order or on GPU composition.
/// </summary>
internal static class ScreenshotProbe
{
    public static bool IsRequested(string[] args)
        => args.Any(a => a.Equals("--shot", StringComparison.OrdinalIgnoreCase));

    public static string? OutputPath(string[] args)
    {
        var index = Array.FindIndex(args, a => a.Equals("--shot", StringComparison.OrdinalIgnoreCase));
        if (index < 0 || index + 1 >= args.Length)
        {
            return null;
        }
        var candidate = args[index + 1];
        if (!candidate.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return candidate;
    }

    public static string? TargetFile(string[] args)
    {
        var files = TargetFiles(args);
        return files.Count > 0 ? files[0] : null;
    }

    public static IReadOnlyList<string> TargetFiles(string[] args)
    {
        var output = OutputPath(args);
        return args.Where(a =>
            a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && File.Exists(a) && a != output).ToList();
    }

    /// <summary>
    /// Waits for the render queue to settle, then captures. The delay is not a
    /// guess: the first page needs at least one round trip through the PDFium
    /// thread plus a UI marshal, and pages arrive band by band.
    /// </summary>
    public static async Task CaptureAsync(
        MainWindow window,
        string path,
        bool selectText = false,
        string? searchTerm = null,
        int? panelTab = null,
        bool aboutDialog = false,
        bool closeDialog = false,
        bool settingsDialog = false,
        bool updateNotice = false,
        int noticeScroll = 0,
        string? aboutState = null,
        bool shortcutsDialog = false,
        int? settingsSection = null,
        string? settingsQuery = null,
        bool settingsSaved = false,
        bool propertiesDialog = false,
        bool passwordDialog = false,
        bool onboardingDialog = false,
        int? onboardingStep = null,
        int? requestedWidth = null,
        bool toolbarOverflow = false,
        bool moreMenu = false,
        bool pageMenu = false,
        bool mergeDialog = false,
        bool mergeEmpty = false,
        bool unsavedDialog = false,
        bool thumbMenu = false,
        bool tooltipShot = false,
        bool extractDialog = false,
        bool exportAnnotationsDialog = false,
        bool exportAnnotationsGallery = false,
        bool sidePanelHover = false,
        string? zoomBannerMode = null,
        int? panelRotation = null,
        bool switcherHover = false,
        bool recentHover = false,
        string? recentPath = null,
        string? switcherQuery = null,
        bool switcherConfirm = false,
        bool accentIntensityGallery = false,
        bool sidePanelTooltipGallery = false)
    {
        Theme.Apply(Theme.CurrentTheme);

        if (requestedWidth is int w)
        {
            if (window.WindowState != FormWindowState.Normal)
            {
                window.WindowState = FormWindowState.Normal;
            }
            window.Width = Math.Max(window.MinimumSize.Width, w);
            Application.DoEvents();
            await Task.Delay(150);
        }

        if (panelRotation is int rotation && window.HasDocument)
        {
            window.SetRotationForTest(rotation);
            await Task.Delay(250);
        }

        if (recentHover)
        {
            window.ShowStartTabWithRecentForProbe(recentPath);
            await Task.Delay(450);
            window.SetRecentHoverForTest(0);
            await Task.Delay(250);
            Application.DoEvents();
        }

        if (window.MaximizeProbeRequested)
        {
            Console.Error.WriteLine("shot: maximize branch entered");
            await Task.Delay(500);
            var before = window.Bounds;
            Console.Error.WriteLine($"shot: maximize before={before} maximized={window.WindowState}");
            window.WindowState = FormWindowState.Maximized;
            await Task.Delay(600);
            var area = Screen.FromControl(window).WorkingArea;
            Console.Error.WriteLine(
                $"shot: maximize after bounds={window.Bounds} windowState={window.WindowState} area={area} "
                + $"insideArea={area.Contains(window.Bounds)} widthMatches={window.Width == area.Width} heightMatches={window.Height == area.Height}");
            window.WindowState = FormWindowState.Normal;
            await Task.Delay(600);
            Console.Error.WriteLine(
                $"shot: maximize restored bounds={window.Bounds} backToOriginal={window.Bounds == before}");
            // Same cycle through minimize: this is the path the restore
            // flicker report is about, so the bounds must come back intact.
            window.WindowState = FormWindowState.Minimized;
            await Task.Delay(400);
            Console.Error.WriteLine($"shot: minimize bounds={window.Bounds} visible={window.Visible}");
            window.WindowState = FormWindowState.Normal;
            await Task.Delay(400);
            Console.Error.WriteLine(
                $"shot: minimize restored bounds={window.Bounds} backToOriginal={window.Bounds == before} visible={window.Visible}");
            // Resize artifact check: shrink and grow the window, then capture
            // what the screen actually shows, because an unpainted region is
            // invisible to DrawToBitmap, which repaints on demand.
            try
            {
                var normalBounds = window.Bounds;
                window.Bounds = new Rectangle(
                    normalBounds.X + 60, normalBounds.Y + 60, normalBounds.Width - 120, normalBounds.Height - 120);
                await Task.Delay(400);
                window.Bounds = normalBounds;
                await Task.Delay(400);
                Console.Error.WriteLine($"shot: resizeRestored={window.Bounds == normalBounds} bounds={window.Bounds}");
                var screenRect = window.RectangleToScreen(window.ClientRectangle);
                using var screenBitmap = new Bitmap(Math.Max(1, screenRect.Width), Math.Max(1, screenRect.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var graphics = Graphics.FromImage(screenBitmap))
                {
                    graphics.CopyFromScreen(screenRect.X, screenRect.Y, 0, 0, screenRect.Size);
                }
                var screenDir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(screenDir))
                {
                    Directory.CreateDirectory(screenDir);
                }
                screenBitmap.Save(path, ImageFormat.Png);
                Console.WriteLine($"saved {Path.GetFullPath(path)} ({screenBitmap.Width}x{screenBitmap.Height})");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("shot: resize capture failed: " + ex);
            }
            return;
        }

        if (window.SwitcherProbeRequested)
        {
            Console.Error.WriteLine("shot: switcher branch entered");
            // The switcher needs at least one session and the strip's laid-out
            // count button, both of which exist only after the document opens.
            for (var i = 0; i < 60 && !window.HasDocument; i++)
            {
                await Task.Delay(100);
            }
            await Task.Delay(1500);
            window.ShowTabSwitcherForTest();
            await Task.Delay(900);
            var popup = window.ActiveTabSwitcherForTest;
            if (popup is null || !popup.Visible)
            {
                Console.Error.WriteLine("shot: switcher did not open");
                return;
            }
            if (!string.IsNullOrEmpty(switcherQuery))
            {
                popup.SetSearchTextForTest(switcherQuery);
                await Task.Delay(150);
                Application.DoEvents();
            }
            if (switcherHover)
            {
                popup.SetHoveredRowForTest(0);
                await Task.Delay(150);
                Application.DoEvents();
            }
            if (switcherConfirm)
            {
                popup.TriggerCloseAllForTest();
                await Task.Delay(200);
                Application.DoEvents();
            }
            var anchorArea = Screen.FromPoint(window.SwitcherAnchorForTest).WorkingArea;
            Console.Error.WriteLine(
                $"shot: switcher bounds={popup.Bounds} anchor={window.SwitcherAnchorForTest} anchorArea={anchorArea} "
                + $"overflowRight={popup.Right > anchorArea.Right} overflowLeft={popup.Left < anchorArea.Left} overflowBottom={popup.Bottom > anchorArea.Bottom}");
            // A DPI change or a late layout can move the popup after the
            // first read; measure again so late movement is not missed.
            await Task.Delay(400);
            Console.Error.WriteLine($"shot: switcher final bounds={popup.Bounds}");
            foreach (var screen in Screen.AllScreens)
            {
                Console.Error.WriteLine(
                    $"shot: screen {screen.DeviceName} primary={screen.Primary} bounds={screen.Bounds} wa={screen.WorkingArea} popupInside={screen.WorkingArea.Contains(popup.Bounds)}");
            }
            using var switcherBitmap = new Bitmap(Math.Max(1, popup.Width), Math.Max(1, popup.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            popup.DrawToBitmap(switcherBitmap, new Rectangle(0, 0, switcherBitmap.Width, switcherBitmap.Height));
            var switcherDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(switcherDir))
            {
                Directory.CreateDirectory(switcherDir);
            }
            switcherBitmap.Save(path, ImageFormat.Png);
            Console.WriteLine($"saved {Path.GetFullPath(path)} ({switcherBitmap.Width}x{switcherBitmap.Height})");
            popup.Close();
            return;
        }

        if (window.TabMenuProbeRequested)
        {
            Console.Error.WriteLine("shot: tab branch entered");
            // The strip only knows its tab rectangles after the first paint,
            // which needs the window visible and the document opening first.
            for (var i = 0; i < 60 && !window.HasDocument; i++)
            {
                await Task.Delay(100);
            }
            await Task.Delay(1500);
            try
            {
                window.ShowTabMenuForTest();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("shot: tab menu probe failed: " + ex);
                return;
            }
            Console.Error.WriteLine("shot: tab probe menu shown");
            await Task.Delay(900);
            var tabMenu = window.ActiveStripMenuForTest;
            if (tabMenu is null)
            {
                Console.Error.WriteLine("shot: tab menu did not open");
            }
            else
            {
                var area = Screen.FromControl(window).WorkingArea;
                Console.Error.WriteLine(
                    $"shot: tab menu bounds={tabMenu.Bounds} visible={tabMenu.Visible} items={tabMenu.Items.Count} screen={area} overflowRight={tabMenu.Right > area.Right} overflowBottom={tabMenu.Bottom > area.Bottom}");
                using var tabMenuBitmap = new Bitmap(Math.Max(1, tabMenu.Width), Math.Max(1, tabMenu.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                tabMenu.DrawToBitmap(tabMenuBitmap, new Rectangle(0, 0, tabMenuBitmap.Width, tabMenuBitmap.Height));
                var tabMenuDir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(tabMenuDir))
                {
                    Directory.CreateDirectory(tabMenuDir);
                }
                tabMenuBitmap.Save(path, ImageFormat.Png);
                Console.WriteLine($"saved {Path.GetFullPath(path)} ({tabMenuBitmap.Width}x{tabMenuBitmap.Height})");
            }
            return;
        }

        if (window.TrayMenuProbeRequested)
        {
            Console.Error.WriteLine($"shot: tray branch entered requested={window.TrayMenuProbeRequested}");
            window.ShowTrayMenuForTest();
            await Task.Delay(900);
            var menu = window.ActiveTrayMenuForTest;
            if (menu is null)
            {
                Console.Error.WriteLine("shot: tray menu did not open");
            }
            else
            {
                using var menuBitmap = new Bitmap(Math.Max(1, menu.Width), Math.Max(1, menu.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                menu.DrawToBitmap(menuBitmap, new Rectangle(0, 0, menuBitmap.Width, menuBitmap.Height));
                var outDir2 = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(outDir2))
                {
                    Directory.CreateDirectory(outDir2);
                }
                menuBitmap.Save(path, ImageFormat.Png);
                Console.WriteLine($"saved {Path.GetFullPath(path)} ({menuBitmap.Width}x{menuBitmap.Height})");
                // Flyout captures: help and suite, next to the main card.
                var dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
                foreach (var flyoutId in new[] { "help", "suite" })
                {
                    var flyoutPath = Path.Combine(dir, $"tray-{flyoutId}-{Path.GetFileNameWithoutExtension(path)}.png");
                    menu.CaptureFlyoutForProbe(flyoutId, flyoutPath);
                }
            }
            return;
        }

        if (updateNotice)
        {
            // The notice only exists when a release is newer than the build, and
            // the probe must not depend on the network or on the installed
            // version. The sample body keeps the real release shape (bilingual
            // details, install section, download table) so the parser runs on it
            // exactly as it runs on GitHub.
            var result = new Services.UpdateCheckResult(
                new Version(0, 4, 0),
                new Version(0, 5, 0),
                "0.5.0",
                "https://github.com/CyberGems/CyberPDF/releases",
                "https://github.com/CyberGems/CyberPDF/releases/download/v0.5.0/CyberPDF-Setup-0.5.0.exe",
                "CyberPDF-Setup-0.5.0.exe",
                "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
                SampleReleaseBody,
                DateTimeOffset.UnixEpoch,
                false,
                Services.UpdateCheckStatus.Available);
            using var notice = new Controls.UpdateNoticeWindow();
            notice.StartPosition = FormStartPosition.Manual;
            notice.Location = window.Location;
            notice.Show(window);
            notice.Render(result, Controls.UpdateNoticePhase.Available, default, false, null);
            await Task.Delay(200);
            Application.DoEvents();
            if (noticeScroll != 0)
            {
                notice.ScrollNotesForTest(noticeScroll);
                await Task.Delay(120);
                Application.DoEvents();
            }

            var noticeSize = notice.ClientSize;
            using var noticeBitmap = new Bitmap(
                Math.Max(1, noticeSize.Width),
                Math.Max(1, noticeSize.Height),
                PixelFormat.Format32bppArgb);
            notice.DrawToBitmap(noticeBitmap, new Rectangle(0, 0, noticeBitmap.Width, noticeBitmap.Height));
            var noticeDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(noticeDir))
            {
                Directory.CreateDirectory(noticeDir);
            }
            noticeBitmap.Save(path, ImageFormat.Png);
            Console.WriteLine($"saved {Path.GetFullPath(path)} ({noticeBitmap.Width}x{noticeBitmap.Height})");
            notice.Close();
            return;
        }

        if (settingsDialog || aboutDialog || closeDialog || shortcutsDialog || passwordDialog)
        {
            using Form modal = closeDialog
                ? new Controls.CloseConfirmDialog()
                : shortcutsDialog
                    ? new Controls.KeyboardShortcutsDialog()
                    : passwordDialog
                        ? new Controls.PasswordDialog("Quarterly-Report.pdf", wrongPassword: true)
                        : settingsDialog
                            ? new Controls.SettingsDialog(
                                new Common.Settings.AppSettings(),
                                _ => { },
                                _ => { },
                                _ => { },
                                () => { })
                            : new Controls.AboutDialog(autoCheckUpdates: false);
            modal.StartPosition = FormStartPosition.Manual;
            modal.Location = window.Location;
            modal.Show(window);
            if (modal is Controls.AboutDialog about && !string.IsNullOrWhiteSpace(aboutState))
            {
                about.ApplyProbeUpdateState(aboutState);
            }
            if (modal is Controls.SettingsDialog settings)
            {
                if (settingsSection is int sec)
                {
                    settings.SetActiveSectionForTest(sec);
                }
                if (!string.IsNullOrEmpty(settingsQuery))
                {
                    settings.SetSearchQueryForTest(settingsQuery);
                }
                if (settingsSaved)
                {
                    settings.TriggerSavedForTest(holdPeakForProbe: true);
                }
            }
            await Task.Delay(150);
            Application.DoEvents();

            var modalSize = modal.ClientSize;
            using var modalBitmap = new Bitmap(Math.Max(1, modalSize.Width), Math.Max(1, modalSize.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            modal.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
            var outDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }
            modalBitmap.Save(path, ImageFormat.Png);
            modal.Close();
            return;
        }

        if (onboardingDialog)
        {
            using var onboarding = window.CreateOnboardingDialogForProbe();
            onboarding.StartPosition = FormStartPosition.Manual;
            onboarding.Location = window.Location;
            onboarding.Show(window);
            if (onboardingStep is int step)
            {
                onboarding.SelectStep(step);
            }
            await Task.Delay(180);
            Application.DoEvents();
            var modalSize = onboarding.ClientSize;
            using var modalBitmap = new Bitmap(Math.Max(1, modalSize.Width), Math.Max(1, modalSize.Height), PixelFormat.Format32bppArgb);
            onboarding.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
            var outDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }
            modalBitmap.Save(path, ImageFormat.Png);
            onboarding.Close();
            return;
        }

        if (extractDialog)
        {
            using var dialog = new Controls.ExtractPagesDialog(pageCount: 6, initialPageZeroBased: 1, openAfterSave: true);
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = window.Location;
            dialog.Show(window);
            await Task.Delay(250);
            Application.DoEvents();
            var modalSize = dialog.ClientSize;
            using var modalBitmap = new Bitmap(Math.Max(1, modalSize.Width), Math.Max(1, modalSize.Height), PixelFormat.Format32bppArgb);
            dialog.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
            var outDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }
            modalBitmap.Save(path, ImageFormat.Png);
            Console.WriteLine($"saved {Path.GetFullPath(path)} ({modalBitmap.Width}x{modalBitmap.Height})");
            dialog.Close();
            return;
        }

        if (exportAnnotationsGallery)
        {
            var target = window.ExportAnnotationsForProbe;
            if (target is null)
            {
                Console.Error.WriteLine("shot: no annotations available for the export gallery capture");
                return;
            }
            await Task.Delay(1200);
            Application.DoEvents();
            using var dialog = new Controls.ExportAnnotationsDialog(
                target.Value.DocumentName,
                target.Value.HighlightCount,
                target.Value.BookmarkCount);
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(
                window.Left + Math.Max(0, (window.Width - dialog.Width) / 2),
                window.Top + Math.Max(0, (window.Height - dialog.Height) / 2));
            dialog.Show(window);
            await Task.Delay(250);
            Application.DoEvents();

            var client = window.ClientSize;
            using var composite = new Bitmap(
                Math.Max(1, client.Width),
                Math.Max(1, client.Height),
                PixelFormat.Format32bppArgb);
            window.DrawToBitmap(composite, new Rectangle(0, 0, composite.Width, composite.Height));
            using (var graphics = Graphics.FromImage(composite))
            {
                var dim = Theme.IsDark
                    ? Services.ModalBackdrop.DarkDimOpacity
                    : Services.ModalBackdrop.LightDimOpacity;
                using var veil = new SolidBrush(Color.FromArgb((int)Math.Round(255 * dim), Color.Black));
                graphics.FillRectangle(veil, 0, 0, composite.Width, composite.Height);

                var modalSize = dialog.ClientSize;
                using var modalBitmap = new Bitmap(
                    Math.Max(1, modalSize.Width),
                    Math.Max(1, modalSize.Height),
                    PixelFormat.Format32bppArgb);
                dialog.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
                var x = Math.Max(0, (composite.Width - modalBitmap.Width) / 2);
                var y = Math.Max(0, (composite.Height - modalBitmap.Height) / 2);
                graphics.DrawImageUnscaled(modalBitmap, x, y);
            }
            var galleryDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(galleryDir))
            {
                Directory.CreateDirectory(galleryDir);
            }
            composite.Save(path, ImageFormat.Png);
            Console.WriteLine(
                $"saved {Path.GetFullPath(path)} ({composite.Width}x{composite.Height}) "
                + $"dialog={dialog.Width}x{dialog.Height} counts={target.Value.HighlightCount}/{target.Value.BookmarkCount}");
            dialog.Close();
            return;
        }

        if (accentIntensityGallery)
        {
            await Task.Delay(1200);
            Application.DoEvents();
            using var dialog = window.CreateSettingsDialogForProbe();
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = window.Location;
            dialog.Show(window);
            dialog.SetActiveSectionForTest(1);
            dialog.PreviewAccentIntensityForTest(55);
            await Task.Delay(250);
            Application.DoEvents();

            var client = window.ClientSize;
            using var composite = new Bitmap(
                Math.Max(1, client.Width),
                Math.Max(1, client.Height),
                PixelFormat.Format32bppArgb);
            window.DrawToBitmap(composite, new Rectangle(0, 0, composite.Width, composite.Height));
            using (var graphics = Graphics.FromImage(composite))
            {
                var dim = Theme.IsDark
                    ? Services.ModalBackdrop.DarkDimOpacity
                    : Services.ModalBackdrop.LightDimOpacity;
                using var veil = new SolidBrush(Color.FromArgb((int)Math.Round(255 * dim), Color.Black));
                graphics.FillRectangle(veil, 0, 0, composite.Width, composite.Height);

                var modalSize = dialog.ClientSize;
                using var modalBitmap = new Bitmap(
                    Math.Max(1, modalSize.Width),
                    Math.Max(1, modalSize.Height),
                    PixelFormat.Format32bppArgb);
                dialog.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
                var x = Math.Max(0, (composite.Width - modalBitmap.Width) / 2);
                var y = Math.Max(0, (composite.Height - modalBitmap.Height) / 2);
                graphics.DrawImageUnscaled(modalBitmap, x, y);
            }
            var galleryDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(galleryDir))
            {
                Directory.CreateDirectory(galleryDir);
            }
            composite.Save(path, ImageFormat.Png);
            Console.WriteLine(
                $"saved {Path.GetFullPath(path)} ({composite.Width}x{composite.Height}) "
                + $"dialog={dialog.Width}x{dialog.Height} intensity=55");
            dialog.Close();
            return;
        }

        if (sidePanelTooltipGallery)
        {
            window.EnsureSidePanelCollapsedForProbe();
            await Task.Delay(1200);
            Application.DoEvents();
            window.SetSidePanelHandleHoverForTest(true);
            window.ShowSidePanelHandleTooltipForProbe();
            await Task.Delay(120);
            Application.DoEvents();
            var tip = window.ToolTipForProbe;
            if (tip is null || !tip.IsVisibleForTest)
            {
                Console.Error.WriteLine("shot: sidebar handle tooltip did not become visible");
                return;
            }

            using var windowBitmap = new Bitmap(
                Math.Max(1, window.ClientSize.Width),
                Math.Max(1, window.ClientSize.Height),
                PixelFormat.Format32bppArgb);
            window.DrawToBitmap(windowBitmap, new Rectangle(0, 0, windowBitmap.Width, windowBitmap.Height));
            var tooltipScreen = tip.WindowBoundsForTest.Location;
            var tooltipLocal = window.PointToClient(tooltipScreen);
            const int margin = 24;
            var offsetX = Math.Max(margin, margin - tooltipLocal.X);
            var offsetY = 20;
            var canvasWidth = offsetX + windowBitmap.Width + margin;
            var canvasHeight = windowBitmap.Height + offsetY * 2;
            using var canvas = new Bitmap(canvasWidth, canvasHeight, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(canvas))
            {
                graphics.Clear(Color.Transparent);
                using var windowClip = ThemePainter.RoundedRect(
                    new Rectangle(offsetX, offsetY, windowBitmap.Width, windowBitmap.Height),
                    radius: 10);
                graphics.SetClip(windowClip, System.Drawing.Drawing2D.CombineMode.Replace);
                graphics.DrawImageUnscaled(windowBitmap, offsetX, offsetY);
                graphics.ResetClip();
                tip.DrawForTest(graphics, new Point(offsetX + tooltipLocal.X, offsetY + tooltipLocal.Y));
            }
            var galleryDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(galleryDir))
            {
                Directory.CreateDirectory(galleryDir);
            }
            canvas.Save(path, ImageFormat.Png);
            tip.Dismiss();
            window.SetSidePanelHandleHoverForTest(false);
            Console.WriteLine(
                $"saved {Path.GetFullPath(path)} ({canvas.Width}x{canvas.Height}) "
                + $"window={windowBitmap.Width}x{windowBitmap.Height} tooltip={tip.WindowWidthForTest}x{tip.WindowHeightForTest} at={tooltipLocal}");
            return;
        }

        if (exportAnnotationsDialog)
        {
            using var dialog = new Controls.ExportAnnotationsDialog("CyberGems-Horizon.pdf", highlightCount: 6, bookmarkCount: 3);
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = window.Location;
            dialog.Show(window);
            await Task.Delay(250);
            Application.DoEvents();
            var modalSize = dialog.ClientSize;
            using var modalBitmap = new Bitmap(Math.Max(1, modalSize.Width), Math.Max(1, modalSize.Height), PixelFormat.Format32bppArgb);
            dialog.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
            var outDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }
            modalBitmap.Save(path, ImageFormat.Png);
            Console.WriteLine($"saved {Path.GetFullPath(path)} ({modalBitmap.Width}x{modalBitmap.Height})");
            dialog.Close();
            return;
        }

        if (!string.IsNullOrEmpty(zoomBannerMode))
        {
            if (string.Equals(zoomBannerMode, "fit", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowZoomBannerForTest(1.35f, Strings.Get("FitWidth"), IconKind.FitWidth);
            }
            else if (string.Equals(zoomBannerMode, "rotate", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowHudStatusForTest("90°", IconKind.RotateRight);
            }
            else if (string.Equals(zoomBannerMode, "dark", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowHudStatusForTest(Strings.Get("DarkPageModeOn"), IconKind.InvertColors);
            }
            else if (string.Equals(zoomBannerMode, "bookmark", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowHudStatusForTest(Strings.Get("BookmarkAddedHud"), IconKind.BookmarkFilled);
            }
            else if (string.Equals(zoomBannerMode, "highlight", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowHudStatusForTest(
                    Strings.Get("HighlightAddedHud"),
                    IconKind.Highlight,
                    iconColor: Theme.HighlightColor(Common.Settings.HighlightColors.Yellow));
            }
            else if (string.Equals(zoomBannerMode, "undo", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowHudStatusForTest(Strings.Get("PageUndoneHud"), IconKind.Undo);
            }
            else if (string.Equals(zoomBannerMode, "page-delete", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowHudStatusForTest(Strings.Format("PageDeletedHud", 2), IconKind.Delete);
            }
            else if (string.Equals(zoomBannerMode, "tool", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowHudStatusForTest(Strings.Get("HandToolHud"), IconKind.Hand);
            }
            else if (string.Equals(zoomBannerMode, "save", StringComparison.OrdinalIgnoreCase))
            {
                window.ShowHudStatusForTest(Strings.Format("SavedAsStatus", "multipage.pdf").TrimEnd('.'), IconKind.Save);
            }
            else
            {
                window.ShowZoomBannerForTest(1.59f, modeBadge: null, IconKind.ZoomIn);
            }
            await Task.Delay(250);
            Application.DoEvents();
        }

        if (unsavedDialog)
        {
            using var dialog = new Controls.UnsavedDocumentDialog(Strings.Get("MergedDocumentTitle"));
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = window.Location;
            dialog.Show(window);
            await Task.Delay(350);
            Application.DoEvents();
            var modalSize = dialog.ClientSize;
            using var modalBitmap = new Bitmap(Math.Max(1, modalSize.Width), Math.Max(1, modalSize.Height), PixelFormat.Format32bppArgb);
            dialog.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
            var outDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(outDir))
            {
                Directory.CreateDirectory(outDir);
            }
            modalBitmap.Save(path, ImageFormat.Png);
            Console.WriteLine($"saved {Path.GetFullPath(path)} ({modalBitmap.Width}x{modalBitmap.Height})");
            dialog.Close();
            return;
        }

        if (mergeDialog || mergeEmpty)
        {
            var samplePaths = new List<string>();
            var tempSample = Path.Combine(Path.GetTempPath(), "cyberpdf-merge-sample-2.pdf");
            if (!mergeEmpty)
            {
                var multipage = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "multipage.pdf");
                if (File.Exists(multipage))
                {
                    samplePaths.Add(Path.GetFullPath(multipage));
                    try { File.Copy(Path.GetFullPath(multipage), tempSample, overwrite: true); samplePaths.Add(tempSample); } catch { }
                }
            }
            try
            {
                using var dialog = window.CreateMergeDialogForProbe(samplePaths);
                if (!mergeEmpty && samplePaths.Count >= 2)
                {
                    dialog.SetPageRangeForTest(1, "1-3, 5");
                }
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = window.Location;
                dialog.Show(window);
                await Task.Delay(500);
                Application.DoEvents();
                var modalSize = dialog.ClientSize;
                using var modalBitmap = new Bitmap(Math.Max(1, modalSize.Width), Math.Max(1, modalSize.Height), PixelFormat.Format32bppArgb);
                dialog.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
                var outDir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(outDir))
                {
                    Directory.CreateDirectory(outDir);
                }
                modalBitmap.Save(path, ImageFormat.Png);
                Console.WriteLine($"saved {Path.GetFullPath(path)} ({modalBitmap.Width}x{modalBitmap.Height})");
                dialog.Close();
            }
            finally
            {
                try { if (File.Exists(tempSample)) File.Delete(tempSample); } catch { }
            }
            return;
        }

        if (pageMenu)
        {
            if (window.HasDocument)
            {
                await Task.Delay(1200);
            }
            Application.DoEvents();
            window.ShowPageContextMenuForTest();
            await Task.Delay(250);
            Application.DoEvents();
            if (window.ActivePageMenuForTest is { IsDisposed: false, Visible: true } menu)
            {
                var outDir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(outDir))
                {
                    Directory.CreateDirectory(outDir);
                }
                using var menuBitmap = new Bitmap(Math.Max(1, menu.Width), Math.Max(1, menu.Height), PixelFormat.Format32bppArgb);
                menu.DrawToBitmap(menuBitmap, new Rectangle(0, 0, menuBitmap.Width, menuBitmap.Height));
                menuBitmap.Save(path, ImageFormat.Png);
                Console.WriteLine($"saved {Path.GetFullPath(path)} ({menuBitmap.Width}x{menuBitmap.Height})");
                menu.Close();
            }
            return;
        }

        if (propertiesDialog)
        {
            var propsDialog = await window.CreatePropertiesDialogForProbeAsync();
            if (propsDialog is not null)
            {
                using (propsDialog)
                {
                    propsDialog.StartPosition = FormStartPosition.Manual;
                    propsDialog.Location = window.Location;
                    propsDialog.Show(window);
                    await Task.Delay(150);
                    Application.DoEvents();
                    var modalSize = propsDialog.ClientSize;
                    using var modalBitmap = new Bitmap(Math.Max(1, modalSize.Width), Math.Max(1, modalSize.Height), PixelFormat.Format32bppArgb);
                    propsDialog.DrawToBitmap(modalBitmap, new Rectangle(0, 0, modalBitmap.Width, modalBitmap.Height));
                    var outDir = Path.GetDirectoryName(Path.GetFullPath(path));
                    if (!string.IsNullOrEmpty(outDir))
                    {
                        Directory.CreateDirectory(outDir);
                    }
                    modalBitmap.Save(path, ImageFormat.Png);
                    propsDialog.Close();
                }
            }
            return;
        }

        if (sidePanelHover)
        {
            window.ShowSidePanel(0);
            for (var i = 0; i < 40 && window.SidePanelReadyCount == 0; i++)
            {
                await Task.Delay(100);
            }
            await Task.Delay(600);
            window.SetSidePanelHandleHoverForTest(true);
            await Task.Delay(250);
        }
        else if (panelTab is int tab)
        {
            // Opt into the side panel and give the thumbnails time to render.
            window.ShowSidePanel(tab);
            for (var i = 0; i < 40 && window.SidePanelReadyCount == 0; i++)
            {
                await Task.Delay(100);
            }
            await Task.Delay(600);
        }
        else if (searchTerm is not null)
        {
            // A search screenshot has to run the search and wait for extraction,
            // which happens page by page on the PDFium thread.
            window.SelfTestSearch(searchTerm);

            // Wait until the count stops moving: stopping at the first hit would
            // capture a partially searched multi-page document.
            var last = -1;
            for (var i = 0; i < 100; i++)
            {
                await Task.Delay(100);
                if (window.SelfTestMatchCount == last)
                {
                    break;
                }
                last = window.SelfTestMatchCount;
            }
            await Task.Delay(700);
        }
        else if (selectText)
        {
            // A screenshot of the selection has to select first, and extraction is
            // asynchronous, so the wait below doubles as the settle time.
            window.DocumentViewer.SelectAllOnCurrentPage();
            await Task.Delay(2500);
        }
        else if (thumbMenu)
        {
            window.ShowSidePanel(0);
            for (var i = 0; i < 40 && window.SidePanelReadyCount == 0; i++)
            {
                await Task.Delay(100);
            }
            await Task.Delay(400);
            Application.DoEvents();
            window.ShowThumbnailContextMenuForTest(0);
            await Task.Delay(250);
            Application.DoEvents();

            var thumbDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(thumbDir))
            {
                Directory.CreateDirectory(thumbDir);
            }
            if (window.ActiveThumbnailMenuForTest is { IsDisposed: false, Visible: true } menu)
            {
                using var menuBitmap = new Bitmap(Math.Max(1, menu.Width), Math.Max(1, menu.Height), PixelFormat.Format32bppArgb);
                menu.DrawToBitmap(menuBitmap, new Rectangle(0, 0, menuBitmap.Width, menuBitmap.Height));
                menuBitmap.Save(path, ImageFormat.Png);
                Console.WriteLine($"saved {Path.GetFullPath(path)} ({menuBitmap.Width}x{menuBitmap.Height})");
                menu.Close();
            }
            return;
        }
        else if (tooltipShot)
        {
            await Task.Delay(window.HasDocument ? 1200 : 300);
            Application.DoEvents();
            var tipDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(tipDir))
            {
                Directory.CreateDirectory(tipDir);
            }
            window.CaptureToolTipForTest(path);
            Console.WriteLine($"saved {Path.GetFullPath(path)}");
            return;
        }
        else if (moreMenu)
        {
            await Task.Delay(window.HasDocument ? 1500 : 300);
            Application.DoEvents();
            window.ShowMoreMenuForTest();
            await Task.Delay(250);
            Application.DoEvents();

            var moreDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(moreDir))
            {
                Directory.CreateDirectory(moreDir);
            }
            if (window.ActiveMoreMenuForTest is { IsDisposed: false, Visible: true } menu)
            {
                using var menuBitmap = new Bitmap(Math.Max(1, menu.Width), Math.Max(1, menu.Height), PixelFormat.Format32bppArgb);
                menu.DrawToBitmap(menuBitmap, new Rectangle(0, 0, menuBitmap.Width, menuBitmap.Height));
                menuBitmap.Save(path, ImageFormat.Png);
                Console.WriteLine($"saved {Path.GetFullPath(path)} ({menuBitmap.Width}x{menuBitmap.Height})");

                var helpItem = menu.Items.OfType<ToolStripMenuItem>()
                    .FirstOrDefault(i => i.HasDropDownItems
                        && i.DropDownItems.Cast<ToolStripItem>()
                            .Any(sub => (sub.Tag as Controls.ThemedContextMenu.MenuItemVisual)?.InputGestureText == "Ctrl+/"));
                if (helpItem?.DropDown is ToolStripDropDownMenu helpDropDown)
                {
                    helpItem.ShowDropDown();
                    await Task.Delay(200);
                    Application.DoEvents();
                    var helpPath = Path.Combine(
                        moreDir ?? ".",
                        $"more-help-{Path.GetFileNameWithoutExtension(path)}.png");
                    using var helpBitmap = new Bitmap(Math.Max(1, helpDropDown.Width), Math.Max(1, helpDropDown.Height), PixelFormat.Format32bppArgb);
                    helpDropDown.DrawToBitmap(helpBitmap, new Rectangle(0, 0, helpBitmap.Width, helpBitmap.Height));
                    helpBitmap.Save(helpPath, ImageFormat.Png);
                    Console.WriteLine($"saved {Path.GetFullPath(helpPath)} ({helpBitmap.Width}x{helpBitmap.Height})");
                }
                menu.Close();
            }
            return;
        }
        else if (toolbarOverflow)
        {
            if (window.HasDocument)
            {
                await Task.Delay(2500);
            }
            else
            {
                await Task.Delay(250);
            }
            Application.DoEvents();
            window.ShowToolbarOverflowForTest();
            await Task.Delay(250);
            Application.DoEvents();

            var overflowDir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(overflowDir))
            {
                Directory.CreateDirectory(overflowDir);
            }
            var mainSize = window.ClientSize;
            using var mainBitmap = new Bitmap(Math.Max(1, mainSize.Width), Math.Max(1, mainSize.Height), PixelFormat.Format32bppArgb);
            window.DrawToBitmap(mainBitmap, new Rectangle(0, 0, mainBitmap.Width, mainBitmap.Height));
            mainBitmap.Save(path, ImageFormat.Png);
            Console.WriteLine($"saved {Path.GetFullPath(path)} ({mainBitmap.Width}x{mainBitmap.Height})");

            if (window.ActiveToolbarOverflowMenuForTest is { IsDisposed: false, Visible: true } menu)
            {
                var menuPath = Path.Combine(
                    overflowDir ?? ".",
                    $"overflow-menu-{Path.GetFileNameWithoutExtension(path)}.png");
                using var menuBitmap = new Bitmap(Math.Max(1, menu.Width), Math.Max(1, menu.Height), PixelFormat.Format32bppArgb);
                menu.DrawToBitmap(menuBitmap, new Rectangle(0, 0, menuBitmap.Width, menuBitmap.Height));
                menuBitmap.Save(menuPath, ImageFormat.Png);
                Console.WriteLine($"saved {Path.GetFullPath(menuPath)} ({menuBitmap.Width}x{menuBitmap.Height})");
                menu.Close();
            }
            return;
        }
        else if (window.HasDocument)
        {
            await Task.Delay(3500);
        }
        else
        {
            await Task.Delay(250);
        }

        // Print the state the capture is about to record, so a suspicious image
        // can be told apart from a broken view.
        Console.WriteLine($"capture state: document={(window.HasDocument ? "open" : "none")} " +
                          $"page={(window.HasDocument ? window.DocumentViewer.FirstVisiblePage + 1 : 0)} " +
                          $"zoom={window.DocumentViewer.Zoom:P0} scroll={window.DocumentViewer.ScrollY} " +
                          $"content={window.DocumentViewer.ContentHeight}");

        var size = window.ClientSize;
        using var bitmap = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppArgb);
        window.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        window.CompositeZoomBannerForTest(bitmap);

        // Intentionally only DrawToBitmap: the capture must show what the real
        // OnPaint path produces, not a second, parallel painting of the document
        // surface. If a page is missing here, the on-screen paint is broken too.

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        bitmap.Save(path, ImageFormat.Png);
        Console.WriteLine($"saved {Path.GetFullPath(path)} ({bitmap.Width}x{bitmap.Height})");
    }

    /// <summary>
    /// Release body used by <c>--update-notice</c>. It mirrors the shape the
    /// suite publishes: a bilingual details block, an install section and a
    /// download table, all of which the parser has to drop.
    /// </summary>
    private const string SampleReleaseBody = """
        ## CyberPDF v0.5.0: Release Notes

        ### What's new in this release

        - The first page paints before the rest of the document finishes loading, so opening a large file no longer shows an empty canvas.
        - Text selection keeps its order across pages and copies as a single block instead of one fragment per page.
        - Search highlights stay anchored to their page after a zoom change, a rotation or a jump to another tab.
        - The side panel remembers its width, its active tab and the scroll position of the thumbnails for every document.
        - Bookmarks can be renamed in place, and the rename is undone with a single Ctrl+Z like any other edit.
        - Printing reports the page it is working on, and cancelling a job releases the printer without leaving a ghost process behind.
        - The update notice shows the full list of changes for the release instead of the first few lines.
        - Portable builds keep their settings next to the executable, so moving the folder keeps the profile.

        <details>
        <summary>Ver notas de la versión en Español</summary>

        ### Novedades de esta versión

        - La primera página se pinta antes de que el resto del documento termine de cargar, así que abrir un archivo grande ya no muestra un lienzo vacío.
        - La selección de texto conserva su orden entre páginas y se copia como un solo bloque en lugar de un fragmento por página.
        - Las coincidencias de búsqueda siguen ancladas a su página después de cambiar el zoom, girar la vista o saltar a otra pestaña.
        - El panel lateral recuerda su ancho, su pestaña activa y la posición de las miniaturas para cada documento.
        - Los marcadores se pueden renombrar en el sitio, y el cambio se deshace con un solo Ctrl+Z como cualquier otra edición.
        - La impresión informa la página en la que trabaja, y cancelar un trabajo libera la impresora sin dejar un proceso fantasma.
        - El aviso de actualización muestra la lista completa de cambios de la versión en lugar de las primeras líneas.
        - Las versiones portables guardan su configuración junto al ejecutable, así que mover la carpeta conserva el perfil.

        </details>

        ### Before you install

        - This release is not code-signed.

        ### Downloads & Packages

        | File | Description |
        | :--- | :--- |
        | CyberPDF-Setup-0.5.0.exe | Installer |
        """;
}
