# CyberPDF architecture

The decisions that govern the code, and the measurements they were based on.
Every number here was measured on the development machine, not estimated.

## Why this shape

The project exists because existing readers feel slow or heavy. Three candidate
shells were built and measured with the same page, before any product code was
written:

| Shell, empty window | Startup | Working set | Private |
|---|---|---|---|
| WinForms | 0.57-0.86 s | 51 MB | 16 MB |
| WPF | 1.16-1.46 s | 92 MB | 61 MB |
| Electron | ~0.5 s | 290 MB | 150 MB |

WinForms won on the two metrics that matter for a reader. WPF costs roughly
double the startup and four times the private memory for the same content, and
Electron has a floor of ~290 MB before a document is even open. Foxit Reader 5.3,
the reference point, starts in 0.38 s and uses 64 MB.

## Engine

Chromium's PDFium, prebuilt by `bblanchon/pdfium-binaries`, compiled without V8
and without XFA. Both omissions remove large attack surface, and the DLL is
7.5 MB.

Measured with a real 300-page document and a set of real-world PDFs:

| Operation | Time |
|---|---|
| Open a 300-page document | 1.6 ms |
| Geometry for 300 pages | 13.7 ms |
| Render an A4 page at 125% (warm) | 5.5 ms |
| Render 60 pages at 100% | 213 ms |
| Text layer, ~3,300 characters | 2.6 ms |

The engine is never the bottleneck. What makes a reader feel slow is everything
built on top of it, which is why this project spends its effort on the render
pipeline instead.

Rejected alternatives: managed PDFium wrappers (stale engine, no text layer),
PDFsharp (writer only), MuPDF (no usable .NET binding), `Windows.Data.Pdf` (no
text, links or forms), Electron with PDF.js (wrong footprint).

## Render pipeline

1. One thread, one queue (`PdfEngine`). PDFium is not thread-safe.
2. Documents are opened by streaming with `FPDF_LoadCustomDocument`, so a large
   file is not held in memory.
3. Geometry for every page is resolved up front, which is what lets the scroll
   space exist before anything renders.
4. Renders are split into horizontal bands of at most 1280 pixels. A tall page
   costs several small allocations instead of one large one.
5. PDFium paints directly into the GDI+ bitmap (`FPDFBitmap_CreateEx`), so page
   pixels exist exactly once.
6. Rises and falls of zoom, rotation and size change the render geometry. The
   previous generation is dropped explicitly instead of waiting for the byte
   budget to evict it; without that, stale bands kept about 100 MB resident.
7. Printing streams pages through a bounded one-page look-ahead buffer on the
   same engine thread instead of pre-rendering the whole job, and releases each
   page bitmap before the next page advances. Print rasters skip the engine page
   cache and hand their single bitmap to the spooler without a copy. Memory
   stays flat for long print jobs, and cancellation, engine failures and
   spooler errors unblock and dispose the buffered pages. A 120-page Microsoft
   Print to PDF run peaked at 67 MB private memory with the cache empty
   afterwards, down from a 137 MB peak before print renders bypassed the cache.

## Measured results of the final build

Self-contained folder publish (no .NET runtime required), measured on the
development machine at 150% display scaling with a clean profile:

| Scenario | Working set | Private |
|---|---|---|
| Empty window | 63-69 MB | 20-22 MB |
| Ordinary one-page document | 76-86 MB | 28-30 MB |
| One page 1,200 x 4,069 pt (worst case) | 99-103 MB | 51-52 MB |

Ranges cover repeated runs of the final publish; private memory stays stable
while working set varies with system pressure and shared runtime pages.

Startup to first window measured 2.5-4.6 s across five clean launches (median
3.1 s) in this multi-monitor test session with background work. Earlier
0.24-0.36 s figures came from an older build and a quieter session, so they are
not reused.

Installed package sizes:

| | |
|---|---|
| Installer download | 39 MB (compresses the 121 MB install) |
| Installed | 121 MB |

The worst-case document holds 4 bands, 27 MB of pixels, against a 64 MB cache
budget. After three full scroll passes and six zoom changes the process returns to
a steady state instead of accumulating.

### Single-file packaging costs memory

The same app published as a self-contained single file measured 82 MB private
with an empty window and 114 MB with a document open, against 20-22 MB and
51-52 MB in a folder publish. The single-file host keeps the extracted runtime
mappings alive. Since the suite already ships folder publishes and an installer
compresses them, the single-file bundle was dropped.

## Shipped since phase 0

Phase 0 was a working reader. These arrived afterwards and are part of the
current build:

- Tabs, with a Start tab for recent documents
- Password entry for protected files
- Clickable internal and external links
- Printing and document properties
- The suite-standard More menu and settings modal, including sidebar search
  across sections, labels, options and language aliases
- Page merging with per-file page ranges, page extraction, reorder, rotate and
  delete with per-session Undo/Redo
- Highlights in four colors, personal bookmarks, document outline and a themed
  thumbnail/bookmark side panel with keyboard navigation
- An in-app keyboard shortcuts sheet (`Ctrl+/`) covering the fixed dispatcher
- A redesigned system tray icon, quick menu, tooltip and Dev build badge
- An in-app updater. The About dialog and the tray check GitHub releases, the
  app downloads the installer for the platform and launches it, and the
  download is verified against the SHA-256 published with the release. The
  check runs once per session, three seconds after startup, and can be turned
  off in Settings.

## What is not implemented yet

Still missing, in rough order of value:

- Form filling and signature verification
- Editing text or images inside a page (highlights and personal bookmarks are
  supported; page reorder, rotate, extract and delete exist)
- Session restore of per-tab scroll positions across restarts (paths and
  window state restore already)

