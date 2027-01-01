// Fast, isolated and deterministic smoke check for the CyberPDF shell.
//
// 1. A minimal one-page PDF is written to a fresh temp directory.
// 2. `--diag --diag-out` must exit 0 and the report must show one page,
//    a language and a theme (startup, engine, settings load and diagnostics).
// 3. `--shot` must exit 0 and leave a non-empty PNG (self-painted UI path).
// 4. `--diag --stress` must exit 0 and leave a report after scrolling and
//    zooming, which is where a render-pipeline leak shows up.
// 5. With `--portable`, it additionally runs the full portable pipeline once:
//    publish a Release folder, verify the marker ships, run the published exe
//    and assert its settings land beside the executable.
//
// Pass `--release` to test the Release build (used by CI); without it the
// Debug output is exercised. Tray, hotkeys and interactive dialogs need a real
// desktop session and are covered by manual QA plus the screenshot probes;
// this script guards the startup contract that every other change depends on.
import { spawnSync } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";

// Release workflow hardening (SUITE-SECURITY.md section 6): pinned actions,
// build provenance, SBOM and reusable-workflow pins must stay in place.
{
  const releaseGuard = spawnSync(process.execPath, ["scripts/check-release-workflow.mjs"], { stdio: "inherit" });
  if (releaseGuard.status !== 0) process.exit(1);
}

const portable = process.argv.includes("--portable");
const configuration = process.argv.includes("--release") ? "Release" : "Debug";

const exe = resolve(import.meta.dirname, `../src/CyberPDF.UI/bin/${configuration}/net10.0-windows/CyberPDF.exe`);
if (!existsSync(exe)) {
  console.error(`smoke: FAIL - CyberPDF.exe not found for ${configuration}; run dotnet build CyberPDF.slnx --configuration ${configuration} first`);
  process.exit(1);
}

// The smoke launches its own first instance; a window already running would
// swallow every launch through the single-instance handoff and poison the
// assertions. A dying instance keeps owning that handoff for a moment, so a
// single check is not enough: wait for the process to disappear and only then
// fail with an actionable message instead of confusing output.
function cyberPdfInstanceRunning() {
  return spawnSync("powershell", [
    "-NoProfile",
    "-Command",
    "if (Get-Process -Name CyberPDF -ErrorAction SilentlyContinue) { exit 0 } else { exit 1 }",
  ]).status === 0;
}

const instanceDeadline = Date.now() + 20_000;
while (cyberPdfInstanceRunning() && Date.now() < instanceDeadline) {
  spawnSync("powershell", ["-NoProfile", "-Command", "Start-Sleep -Milliseconds 500"]);
}
if (cyberPdfInstanceRunning()) {
  console.error(`smoke: FAIL - a CyberPDF instance is running; close it (or taskkill /IM CyberPDF.exe /F) and rerun`);
  process.exit(1);
}

// Minimal but structurally valid one-page PDF; object offsets are computed
// while building so the xref table is exact.
function buildMinimalPdf() {
  const objects = [
    "<</Type/Catalog/Pages 2 0 R>>",
    "<</Type/Pages/Kids[3 0 R]/Count 1>>",
    "<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]/Resources<</Font<</F1 4 0 R>>>>/Contents 5 0 R>>",
    "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>",
    "<</Length 44>>stream\nBT /F1 24 Tf 20 100 Td (smoke) Tj ET\nendstream",
  ];
  let body = "%PDF-1.4\n";
  const offsets = [];
  for (const [index, content] of objects.entries()) {
    offsets.push(body.length);
    body += `${index + 1} 0 obj\n${content}\nendobj\n`;
  }
  const xrefStart = body.length;
  let xref = `xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`;
  for (const offset of offsets) {
    xref += `${String(offset).padStart(10, "0")} 00000 n \n`;
  }
  const trailer = `trailer\n<</Size ${objects.length + 1}/Root 1 0 R>>\nstartxref\n${xrefStart}\n%%EOF\n`;
  return Buffer.from(body + xref + trailer, "latin1");
}

const dir = mkdtempSync(join(tmpdir(), "cyberpdf-smoke-"));
const pdfPath = join(dir, "smoke.pdf");
const reportPath = join(dir, "report.txt");
const shotPath = join(dir, "shot.png");
const stressReportPath = join(dir, "stress-report.txt");
let failures = 0;

function check(label, condition, detail = "") {
  if (condition) {
    console.log(`smoke: ok   - ${label}`);
  } else {
    failures++;
    console.error(`smoke: FAIL - ${label}${detail ? ` (${detail})` : ""}`);
  }
}

