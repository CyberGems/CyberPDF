**English** · [Español](PRIVACY.es.md)

# Privacy

CyberPDF runs locally and has no backend of its own. It does not create accounts, does not collect telemetry and does not send analytics anywhere. The documents you open never leave your computer.

## What leaves your machine

Your PDFs and annotations stay on your computer. CyberPDF contacts GitHub to check for updates or when you choose to download one.

- **Update check.** Three seconds after the window opens, once per session, CyberPDF reads `https://api.github.com/repos/CyberGems/CyberPDF/releases/latest`. The request carries no document content, no file names and no identifier of yours. GitHub sees your IP address and the app's User-Agent, which includes the installed version (`CyberPDF/<version>`).

You can turn it off in **Settings**. With the automatic check off, nothing is requested at startup; manual checks from **About** and from the tray menu remain available and only run when you click them.

### If you choose to download an update

On an installed build, **Download** fetches the installer from GitHub. CyberPDF verifies the download if GitHub provides a SHA-256 digest. The installer runs only when you select **Install**. On a portable build, **Download** opens the GitHub download or release page in your browser instead.

## What stays on your machine

Everything else, in the app data folder:

- `settings.json`: theme, language, reading preferences and the update-check switch
- `annotations.json`: your text highlights and personal page bookmarks, per document
- `logs/cyberpdf.log`: a size-capped log you can copy from **About** when reporting a problem

Installed builds keep that folder in `%LOCALAPPDATA%\CyberPDF`. Portable builds keep it beside the executable, because the publish ships an empty `portable.marker` file. Uninstalling removes the application; delete the folder to remove the data too.

## Documents and PDFium

Rendering happens entirely on your computer through the bundled PDFium library. The build ships without the V8 JavaScript engine and without XFA support, so neither can run scripts or reach the network. CyberPDF does not open remote documents, does not fetch anything a PDF points to, and does not upload files anywhere.

## Nothing is synced

There is no cloud sync, no backup service and no remote logging. Your highlights, bookmarks and reading position stay in the folder above unless you copy them yourself.

## Default reader registration

If you ask CyberPDF to become your default PDF reader, it writes a per-user registration under `HKCU` in the Windows registry so that opening a `.pdf` file launches it. Nothing about that registration leaves the machine, and uninstalling removes it when it still points at CyberPDF.
