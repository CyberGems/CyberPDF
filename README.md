<p align="center">
  English · <a href="./README.es.md">Español</a>
</p>

<p align="center">
  <a href="https://github.com/CyberGems/CyberPDF">
    <img src="https://cybergems.org/banners/cyberpdf.png" alt="CyberPDF, a fast and lightweight PDF reader for Windows" />
  </a>
</p>

<p align="center">
  <a href="https://github.com/CyberGems/CyberPDF/releases/latest"><img src="https://img.shields.io/badge/Download-Latest%20Release-0891B2?style=for-the-badge" alt="Download Latest Release" /><img src="https://img.shields.io/badge/Windows_10%2F11_(64--bit)-2563EB?style=for-the-badge" alt="Windows 10/11 (64-bit)" /></a>
  &nbsp;<a href="https://github.com/CyberGems/CyberPDF/releases"><img src="https://img.shields.io/badge/All_releases-30363D?style=for-the-badge&logo=github&logoColor=white" alt="All Releases" /></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/License-GPL--3.0--only-1F2428.svg?style=flat-square&color=334155" alt="License: GPL-3.0-only" />&nbsp;
  <img src="https://img.shields.io/badge/Platform-Windows_10%2F11-1F2428.svg?style=flat-square&color=334155" alt="Platform" />&nbsp;
  <img src="https://img.shields.io/badge/.NET-10-1F2428.svg?style=flat-square&logo=dotnet&logoColor=white&color=334155" alt=".NET 10" />&nbsp;
  <a href="https://github.com/CyberGems/CyberPDF/wiki"><img src="https://img.shields.io/badge/Wiki-Documentation-1F2428?style=flat-square&logo=gitbook&logoColor=white&color=334155" alt="Wiki" /></a>&nbsp;
  <a href="https://github.com/CyberGems/CyberPDF/blob/main/CHANGELOG.md"><img src="https://img.shields.io/badge/Changelog-475569?style=flat-square" alt="Changelog" /></a>
</p>

---

<div align="center">

### A fast, lightweight PDF reader for Windows that stays out of your way.

</div>

---

## 📑 Table of Contents