try {
  writeFileSync(pdfPath, buildMinimalPdf());

  const diag = spawnSync(exe, ["--diag", pdfPath, "--diag-out", reportPath], { timeout: 120_000 });
  check("diag run exits 0", diag.status === 0, `exit=${diag.status}`);
  const report = existsSync(reportPath) ? readFileSync(reportPath, "utf8") : "";
  check("diag report exists", report.length > 0);
  check("diag reports one page", report.includes("document         : 1 page(s)"), report.match(/document\s+:\s.*/)?.[0] ?? "missing");
  check("diag reports a language", /language\s+:\s+\w+/.test(report));
  check("diag reports a theme", /theme\s+:\s+\w+/.test(report));
  check("diag reports process memory", /process\s+:\s+private\s+\d+/.test(report));

  const shot = spawnSync(exe, ["--shot", shotPath, pdfPath], { timeout: 120_000 });
  check("shot run exits 0", shot.status === 0, `exit=${shot.status}`);
  check("shot leaves a non-empty PNG", existsSync(shotPath) && statSync(shotPath).size > 0);

  const stress = spawnSync(exe, ["--diag", "--stress", pdfPath, "--diag-out", stressReportPath], { timeout: 180_000 });
  check("stress run exits 0", stress.status === 0, `exit=${stress.status}`);
  const stressReport = existsSync(stressReportPath) ? readFileSync(stressReportPath, "utf8") : "";
  check("stress report exists", stressReport.length > 0);
  check("stress report reports one page", stressReport.includes("document         : 1 page(s)"));
  check("stress report reports render bands", /render bands\s+:\s+\d+\s+band\(s\)/.test(stressReport));
  check("stress report reports cache and memory", /cache\s+:\s+\d+\s+entry/.test(stressReport) && /process\s+:\s+private\s+\d+/.test(stressReport));
} finally {
  rmSync(dir, { recursive: true, force: true });
}

const settingsDialogPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Controls/SettingsDialog.cs");
const settingsSearchHelperPath = resolve(import.meta.dirname, "../src/CyberPDF.Common/Settings/SettingsSearch.cs");
const settingsResultsViewPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Controls/SettingsSearchResultsView.cs");
const settingsDialogSource = existsSync(settingsDialogPath) ? readFileSync(settingsDialogPath, "utf8") : "";
const settingsSearchHelperSource = existsSync(settingsSearchHelperPath) ? readFileSync(settingsSearchHelperPath, "utf8") : "";
const settingsResultsViewSource = existsSync(settingsResultsViewPath) ? readFileSync(settingsResultsViewPath, "utf8") : "";
check("settings search helper exists", existsSync(settingsSearchHelperPath));
check(
  "settings search helper normalizes, tokenizes and filters",
  settingsSearchHelperSource.includes("Normalize")
    && settingsSearchHelperSource.includes("Tokenize")
    && settingsSearchHelperSource.includes("Filter")
    && settingsSearchHelperSource.includes("SettingsSearchEntry"));
check("settings results view exists", existsSync(settingsResultsViewPath));
check(
  "settings dialog exposes pinned search field with clear button and live status",
  settingsDialogSource.includes("SettingsSearchField")
    && settingsDialogSource.includes("SettingsSearchClearButton")
    && settingsDialogSource.includes("SettingsSearchEmpty")
    && settingsDialogSource.includes("SettingsSearchResultMany")
    && settingsDialogSource.includes("UndoableTextBox")
    && settingsDialogSource.includes("SettingsSearch.Filter")
    && settingsDialogSource.includes("LiveSetting = AutomationLiveSetting.Polite")
    && settingsResultsViewSource.includes("EntryActivated"));
check(
  "settings search keyboard routes Ctrl+F, arrows, Enter and layered Escape",
  settingsDialogSource.includes("keyData == (Keys.Control | Keys.F)")
    && settingsDialogSource.includes("keyData == Keys.Down")
    && settingsDialogSource.includes("keyData == Keys.Up")
    && settingsDialogSource.includes("keyData == Keys.Enter")
    && settingsDialogSource.includes("if (_searchField.TextLength > 0)")
    && settingsDialogSource.includes("HandleDialogKeyDown"));

const onboardingDialogPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Controls/OnboardingDialog.cs");
const onboardingMainPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/MainWindow.Onboarding.cs");
const trayControllerPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Services/TrayController.cs");
check("onboarding dialog source exists", existsSync(onboardingDialogPath));
check("onboarding main helper exists", existsSync(onboardingMainPath));
const onboardingSource = existsSync(onboardingDialogPath) ? readFileSync(onboardingDialogPath, "utf8") : "";
check(
  "onboarding dialog scrolls its body and clamps to the work area",
  onboardingSource.includes("_bodyPanel.AutoScroll = true")
    && onboardingSource.includes("ClampToWorkArea")
    && onboardingSource.includes("FitToWorkArea")
    && onboardingSource.includes("AccessibleRole = AccessibleRole.Dialog")
);
{
  const pickerPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Controls/AppearancePicker.cs");
  const pickerSource = existsSync(pickerPath) ? readFileSync(pickerPath, "utf8") : "";
  const accentTintsPath = resolve(import.meta.dirname, "../src/CyberPDF.Common/Settings/AppSettings.cs");
  const accentTintsSource = existsSync(accentTintsPath) ? readFileSync(accentTintsPath, "utf8") : "";
  const canonical = ["Cyan", "Blue", "Violet", "Pink", "Rose", "Red", "Coral", "Amber", "Green", "Silver"];
  check(
    "settings and onboarding share one appearance card with mini theme previews and tooltip swatches",
    existsSync(pickerPath)
      && pickerSource.includes("ThemeCard")
      && pickerSource.includes("TintSwatch")
      && pickerSource.includes("PickerCardPainter")
      && settingsDialogSource.includes("RenderBodyPanel")
      && settingsDialogSource.includes("_toolTip.Attach(swatch")
      && settingsDialogSource.includes("PickerCardPainter.Paint")
      && onboardingSource.includes("RenderBodyPanel")
      && onboardingSource.includes("_toolTip.Attach(swatch")
      && onboardingSource.includes("PickerCardPainter.Paint")
      && canonical.every(name => accentTintsSource.includes(`public const string ${name} = "`))
      && accentTintsSource.includes("Green or Emerald => Green")
      && accentTintsSource.includes("\"AccentTintPink\"")
      && accentTintsSource.includes("\"AccentTintRed\"")
      && accentTintsSource.includes("\"AccentTintGreen\"")
      && !onboardingSource.includes("OnboardingThemeLabel")
      && !onboardingSource.includes("OnboardingTintLabel"));
  check(
    "tint swatches stay colour-only with tooltip and accessible name",
    pickerSource.includes("AccessibleRole = AccessibleRole.RadioButton")
      && settingsDialogSource.includes("tintCard.AccessibleName = label")
      && onboardingSource.includes("swatch.AccessibleName = label")
      && !settingsDialogSource.includes("class TintCard")
      && !onboardingSource.includes("class TintSwatchControl"));
}
const keyHintButtonPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Controls/KeyHintButton.cs");
const keyHintButtonSource = existsSync(keyHintButtonPath) ? readFileSync(keyHintButtonPath, "utf8") : "";
check(
  "onboarding dialog handles Enter/Escape and focusable custom controls",
  onboardingSource.includes("if (e.KeyCode == Keys.Escape)")
    && onboardingSource.includes("if (e.KeyCode == Keys.Enter && !e.Shift && !IsKeyboardHandledControl(ActiveControl))")
    && onboardingSource.includes("FocusActiveStepControl")
    && keyHintButtonSource.includes("ControlStyles.Selectable")
    && keyHintButtonSource.includes("public sealed class KeyHintButton")
);
check(
  "onboarding dialog is compact and sizes to the active step",
  onboardingSource.includes("ActiveContentBottom")
    && onboardingSource.includes("BodyPaddingBottom")
);
const mainSource = readFileSync(resolve(import.meta.dirname, "../src/CyberPDF.UI/MainWindow.cs"), "utf8");
const onboardingMainSource = existsSync(onboardingMainPath) ? readFileSync(onboardingMainPath, "utf8") : "";
check(
  "settings replays onboarding only after the modal closes",
  settingsDialogSource.includes("ReplayOnboardingRequested = true;")
    && settingsDialogSource.includes("Close();")
    && mainSource.includes("if (dialog.ReplayOnboardingRequested)")
);
const modalBackdropPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Services/ModalBackdrop.cs");
const modalBackdropSource = existsSync(modalBackdropPath) ? readFileSync(modalBackdropPath, "utf8") : "";
check("modal backdrop source exists", existsSync(modalBackdropPath));
check(
  "custom modal dialogs dim the owner window through ModalBackdrop",
  modalBackdropSource.includes("WS_EX_NOACTIVATE")
    && modalBackdropSource.includes("Opacity = Theme.IsDark")
    && mainSource.includes("ModalBackdrop.ShowDialog(")
    && onboardingMainSource.includes("ModalBackdrop.ShowDialog(")
);
{
  const sliderPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Controls/AppearanceSlider.cs");
  const sliderSource = existsSync(sliderPath) ? readFileSync(sliderPath, "utf8") : "";
  const intensityPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Theming/TintIntensity.cs");
  const intensitySource = existsSync(intensityPath) ? readFileSync(intensityPath, "utf8") : "";
  const themeSource = readFileSync(resolve(import.meta.dirname, "../src/CyberPDF.UI/Theming/Theme.cs"), "utf8");
  const settingsSource = readFileSync(resolve(import.meta.dirname, "../src/CyberPDF.Common/Settings/AppSettings.cs"), "utf8");
  check(
    "accent intensity slider persists previews and holds the backdrop through pointer drags",
    existsSync(sliderPath)
      && existsSync(intensityPath)
      && sliderSource.includes("PeekHoldStarted")
      && sliderSource.includes("PeekHoldReleased")
      && sliderSource.includes("PeekHoldCanceled")
      && settingsDialogSource.includes("_intensitySlider.ValueChanged += (_, _) => OnIntensitySliderPreview();")
      && settingsDialogSource.includes("_intensitySlider.ValueCommitted += (_, _) => CommitIntensity();")
      && settingsDialogSource.includes("ModalBackdrop.HoldPeek(this)")
      && settingsDialogSource.includes("ModalBackdrop.ReleasePeek(this)")
      && modalBackdropSource.includes("internal static void HoldPeek")
      && modalBackdropSource.includes("if (IsDisposed || _holdingPeek)")
      && intensitySource.includes("0.35")
      && themeSource.includes("CurrentIntensity")
      && settingsSource.includes("public int ColorIntensity")
      && settingsSource.includes("NormalizeIntensity"));
}
const traySource = existsSync(trayControllerPath) ? readFileSync(trayControllerPath, "utf8") : "";
check("tray pin tip gates on OnboardingCompleted", traySource.includes("OnboardingCompleted") && traySource.includes("NotifyOnboardingCompleted"));
// Closing the pin tip through the field twice (Close then Dispose) crashed with
// a NullReferenceException, because the tip's FormClosed handler had already
// cleared the field. The tip must be released through the guarded helper.
check("tray pin tip is closed through the guarded helper", traySource.includes("CloseTrayPinTip"));
check(
  "no close-then-dispose of the tray pin tip field",
  !/_trayPinTipForm\.Close\(\);\s*_trayPinTipForm\.Dispose\(\)/.test(traySource)
);
check(
  "tray Help flyout follows suite standard keys, changelog URL, keyboard icon and auto-width",
  traySource.includes("TrayOnlineDocs")
    && traySource.includes("TrayFaq")
    && traySource.includes("TrayChangelog")
    && traySource.includes("TrayReportIssue")
    && traySource.includes("TrayCopyDiagnosticInfo")
    && traySource.includes("TrayOfficialWebsite")
    && traySource.includes("TrayKeepVisibleInTray")
    && traySource.includes("ChangelogUrl")
    && traySource.includes("IconKind.Keyboard")
    && traySource.includes("autoSizeWidth: true")
);
check(
  "in-app More Help menu and About share DiagnosticInfo and follow suite standard keys",
  mainSource.includes("BuildMoreHelpItems")
    && mainSource.includes("TrayOnlineDocs")
    && mainSource.includes("TrayFaq")
    && mainSource.includes("TrayChangelog")
    && mainSource.includes("TrayReportIssue")
    && mainSource.includes("TrayCopyDiagnosticInfo")
    && mainSource.includes("TrayOfficialWebsite")
    && mainSource.includes("TrayKeepVisibleInTray")
    && mainSource.includes("TrayCheckUpdates")
    && mainSource.includes("TrayAbout")
    && mainSource.includes("DiagnosticInfo.CopyToClipboard")
    && traySource.includes("DiagnosticInfo.CopyToClipboard")
);

