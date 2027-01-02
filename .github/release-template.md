<p align="center">
  <img src="https://raw.githubusercontent.com/CyberGems/CyberPDF/main/src/CyberPDF.UI/Assets/CyberPDF.png" width="120" alt="CyberPDF">
</p>

## 📄 CyberPDF {{VERSION}}: Release Notes

### 🚀 What's new in this release

<!-- LENGTH: GitHub cuts release bodies around 10,000 characters on the releases list page and can split a link or table there, so keep this rendered body under 9,700 characters. `node .github/scripts/validate-release-summary.mjs` enforces it. -->
<!-- changelog-summary:start -->
This release adds Markdown annotation export, accent intensity preview, new-tab exports, sidebar and thumbnail polish, flat-memory printing, tab switcher fixes, tray and DPI corrections, annotation recovery and stronger hardening.
<!-- changelog-summary:end -->

---

### ✨ Key Features & Highlights

**New features**

- 📝 **Markdown annotation export**: export local highlights and personal bookmarks from the More menu or page context menu to a Markdown file, with independent toggles for each section, page numbers and quoted text while the PDF stays untouched
- 🎚️ **Accent intensity and live preview**: adjust accent strength from Soft to Original and hold to preview appearance while the modal veil briefly clears

**Improvements**

- 🗂️ **Exports open in new tabs**: merged, extracted and Save page as PDFs open in their own tab instead of replacing the source, and an already open file is reused
- 🖼️ **Sidebar and tab chrome polish**: thumbnails rotate with pages, the sidebar is capped at 320 px, its handle hover is softer and its tooltip only appears when collapsed, and the add-tab button uses a dashed outline
- ✨ **Smoother lists and taskbar titles**: recent files and tab switcher rows use softer hover, and Windows taskbar titles follow the suite format with an asterisk for unsaved changes
- 🖨️ **Flat-memory printing**: long documents stream through a one-page look-ahead buffer, print rasters stay out of the page cache, and upgrades remove stale runtime files

**Fixes**

- 🌓 **Tab switcher fixes**: search text is readable in the dark and gray themes, and the inline Close all confirmation responds to hover and clicks
- 📌 **Tray pin tip fixes**: clicks outside the tip card pass through, the dragged icon loses its highlight tile, and action buttons and icons match the suite
- 🖥️ **Per-monitor DPI layout**: moving to a monitor with another scale rebuilds pages at the new DPI while keeping the current page and relative position
- 💾 **Annotation safety and clarity**: unreadable annotation files fall back to a recovery copy, save failures stay visible with recovery guidance, and Save As explains that annotations remain local
- 🛡️ **Broader reliability**: hardened reading, links, search, merging and settings handling, added side panel keyboard navigation, and replaced remaining native message boxes with themed dialogs

**Security**

- 🔐 **Verified runtime and release pipeline**: PDFium is checked by SHA-256 on every fetch and cache hit, and a configured VirusTotal upload now fails the release instead of warning

<details>
<summary><b>🇪🇸 Ver notas de la versión en Español</b></summary>

### 🚀 Novedades de esta versión

La versión 1.0 añade exportación de anotaciones a Markdown, vista previa de intensidad del acento, exportaciones en pestañas nuevas, pulido de barra lateral y miniaturas, impresión con memoria estable, correcciones del selector de pestañas, bandeja y DPI, recuperación de anotaciones y más seguridad.

---

### ✨ Novedades destacadas

**Funciones nuevas**

- 📝 **Exportación de anotaciones a Markdown**: exporta resaltados locales y marcadores personales desde el menú Más o el menú contextual de página a un archivo Markdown, con interruptores independientes por sección, números de página y texto citado sin modificar el PDF
- 🎚️ **Intensidad de acento y vista previa**: ajusta la fuerza del acento de Suave a Original y mantén pulsado para previsualizar la apariencia mientras el velo modal se aclara brevemente

**Mejoras**

- 🗂️ **Exportaciones en pestañas nuevas**: los PDF fusionados, extraídos y guardados como página se abren en su propia pestaña sin reemplazar el origen, y se reutiliza un archivo ya abierto
- 🖼️ **Pulido de barra lateral y pestañas**: las miniaturas giran con las páginas, la barra lateral se limita a 320 px, el hover del tirador es más suave y su tooltip solo aparece contraída, y el botón de nueva pestaña usa un contorno discontinuo
- ✨ **Listas más suaves y títulos de tarea**: los archivos recientes y las filas del selector de pestañas usan un hover más suave, y los títulos de la barra de tareas de Windows siguen el formato de la suite con un asterisco para cambios sin guardar
- 🖨️ **Impresión con memoria estable**: los documentos largos se procesan con un búfer de una página, los rásteres de impresión no ocupan la caché de páginas y las actualizaciones eliminan archivos runtime obsoletos