- [👋 Introduction](#-introduction)
- [🖼️ Screenshots](#️-screenshots)
- [📕 Why CyberPDF?](#-why-cyberpdf)
- [✨ Key Features](#-key-features)
- [⬇️ Installation](#️-installation)
- [🧭 Using the App](#-using-the-app)
- [🛠️ Tech Stack & Architecture](#️-tech-stack--architecture)
- [⌨️ Keyboard Shortcuts](#️-keyboard-shortcuts)
- [⭐ Give CyberPDF a Star](#-give-cyberpdf-a-star)
- [❤️ Donate](#️-donate)
- [📄 License](#-license)
- [❓ FAQ](#-faq)
- [🔗 See also](#-see-also)

<details>
<summary><strong>🔗 Related links (outside this README)</strong></summary>

- 🌐 [CyberPDF on GitHub](https://github.com/CyberGems/CyberPDF) — source, releases and issue tracker
- 📚 [Documentation & FAQ — Wiki](https://github.com/CyberGems/CyberPDF/wiki) — guides and troubleshooting
- 💾 [Releases](https://github.com/CyberGems/CyberPDF/releases) — installers, portable builds and changelog
- 🟣 [CyberGems suite](https://github.com/CyberGems) — all open-source apps

</details>

---

## 👋 Introduction

CyberPDF is a fast, lightweight PDF reader for Windows. It opens several documents in tabs, keeps your place when you come back, and lets you highlight text and add personal bookmarks without changing the original PDF. Search, print and organize your reading without leaving the window.

Choose from three themes with 10 accent tints (including Silver) and six interface languages (English, Spanish, German, French, Italian and Portuguese), with no account or cloud service involved.

*Free and open source (GPL-3.0-only): no ads, no tracking, no telemetry and no analytics SDK. Your PDFs and annotations stay on your PC. CyberPDF contacts GitHub for update checks and downloads you request. You can turn off automatic checks in Settings.*

> 🌐 The interface supports multiple languages. See [Languages and localization](https://github.com/CyberGems/CyberPDF/wiki/Languages-and-Localization) for the current list and how to switch.

---

## 🖼️ Screenshots

<img src="./docs/screenshots/main-en.png" alt="CyberPDF main window showing CyberGems Horizon PDF, bookmarks panel and yellow highlight" />

_Reader window in Default theme with the side panel (personal bookmarks and document outline) and a saved text highlight._

See the full screenshot gallery on [cybergems.org](https://cybergems.org/apps/cyberpdf#screenshots).

---

## 📕 Why CyberPDF?

Most lightweight readers either start fast but lack the tools you use every day, or add those tools and become slow. CyberPDF stays quick and friendly while including tabs, search, page organization, local annotations and printing.

The technical side stays out of sight: PDFium, the PDF engine Chromium uses, runs inside a native Windows window, so there is no browser runtime to load. See [Features](https://github.com/CyberGems/CyberPDF/wiki/Features) for every tool and [docs/architecture.md](docs/architecture.md) for the rendering design and measurements.

---

## ✨ Key Features

- **Fast, friendly reading.** Starts quickly and scrolls smoothly even on large documents, with Continuous, Single Page and Two Pages layouts, 10% to 800% zoom, fit modes, rotation and a dark page filter.
- **Tabs and sessions.** Keep several PDFs open in one window, switch through a searchable tab switcher, reopen closed tabs and restore the previous session when you want it.
- **Search and navigation.** Floating search with match case, whole word, a live match counter and `F3` navigation, plus thumbnails, the document outline, personal bookmarks and `Ctrl+G` page jump.
- **Page organization.** Reorder thumbnails, rotate or delete pages, extract ranges, merge PDFs with per-file page ranges, and undo or redo page edits before saving.
- **Local annotations.** Highlights in four colors and personal bookmarks are saved per document on your PC and are not embedded in the PDF, so other readers do not show them. **Save document as...** keeps a matching annotation copy inside CyberPDF, and **Export annotations...** writes them to a shareable Markdown file with independent highlight and bookmark toggles.
- **Private by design.** No accounts, cloud sync, telemetry or analytics, and PDFs cannot run scripts inside the reader. The optional update check is the only automatic network request.
- **Ready for every day.** Three themes with ten accent tints and adjustable intensity, six interface languages, searchable Settings, a keyboard shortcuts sheet, Explorer actions and a tray icon.

See [Features](https://github.com/CyberGems/CyberPDF/wiki/Features) for every control and detail.

---

## ⬇️ Installation

### Install (Recommended)

1. Download the latest installer from [Releases](https://github.com/CyberGems/CyberPDF/releases/latest).
2. Run `CyberPDF-Setup-<version>.exe`. It needs no administrator rights and can associate `.pdf` files with CyberPDF.
3. Launch CyberPDF. No .NET runtime or developer tools are needed: the published build is self-contained.

### Portable Version

- Download `CyberPDF-v<version>-Portable-win-x64.zip` from the [latest release](https://github.com/CyberGems/CyberPDF/releases/latest).
- Extract it to any folder and run `CyberPDF.exe`.
- The publish ships an empty `portable.marker` file: settings, highlights and logs are stored beside the executable, so the folder travels on a USB drive. Delete that file (or use the installer) for a per-user install, where data lives in `%LOCALAPPDATA%\CyberPDF`.

### 🛡️ Windows SmartScreen

Windows may warn the first time you run the installer because the app is not code-signed yet. The source is public, so you can inspect exactly what it does. When Smart App Control is on, Windows refuses unsigned programs; see the [code signing policy](https://github.com/CyberGems/.github/blob/main/CODE_SIGNING.md). Verify the download with the SHA-256 checksums in the release notes.

---

## 🧭 Using the App

You start on the Start tab with your recent files. Open a PDF with `Ctrl+O`, drop it into the window, or pass a path on the command line. Pick Continuous, Single Page or Two Pages from the toolbar, then use the side panel for thumbnails, bookmarks and the document outline.

Highlights and bookmarks are stored locally per document, so no account is needed. They stay in CyberPDF's local annotations store on this PC: **Save document as...** creates a byte-exact copy of the PDF and keeps the annotations for that copy inside CyberPDF, but they are not embedded in the file and other PDF readers will not show them. Protected PDFs ask for a password in a themed prompt, and the last page, zoom and rotation come back when you reopen a document.

For the full walkthrough, see [How Do You Use CyberPDF?](https://github.com/CyberGems/CyberPDF/wiki/How-Do-You-Use).

---

## 🛠️ Tech Stack & Architecture


### System Requirements

| Requirement | Minimum |
|---|---|
| **Operating system** | Windows 10 (64-bit) or later |
| **Architecture** | x64 |
| **Processor** | Dual-core 2 GHz or equivalent |
| **Memory** | 2 GB |
| **Disk space** | ~125 MB |
| **Runtime** | None (self-contained build) |
| **Privileges** | Standard user |

### Runtime

CyberPDF is a WinForms application on .NET 10 that calls Chromium's PDFium through direct P/Invoke. The published build is self-contained, so Windows does not need a .NET runtime installed.

### Why it is fast

CyberPDF calls Chromium's PDFium directly from a native WinForms window and renders only visible pages in horizontal bands, so pixels exist once in memory and memory stays steady. See [docs/architecture.md](docs/architecture.md) for the single engine thread, banded layout, 64 MB default cache and the measurements behind these choices.

### Measured

Self-contained folder build on the development machine, clean profile, 150% display scaling. These are measured results, not estimates:

| | |
|---|---|
| Startup to first window | ~2.5-4.6 s |
| Memory, empty window | 20-22 MB private (63-69 MB working set) |
| Memory, ordinary document | 28-30 MB private (76-86 MB working set) |
| Memory, worst-case tall page | 51-52 MB private (99-103 MB working set) |
| Installer download | 39 MB |
| Installed | 121 MB |

See [docs/architecture.md](docs/architecture.md) for the detailed measurements and the alternatives that were rejected.

### Building from source

Requirements: Windows 10 or later (64-bit), .NET SDK 10, and PowerShell 5.1 or later.

```powershell
# Restore the native engine (downloads and verifies PDFium)
./scripts/Fetch-Pdfium.ps1

# Build and run
dotnet build CyberPDF.slnx -c Release
./src/CyberPDF.UI/bin/Release/net10.0-windows/CyberPDF.exe

# Run without building separately, optionally opening a document
dotnet run --project src/CyberPDF.UI/CyberPDF.UI.csproj -c Release -- document.pdf

# Tests (unit and integration; the desktop end-to-end test is excluded)
dotnet test CyberPDF.slnx -c Release --filter "FullyQualifiedName!~CyberPDF.E2E"

# Desktop end-to-end test: launches the real window and drives it with UI Automation
node scripts/e2e.mjs --release

# Self-contained folder build
./scripts/Publish-CyberPDF.ps1
```

### Verifying a build

Two hidden modes check a build on a real machine:

```powershell
# Print layout, band and memory metrics for a document
CyberPDF.exe --diag document.pdf --diag-out report.txt

# Same, but scroll and zoom first, which is where a leak would show
CyberPDF.exe --diag --stress document.pdf --diag-out report.txt

# Save the window as the app paints it
CyberPDF.exe --shot out.png document.pdf
```

### 🌍 Help translate

Found a wording issue or a better translation? Open a pull request against one language catalog in this repository. Change only the translated value, keep one language per pull request, and run the localization check before submitting. See the [translation guide](https://cybergems.org/translations/) or the [catalog path and check command](https://github.com/CyberGems/CyberPDF/wiki/Languages-and-Localization).

---

## ⌨️ Keyboard Shortcuts

Press `Ctrl+/` inside the app for the searchable shortcut sheet, or see [Keyboard Shortcuts](https://github.com/CyberGems/CyberPDF/wiki/Keyboard-Shortcuts) for the full list.

| Keys | Action |
|---|---|
| `Ctrl+O` / `Ctrl+P` | Open / print |
| `Ctrl+F` / `Ctrl+G` | Search / go to page |
| `Ctrl+S` / `Ctrl+T` | Save a copy / new tab |
| `Ctrl+B` / `Alt+L` | Bookmark / highlight |
| `F4` / `Ctrl+,` | Side panel / Settings |

---

## ⭐ Give CyberPDF a Star

Enjoying **CyberPDF**? Leave a ⭐ on GitHub to support development and help others find it.

<p align="center">
  <a href="https://github.com/CyberGems/CyberPDF">
    <img src="https://cybergems.org/media/star/cyberpdf-star-en.gif" alt="Give CyberPDF a Star on GitHub" width="680" />
  </a>
</p>

---

## ❤️ Donate

**CyberPDF** is 100% free and open source. If it helps you, please consider [donating](https://cybergems.org/donate) or [starring the repo on GitHub](https://github.com/CyberGems/CyberPDF) to support continued development. [Read the full story](https://cybergems.org/about/) behind the project. Thank you! 🙏

<p align="center">
  <a href="https://github.com/sponsors/CyberGems"><img src="https://img.shields.io/badge/Sponsor-GitHub-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white" alt="Sponsor CyberGems on GitHub" /></a>
</p>

<p align="center">
  <a href="https://www.paypal.com/donate/?hosted_button_id=M4PY3UPJA5Y6Q"><img src="https://img.shields.io/badge/Donate-PayPal-0070BA?style=for-the-badge&logo=paypal" alt="Donate via PayPal" /></a>
</p>

<p align="center">
  <a href="https://ko-fi.com/cybergems"><img src="https://img.shields.io/badge/Support_me_on_Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Support me on Ko-fi" /></a>
</p>

<p align="center">
  <a href="https://buymeacoffee.com/cybergems"><img src="https://img.shields.io/badge/Buy%20Me%20a%20Coffee-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=black" alt="Buy Me a Coffee" /></a>
</p>

<div align="center">

<details>
<summary><b>Crypto donations (BTC, ETH, USDT, LTC, DOGE) — click to view addresses</b></summary>

| Asset | Address | QR |
|---|---|---|
| **<img src="src/assets/donate/btc.svg" width="18" height="18" alt="" />&nbsp;&nbsp;BTC** | <pre><code>bc1q5mxzz05nmvsheqzx7970euswta3fksxzcfzag4</code></pre> | <img src="src/assets/donate/qr-btc.png" width="90" height="90" alt="BTC QR" /> |
| **<img src="src/assets/donate/eth.svg" width="18" height="18" alt="" />&nbsp;&nbsp;ETH** | <pre><code>0x79b703Ec0f77493679Fcd280aF3b983E20c580B8</code></pre> | <img src="src/assets/donate/qr-eth.png" width="90" height="90" alt="ETH QR" /> |
| **<img src="src/assets/donate/usdt.svg" width="18" height="18" alt="" />&nbsp;&nbsp;USDT (ERC20 / BEP20)** | <pre><code>0x79b703Ec0f77493679Fcd280aF3b983E20c580B8</code></pre> | <img src="src/assets/donate/qr-eth.png" width="90" height="90" alt="USDT QR" /> |
| **<img src="src/assets/donate/usdt.svg" width="18" height="18" alt="" />&nbsp;&nbsp;USDT (TRC20)** | <pre><code>TSVbSk1HSyZ1NprCnAYiw56ECwXgH887mD</code></pre> | <img src="src/assets/donate/qr-usdt-tron.png" width="90" height="90" alt="USDT TRC20 QR" /> |
| **<img src="src/assets/donate/ltc.svg" width="18" height="18" alt="" />&nbsp;&nbsp;LTC** | <pre><code>LWGnEHgcFCE2BRkzLnsdPDD8Y8ZeDK577X</code></pre> | <img src="src/assets/donate/qr-ltc.png" width="90" height="90" alt="LTC QR" /> |
| **<img src="src/assets/donate/doge.svg" width="18" height="18" alt="" />&nbsp;&nbsp;DOGE** | <pre><code>DRJ8XKP6PiSZ2amMWDeBawkfD2Sy2WTBsy</code></pre> | <img src="src/assets/donate/qr-doge.png" width="90" height="90" alt="DOGE QR" /> |

> ⚠️ Send only the selected asset on the indicated network. Using the wrong network will result in permanent loss of funds.

</details>

</div>

---

## 📄 License

CyberPDF is distributed under the terms of the GNU General Public License v3.0 only (GPL-3.0-only). See [LICENSE](LICENSE) for the full license text. PDFium and its bundled dependencies ship under their own licenses, included with the published build.

This project uses AI coding assistants. See [AI disclosure](AI-DISCLOSURE.md). See the [privacy policy](PRIVACY.md) for what the app stores locally and how it connects to GitHub for updates.

Copyright (C) 2026 CyberGems

---

## ❓ FAQ

For frequently asked questions and troubleshooting, visit the [FAQ](https://github.com/CyberGems/CyberPDF/wiki/FAQ).

---

## 🔗 See also

More free, open-source, privacy-first apps from [**CyberGems**](https://github.com/CyberGems):

| App | Description |
|:---:|---|
| 🕐&nbsp;[**CyberClock**](https://github.com/CyberGems/CyberClock#readme) | Clock, calendar, timers, soundscapes and an optional talking clock in one lightweight app. |
| 📢&nbsp;[**CyberFeeds**](https://github.com/CyberGems/CyberFeeds#readme) | High-performance, local-first RSS and Atom reader built for speed, privacy and clean reading. |
| 🚀&nbsp;[**CyberLauncher**](https://github.com/CyberGems/CyberLauncher#readme) | Windows application launcher with hot corners, scheduler, system monitor and integrated terminal. |
| 💻&nbsp;[**CyberManager**](https://github.com/CyberGems/CyberManager#readme) | Lightweight, high-performance task manager, virtualized and NT-native, a powerful Task Manager alternative. |
| 📝&nbsp;[**CyberNotes**](https://github.com/CyberGems/CyberNotes#readme) | Privacy-focused note-taking app with rich text, folders, tabs and bcrypt-protected local storage. |
| ⚡&nbsp;[**CyberPaste**](https://github.com/CyberGems/CyberPaste#readme) | Privacy-first clipboard manager for text, code, images, HTML and files. |
| 📸&nbsp;[**CyberSnap**](https://github.com/CyberGems/CyberSnap#readme) | Screen capture and annotation suite with vector tools, high-speed OCR, screen recording and color picker. |
| ⭐&nbsp;[**CyberTray**](https://github.com/CyberGems/CyberTray#readme) | High-performance tray launcher with hotspots, system monitoring, process manager and a searchable shelf for apps, files and links. |
| 💫&nbsp;[**CyberViewer**](https://github.com/CyberGems/CyberViewer#readme) | Full-featured image viewer and editor engineered for casual and power users. |
| 🛡️&nbsp;[**CyberWall**](https://github.com/CyberGems/CyberWall#readme) | User-friendly Windows firewall with real-time per-app rules powered by the WFP kernel engine. |

➡️ **[Browse all apps at cybergems.org](https://cybergems.org)**

<div align="center" style="background:#0D0F17; border:1px solid rgba(0,255,255,0.12); border-radius:12px; padding:28px 20px; margin-top:32px;">

### Thanks for using CyberPDF! 🎉

Made by [**CyberGems**](https://cybergems.org)

</div>