// The publish folder doubles as the portable ZIP source and the installer
// source. The portable marker must ship in the ZIP but never in an installed
// build, or the app resolves portable mode and writes settings beside the exe.
const issSource = existsSync(resolve(import.meta.dirname, "../CyberPDF.iss"))
  ? readFileSync(resolve(import.meta.dirname, "../CyberPDF.iss"), "utf8")
  : "";
const issFilesLine = issSource.split("\n").find((line) => line.includes('Source: "publish-win64'));
check("installer excludes the portable marker", issFilesLine !== undefined && issFilesLine.includes('Excludes: "portable.marker"'));
const installDeleteBlock = /\[InstallDelete\][\s\S]*?(?=\n\[)/.exec(issSource)?.[0] ?? "";
check(
  "installer removes obsolete versioned runtime files on upgrade",
  installDeleteBlock.includes('Type: files; Name: "{app}\\mscordaccore_amd64_amd64_*.dll"'),
);
check(
  "installer upgrade check script exists",
  existsSync(resolve(import.meta.dirname, "../scripts/Test-InstallerUpgrade.ps1")),
);

if (portable) {
  const publishDir = mkdtempSync(join(tmpdir(), "cyberpdf-smoke-portable-"));
  try {
    // The portable pipeline is release-shaped and slow, so it only runs when
    // requested; everything happens inside one temp folder and is removed.
    const publish = spawnSync(
      "powershell",
      ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
       resolve(import.meta.dirname, "Publish-CyberPDF.ps1"), "-OutputDirectory", publishDir],
      { timeout: 600_000 });
    check("portable publish exits 0", publish.status === 0, `exit=${publish.status}`);
    check("portable marker ships", existsSync(join(publishDir, "portable.marker")));
    check("portable pdfium ships", existsSync(join(publishDir, "pdfium.dll")));

    const portablePdf = join(publishDir, "smoke.pdf");
    writeFileSync(portablePdf, buildMinimalPdf());
    const portableReport = join(publishDir, "report.txt");
    const portableRun = spawnSync(join(publishDir, "CyberPDF.exe"),
      ["--diag", portablePdf, "--diag-out", portableReport], { timeout: 120_000 });
    check("portable diag exits 0", portableRun.status === 0, `exit=${portableRun.status}`);
    check("portable diag report exists", existsSync(portableReport) && readFileSync(portableReport, "utf8").includes("1 page(s)"));
    // The marker makes the app store its settings beside the executable; the
    // diag run proves the resolution actually happens at runtime.
    check("portable settings stay beside the exe", existsSync(join(publishDir, "settings.json")));
  } finally {
    rmSync(publishDir, { recursive: true, force: true });
  }
}

