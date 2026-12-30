// Static keyboard inventory guard (suite Keyboard Everywhere, layer 1).
// Pins the documented local shortcuts to their dispatch sites, scans for
// same-line two-positive-modifier chords (reserved for system-wide hotkeys;
// Ctrl+Shift+T reopen-tab is the platform-convention exemption), and pins
// the (currently empty) global hotkey registration set. Runtime behaviour
// is covered by tests/CyberPDF.E2E/KeyboardEndToEndTests.cs, including the
// F1 About and Ctrl+, Settings dialogs (located by native HWND on the shared
// desktop, see SUITE-KEYBOARD.md CP-KB-001).
// Run: node --test scripts/keyboard-inventory.checks.mjs
import { test } from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const read = (rel) => fs.readFileSync(path.join(root, rel), 'utf8');

const main = read('src/CyberPDF.UI/MainWindow.cs');
const about = read('src/CyberPDF.UI/Controls/AboutDialog.cs');
const settingsDialog = read('src/CyberPDF.UI/Controls/SettingsDialog.cs');
const closeConfirm = read('src/CyberPDF.UI/Controls/CloseConfirmDialog.cs');
const pageViewer = read('src/CyberPDF.UI/Controls/PageViewer.cs');
const onboarding = read('src/CyberPDF.UI/Controls/OnboardingDialog.cs');
const shortcutsSheet = read('src/CyberPDF.UI/Controls/KeyboardShortcutsSheet.cs');
const shortcutsDialog = read('src/CyberPDF.UI/Controls/KeyboardShortcutsDialog.cs');
const trayController = read('src/CyberPDF.UI/Services/TrayController.cs');
const keyHintButton = read('src/CyberPDF.UI/Controls/KeyHintButton.cs');
const passwordDialog = read('src/CyberPDF.UI/Controls/PasswordDialog.cs');
const propertiesDialog = read('src/CyberPDF.UI/Controls/DocumentPropertiesDialog.cs');
const updateNotice = read('src/CyberPDF.UI/Controls/UpdateNoticeWindow.cs');

const INVENTORY = [
  { chord: 'Ctrl+O', scope: 'open file', source: main, anchors: ['case Keys.O when e.Control:'] },
  { chord: 'Ctrl+Plus/Minus/0', scope: 'zoom in/out/reset', source: main, anchors: ['case Keys.Oemplus or Keys.Add when e.Control:', 'case Keys.OemMinus or Keys.Subtract when e.Control:', 'case Keys.D0 when e.Control:'] },
  { chord: 'Ctrl+R / Alt+R', scope: 'rotate page', source: main, anchors: ['case Keys.R when e.Control:', 'case Keys.R when e.Alt:'] },
  { chord: 'Ctrl+F', scope: 'search', source: main, anchors: ['case Keys.F when e.Control:'] },
  { chord: 'Ctrl+F', scope: 'settings search', source: settingsDialog, anchors: ['keyData == (Keys.Control | Keys.F)'] },
  { chord: 'ArrowUp/ArrowDown/Enter', scope: 'settings search results', source: settingsDialog, anchors: ['keyData == Keys.Down', 'keyData == Keys.Up', 'keyData == Keys.Enter'] },
  { chord: 'Ctrl+G', scope: 'page jump', source: main, anchors: ['case Keys.G when e.Control:'] },
  { chord: 'Ctrl+E', scope: 'extract pages', source: main, anchors: ['case Keys.E when e.Control:'] },
  { chord: 'Ctrl+,', scope: 'settings dialog', source: main, anchors: ['case Keys.Oemcomma when e.Control:'] },
  { chord: 'Ctrl+/', scope: 'keyboard shortcuts sheet', source: main, anchors: ['case Keys.OemQuestion or Keys.Divide when e.Control:', 'new KeyboardShortcutsDialog()', 'ModalBackdrop.ShowDialog(this, dialog)'] },
  { chord: 'F1', scope: 'about dialog', source: main, anchors: ['case Keys.F1:'] },
  { chord: 'Ctrl+Tab/Ctrl+Shift+Tab', scope: 'tab cycling (convention chords)', source: main, anchors: ['keyData == (Keys.Control | Keys.Tab)', 'keyData == (Keys.Control | Keys.Shift | Keys.Tab)'] },
  { chord: 'Ctrl+T', scope: 'new tab', source: main, anchors: ['case Keys.T when e.Control:'] },
  { chord: 'Ctrl+Shift+T', scope: 'reopen closed tab (convention exemption)', source: main, anchors: ['case Keys.T when e.Control && e.Shift:'] },
  { chord: 'Ctrl+Z', scope: 'undo page edit', source: main, anchors: ['case Keys.Z when e.Control:'] },
  { chord: 'Ctrl+Shift+Z', scope: 'redo page edit (convention exemption)', source: main, anchors: ['case Keys.Z when e.Control && e.Shift:'] },
  { chord: 'Ctrl+Y', scope: 'redo page edit (Windows alias)', source: main, anchors: ['case Keys.Y when e.Control:'] },
  { chord: 'Ctrl+W', scope: 'close tab', source: main, anchors: ['case Keys.W when e.Control:'] },
  { chord: 'F5', scope: 'reload document', source: main, anchors: ['case Keys.F5:'] },
  { chord: 'F11', scope: 'fullscreen', source: main, anchors: ['case Keys.F11:'] },
  { chord: 'Enter/Escape', scope: 'search field commit/clear layering', source: main, anchors: ['case Keys.Enter:', 'case Keys.Escape:'] },
  { chord: 'PageDown/Home/End', scope: 'page viewer scroll keys', source: pageViewer, anchors: ['case Keys.PageDown:', 'case Keys.Home:', 'case Keys.End:'] },
  { chord: 'Escape/Enter', scope: 'about dialog close keys', source: about, anchors: ['if (e.KeyCode is Keys.Escape or Keys.Enter)'] },
  { chord: 'Escape/Enter', scope: 'settings dialog close keys and layered search clear', source: settingsDialog, anchors: ['if ((e.KeyCode is Keys.Escape or Keys.Enter) && HandleDialogKeyDown(e.KeyCode))', 'if (_searchField.TextLength > 0)', 'if (_searchActive)'] },
  { chord: 'Escape/Space', scope: 'close-confirmation cancel/quit', source: closeConfirm, anchors: ['if (keyData == Keys.Escape)', 'if (keyData == Keys.Space && !_rememberRow.Focused)'] },
  { chord: 'Enter/Escape', scope: 'onboarding next/finish and skip/finish', source: onboarding, anchors: ['if (e.KeyCode == Keys.Escape)', 'if (e.KeyCode == Keys.Enter && !e.Shift && !IsKeyboardHandledControl(ActiveControl))'] },
  { chord: 'Enter/Space', scope: 'shared dialog action button activation', source: keyHintButton, anchors: ['if (e.KeyCode is Keys.Space or Keys.Enter)'] },
];