**Correcciones**

- 🌓 **Correcciones del selector de pestañas**: el texto de búsqueda se lee en los temas oscuro y gris, y la confirmación en línea de Cerrar todas responde al hover y a los clics
- 📌 **Correcciones del consejo de bandeja**: los clics fuera de la tarjeta pasan a través, el icono arrastrado pierde su recuadro de resaltado y los botones e iconos de acción siguen la suite
- 🖥️ **Diseño por DPI de monitor**: al pasar a un monitor con otra escala se reconstruyen las páginas a la nueva DPI manteniendo la página actual y la posición relativa
- 💾 **Seguridad y claridad de anotaciones**: los archivos de anotaciones ilegibles recurren a una copia de recuperación, los fallos al guardar se muestran con indicaciones de recuperación y Guardar como explica que las anotaciones siguen siendo locales
- 🛡️ **Fiabilidad general**: endurecido el manejo de lectura, enlaces, búsqueda, fusión y ajustes, añadida navegación por teclado en el panel lateral y sustituidos los cuadros de mensaje nativos restantes por diálogos temáticos

**Seguridad**

- 🔐 **Runtime y flujo de publicación verificados**: PDFium se comprueba con SHA-256 en cada descarga y acierto de caché, y una subida configurada a VirusTotal ahora hace fallar la publicación en lugar de avisar

### ℹ️ Antes de instalar

- **Windows:** esta versión no está firmada. Si SmartScreen avisa, elige **Más información › Ejecutar de todas formas**. Con Smart App Control activado, Windows bloquea programas sin firmar; consulta la [política de firma de código](https://github.com/CyberGems/.github/blob/main/CODE_SIGNING.md). Verifica el SHA256 de abajo.

</details>

---

### ℹ️ Before you install

- **Windows:** this release is not code-signed yet. If SmartScreen warns, choose **More info › Run anyway**. With Smart App Control on, Windows blocks unsigned programs; see the [code signing policy](https://github.com/CyberGems/.github/blob/main/CODE_SIGNING.md). Verify the SHA256.

---

### 📦 Downloads & Packages

> ⬇️ **Direct download:** click a file name to download it now.

| File | Description | Platform |
| :--- | :--- | :--- |
| **[`CyberPDF-Setup-{{VERSION_BARE}}.exe`](https://github.com/CyberGems/CyberPDF/releases/download/{{VERSION}}/CyberPDF-Setup-{{VERSION_BARE}}.exe)** | 🚀 **Recommended Installer** (Inno Setup) | Windows 10 / 11 (x64) |
| **[`CyberPDF-{{VERSION}}-Portable-win-x64.zip`](https://github.com/CyberGems/CyberPDF/releases/download/{{VERSION}}/CyberPDF-{{VERSION}}-Portable-win-x64.zip)** | 💼 **Portable package** (no installation) | Windows 10 / 11 (x64) |

---

### 🔐 VirusTotal and SHA256

> 🇺🇸 🛡️ The report opens on VirusTotal and does not download anything. One or two antivirus providers may flag a safe file while the rest clear it; that is usually a false alarm. The software is threat-free and the [source code is public](https://github.com/CyberGems/CyberPDF). Compare the SHA-256 below with your download.
> 🇪🇸 🛡️ El informe se abre en VirusTotal y no descarga nada. A veces uno o dos proveedores de antivirus marcan un archivo seguro mientras los demás lo dan por limpio; suele ser una falsa alarma. El software está libre de amenazas y el [código es público](https://github.com/CyberGems/CyberPDF). Compara el SHA-256 de abajo con tu descarga.

**Installer**: [View VirusTotal report](https://www.virustotal.com/gui/file/{{INSTALLER_HASH}})

```text
{{INSTALLER_HASH}}
```

**Portable**: [View VirusTotal report](https://www.virustotal.com/gui/file/{{PORTABLE_HASH}})

```text
{{PORTABLE_HASH}}
```

Checksums are also in [SHA256SUMS.txt](https://github.com/CyberGems/CyberPDF/releases/download/{{VERSION}}/SHA256SUMS.txt).

---

📜 **Changelog:** [CHANGELOG.md](https://github.com/CyberGems/CyberPDF/blob/main/CHANGELOG.md).

*Crafted with precision by [CyberGems](https://cybergems.org) · 🇺🇸 Support the project: [Donate](https://cybergems.org/donate) · 🇪🇸 Apoya el proyecto: [Donar](https://cybergems.org/donate)*