{
  const shortcutsModelPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Controls/KeyboardShortcutsSheet.cs");
  const shortcutsDialogPath = resolve(import.meta.dirname, "../src/CyberPDF.UI/Controls/KeyboardShortcutsDialog.cs");
  const shortcutsModelSource = existsSync(shortcutsModelPath) ? readFileSync(shortcutsModelPath, "utf8") : "";
  const shortcutsDialogSource = existsSync(shortcutsDialogPath) ? readFileSync(shortcutsDialogPath, "utf8") : "";
  const trayControllerSource = existsSync(trayControllerPath) ? readFileSync(trayControllerPath, "utf8") : "";
  check("keyboard shortcuts sheet model and dialog exist", existsSync(shortcutsModelPath) && existsSync(shortcutsDialogPath));
  check(
    "keyboard shortcuts sheet is searchable, localized and theme-tokenized",
    shortcutsModelSource.includes("KeyboardShortcutsSheet")
      && shortcutsModelSource.includes("Filter(")
      && shortcutsModelSource.includes("ShortcutsSheetTitle")
      && shortcutsDialogSource.includes("UndoableTextBox")
      && shortcutsDialogSource.includes("ShortcutsSearchField")
      && shortcutsDialogSource.includes("AccessibleRole.Dialog")
      && shortcutsDialogSource.includes("Theme.")
  );
  check(
    "keyboard shortcuts sheet is reachable from Ctrl+/, More > Help, Settings Help, page menu Help and tray Help",
    mainSource.includes("case Keys.OemQuestion or Keys.Divide when e.Control:")
      && mainSource.includes("CreateKeyboardShortcutsMenuItem")
      && mainSource.includes("InputGestureText = \"Ctrl+/\"")
      && mainSource.includes("ShowKeyboardShortcutsDialog")
      && mainSource.includes("new KeyboardShortcutsDialog()")
      && trayControllerSource.includes("_onShortcuts")
      && trayControllerSource.includes("ShortcutsSheetTitle")
  );
}

{
  const inventory = spawnSync(process.execPath, ["--test", "scripts/keyboard-inventory.checks.mjs"], { stdio: "inherit" });
  check("keyboard inventory", inventory.status === 0, `exit=${inventory.status}`);
}

if (failures > 0) {
  console.error(`smoke: ${failures} check(s) failed`);
  process.exit(1);
}
console.log("smoke: all checks passed");