test('every documented local shortcut still exists at its dispatch site', () => {
  const missing = [];
  for (const entry of INVENTORY) {
    for (const anchor of entry.anchors) {
      if (!entry.source.includes(anchor)) {
        missing.push(`${entry.chord} (${entry.scope}): missing anchor "${anchor}"`);
      }
    }
  }
  assert.deepEqual(missing, []);
});

test('no local handler requires two positive modifiers on one line (except the reopen-tab convention)', () => {
  const violations = [];
  const walk = (dir) => {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) walk(full);
      else if (entry.name.endsWith('.cs')) {
        fs.readFileSync(full, 'utf8')
          .split(/\r?\n/)
          .forEach((line, index) => {
            const positives = line.replace(/!=\s*ModifierKeys\.\w+/g, '').replace(/ModifierKeys\.None/g, '');
            if (/ModifierKeys\.(Control|Alt|Shift|Windows)\b[^;]*&&[^;]*ModifierKeys\.(Control|Alt|Shift|Windows)\b/.test(positives)
              || /e\.Control\s*&&[^;]*e\.Shift\b/.test(positives)) {
              // Platform-convention exemptions: Ctrl+Shift+T reopens a closed tab,
              // Ctrl+Shift+Z redoes the last edit.
              if (/Keys\.T when e\.Control && e\.Shift/.test(line)) return;
              if (/Keys\.Z when e\.Control && e\.Shift/.test(line)) return;
              violations.push(`${path.relative(root, full)}:${index + 1}: ${line.trim()}`);
            }
          });
      }
    }
  };
  walk(path.join(root, 'src'));
  assert.deepEqual(violations, []);
});

test('no global hotkey registration exists today (pinned empty set)', () => {
  const hits = [];
  const walk = (dir) => {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      const full = path.join(dir, entry.name);
      if (entry.isDirectory()) walk(full);
      else if (entry.name.endsWith('.cs')) {
        const text = fs.readFileSync(full, 'utf8');
        text.split(/\r?\n/).forEach((line, index) => {
          if (/RegisterHotKey\s*\(/.test(line)) hits.push(`${path.relative(root, full)}:${index + 1}`);
        });
      }
    }
  };
  walk(path.join(root, 'src'));
  assert.deepEqual(hits, [], 'a global RegisterHotKey appeared; enumerate it in SUITE-KEYBOARD.md and this guard');
});


test('dialog action bars use the shared KeyHintButton chip', () => {
  // One shared chip component, one paint path. A second one-off chip would
  // drift from the suite dialog action bar standard, so the guard pins both
  // the component contract and the dialog call sites.
  assert.ok(keyHintButton.includes('public sealed class KeyHintButton : Control'));
  assert.ok(keyHintButton.includes('public string KeyLabel'));
  assert.ok(keyHintButton.includes('public int MeasureWidth(float scale)'));
  assert.ok(keyHintButton.includes('if (e.KeyCode is Keys.Space or Keys.Enter)'));
  assert.ok(keyHintButton.includes('Theme.Surface'));
  assert.ok(keyHintButton.includes('Theme.TextMuted'));
  assert.ok(!/Color\.FromArgb|#[0-9A-Fa-f]{6}/.test(keyHintButton), 'KeyHintButton must use theme tokens, not literal colors');
  // Primary actions show the Enter return glyph; cancels show Esc as text.
  assert.ok(passwordDialog.includes('_acceptButton.KeyLabel = "↵"'));
  assert.ok(passwordDialog.includes('_cancelButton.KeyLabel = "Esc"'));
  assert.ok(propertiesDialog.includes('_okButton.KeyLabel = "↵"'));
  assert.ok(onboarding.includes('_nextButton.KeyLabel = "↵"'));
  assert.ok(shortcutsDialog.includes('_footerCloseButton.KeyLabel = "Esc"'));
  assert.ok(updateNotice.includes('_primaryButton.KeyLabel = "↵"'));
  assert.ok(updateNotice.includes('_cancelButton.KeyLabel = "Esc"'));
  assert.ok(updateNotice.includes("if (e.KeyCode == Keys.Enter && _phase is not (UpdateNoticePhase.Downloading or UpdateNoticePhase.Installing)"));
  assert.ok(updateNotice.includes('private readonly KeyHintButton _primaryButton'));
  assert.ok(updateNotice.includes('private readonly KeyHintButton _cancelButton'));
  assert.ok(shortcutsDialog.includes('private readonly KeyHintButton _footerCloseButton'));
  assert.ok(passwordDialog.includes('private readonly KeyHintButton _acceptButton'));
  assert.ok(passwordDialog.includes('private readonly KeyHintButton _cancelButton'));
  assert.ok(propertiesDialog.includes('private readonly KeyHintButton _okButton'));
  assert.ok(onboarding.includes('private readonly KeyHintButton _nextButton'));
  // No dialog may keep a private key-chip control anymore.
  assert.ok(!shortcutsDialog.includes('private sealed class ShortcutActionButton'));
  assert.ok(!onboarding.includes('private sealed class PrimaryActionButton'));
});

test('keyboard shortcuts sheet is searchable, localized, themed and reachable from Help surfaces', () => {
  assert.ok(shortcutsSheet.includes('internal static IReadOnlyList<ShortcutGroup> Build()'));
  assert.ok(shortcutsSheet.includes('internal static IReadOnlyList<ShortcutGroup> Filter('));
  assert.ok(shortcutsSheet.includes('ShortcutsSheetTitle') && shortcutsSheet.includes('"Ctrl+/"'));
  assert.ok(shortcutsSheet.includes('new ShortcutGroup("general"') && shortcutsSheet.includes('new ShortcutGroup("dialogs"'));
  assert.ok(shortcutsDialog.includes('class KeyboardShortcutsDialog : Form'));
  assert.ok(shortcutsDialog.includes('UndoableTextBox'));
  assert.ok(shortcutsDialog.includes('AccessibleRole = AccessibleRole.Dialog'));
  assert.ok(shortcutsDialog.includes('ShortcutsSearchField'));
  assert.ok(shortcutsDialog.includes('ShortcutsSheetSearch'));
  assert.ok(shortcutsDialog.includes('ShortcutsSheetNoResults'));
  assert.ok(shortcutsDialog.includes('Keys.Escape'));
  assert.ok(shortcutsDialog.includes('Theme.'));
  assert.ok(!/Color\.FromArgb|#[0-9A-Fa-f]{6}/.test(shortcutsDialog), 'shortcuts dialog must use theme tokens, not literal colors');
  assert.ok(main.includes('InputGestureText = "Ctrl+/"'));
  assert.ok(main.includes('CreateKeyboardShortcutsMenuItem'));
  assert.ok((main.match(/CreateKeyboardShortcutsMenuItem\(\)/g) ?? []).length >= 3);
  assert.ok(main.includes('Strings.Get("ShortcutsSheetTitle")'));
  assert.ok(trayController.includes('_onShortcuts'));
  assert.ok(trayController.includes('Strings.Get("ShortcutsSheetTitle")'));
});
