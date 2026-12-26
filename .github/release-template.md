<p align="center">
  <img src="https://raw.githubusercontent.com/CyberGems/CyberPDF/main/src/CyberPDF.UI/Assets/CyberPDF.png" width="120" alt="CyberPDF">
</p>

## 📄 CyberPDF {{VERSION}}: Release Notes

### 🚀 What's new in this release

<!-- changelog-summary:start -->
This release adds four new languages with live switching, a first-run onboarding wizard, a rebuilt tray menu as a floating card, a suite-pattern tab bar with drag-and-drop, in-app updates, real portable mode, session restore, and a robustness pass across rendering, text selection, and printing.
<!-- changelog-summary:end -->

> **New to CyberPDF?** A fast, lightweight PDF reader for Windows, built to open in under half a second.

---

### ✨ Key Features & Highlights

**New features**

- 🌍 **Six-language interface**: German, French, Italian and Brazilian Portuguese join English and Spanish with live switching from Settings, the onboarding wizard and the tray menu, plus language flags, a contribution guide and a cleanup of the catalog keys no source read.
- 🧭 **First-run onboarding and tray pin guide**: a wizard on first launch, an animated tray pinning dialog aligned with the suite taskbar layout, the opt-out checked by default, a direct jump to the Windows 10 tray icon list, and a fix for closing with the tip open.
- ⬆️ **In-app updates**: a full update notice with download and install flow, installed and available version badges in About, a CyberWall-style up-to-date status, and pruning of stale update packages before a new download.
- 💼 **Real portable mode and installer polish**: a publish marker that turns a folder into a portable install, every installer message shown somewhere in the six languages, and an exact comparison of the association command's executable path.
- 🖨️ **Prerendered, responsive printing**: pages rasterize before the job starts and honor rotation and dialog orientation, the prerender runs off the UI thread so the window keeps repainting, and bitmaps are released once after the job ends.

**Improvements**

- 📌 **Tray menu rebuilt as a floating card**: a custom menu with flyouts, themed tooltips that never steal focus, suite-style styling, the status dot moved into the theme palette, and fixes for a flyout opening as a sliver and a maximize repaint regression.
- 🗂️ **Suite-pattern tab bar**: the switcher scales for its anchor monitor, PDFs drop into a specific tab slot, duplicates and menu clamping are fixed, the New Tab button stays reachable when the strip overflows, and thumbnails follow rotation and dark mode.
- 💾 **Session restore, sectioned settings, hardened annotations**: the previous session returns with its open tabs on startup, Settings is rebuilt as a suite-style sectioned modal, and AnnotationStore gains the atomic save and temp hygiene SettingsStore already had.
- 🖱️ **Viewer, dialogs and accessibility**: icon-only toolbar buttons announce localized accessible names, bookmark engine callbacks marshal onto the UI thread, viewer interaction and dialogs are polished, and the hand tool gets grab-style pan cursors with DPI-aware hotspots.

**Fixes**

- 🪟 **Flicker-free window chrome**: maximize into the working area of the window's own monitor, titlebar double-click maximize with native caption dragging, the suite More menu, context menus kept inside their monitor, and composited transitions that end the repaint flicker.
- ⚙️ **Engine and text robustness**: text queries answer from a spatial grid, bulk search extraction yields to interactive rendering, extraction caps protect the engine thread, transient render failures retry with a bounded budget, and lifecycle defects around bitmap locks, caller refs and the PDFium pump are fixed.
- 🔄 **Rotated pages read correctly**: selection, link clicks and highlight rectangles now agree with the glyphs on /Rotate 90 and 270 pages, mapped through the page's own rotation and verified against rendered ink, and copied text follows the document's reading order instead of PDFium's flipped enumeration.

**Maintenance**

- 🧰 **Diagnostics, docs and community**: error logs keep their stack traces, the hidden probes are fixed and guarded, malformed dev flags no longer crash startup, READMEs gain generated banners and a bilingual star section, screenshot galleries are linked, and Dogecoin joins the donation table.

<details>
<summary><b>🇪🇸 Ver notas de la versión en Español</b></summary>

### 🚀 Novedades de esta versión

Esta versión suma cuatro idiomas con cambio en vivo, un asistente de primera ejecución, un menú de bandeja como tarjeta flotante, pestañas con el patrón de la suite, actualización en la app, modo portable real, sesión restaurada y robustez por renderizado, selección e impresión.

> **¿Nuevo en CyberPDF?** Un lector de PDF rápido y ligero para Windows, que abre en menos de medio segundo.

---

### ✨ Novedades destacadas

**Funciones nuevas**

- 🌍 **Interfaz en seis idiomas**: el alemán, el francés, el italiano y el portugués brasileño se suman al inglés y al español con cambio en vivo desde Ajustes, el asistente y el menú de bandeja; incluye banderas de idioma, guía de contribución y limpieza de las claves del catálogo que ningún código leía.
- 🧭 **Asistente de primera ejecución y guía de anclaje**: un wizard al abrir por primera vez, un diálogo animado de anclaje en la bandeja alineado con la barra de tareas de la suite, la opción de salida marcada por defecto, acceso directo a la lista de iconos de Windows 10 y corrección del cierre con el consejo abierto.
- ⬆️ **Actualización dentro de la app**: aviso completo con flujo de descarga e instalación, insignias de versión instalada y disponible en Acerca de, estado de actualización al estilo CyberWall y limpieza de paquetes de actualización obsoletos antes de descargar uno nuevo.
- 💼 **Modo portable real e instalador pulido**: un marker de publicación que convierte una carpeta en instalación portable, todos los mensajes del instalador mostrados en los seis idiomas, y comparación exacta de la ruta del ejecutable en el comando de asociación.
- 🖨️ **Impresión pre-renderizada y responsiva**: las páginas se rasterizan antes de que el trabajo empiece y respetan rotación y orientación del diálogo, el pre-render corre fuera del hilo de UI para que la ventana siga pintando, y los bitmaps se liberan una sola vez al terminar el trabajo.

**Mejoras**

- 📌 **Menú de bandeja reconstruido como tarjeta flotante**: menú propio con flyouts, tooltips temáticos que nunca roban el foco, estilo de la suite, el punto de estado movido a la paleta de temas, y correcciones de un flyout abierto como franja y de un parpadeo al maximizar.
- 🗂️ **Barra de pestañas con el patrón de la suite**: el switcher escala para su monitor de anclaje, los PDF se sueltan en una pestaña concreta, se corrigen duplicados y ajustes de menús, el botón Nueva pestaña sigue alcanzable cuando la barra desborda, y las miniaturas siguen rotación y modo oscuro.
- 💾 **Sesión, Ajustes y anotaciones endurecidos**: la sesión anterior vuelve con sus pestañas al iniciar, Ajustes se reconstruye como modal por secciones al estilo de la suite, y AnnotationStore gana el guardado atómico y la higiene de temporales que SettingsStore ya tenía.
- 🖱️ **Visor, diálogos y accesibilidad**: los botones solo de icono anuncian nombres accesibles localizados, los callbacks del motor de bookmarks se marshalizan a la UI, la interacción del visor y los diálogos se pulen, y la mano gana cursores de tipo grab con hotspots DPI.

**Correcciones**

- 🪟 **Cromo de ventana sin parpadeos**: maximizar al área de trabajo del monitor propio de la ventana, doble clic en el título con arrastre nativo de la caption, el menú Más de la suite, menús contextuales dentro de su monitor y transiciones composicionadas que acaban con el parpadeo de repintado.
- ⚙️ **Robustez del motor y del texto**: las consultas de texto responden desde un grid espacial, la extracción masiva de búsqueda cede al renderizado interactivo, los topes por página protegen el hilo del motor, los fallos de render transitorios reintentan con presupuesto acotado, y se corrigen defectos de ciclo de vida en locks de bitmap, refs del llamador y el pump de PDFium.
- 🔄 **Las páginas rotadas se leen bien**: la selección, el clic en enlaces y los rectángulos de resaltado concuerdan ahora con los glifos en páginas /Rotate 90 y 270, mapeados por la rotación propia de la página y verificados contra la tinta renderizada, y el texto copiado sigue el orden de lectura del documento en vez de la enumeración invertida de PDFium.

**Mantenimiento**

- 🧰 **Diagnóstico, docs y comunidad**: el log de errores conserva sus stack traces, los probes ocultos quedan corregidos y guardados, los flags de desarrollo malformados ya no crashean el arranque, los README suman banners generados y una sección de estrellas bilingüe, se enlazan galerías de capturas y Dogecoin se suma a la tabla de donaciones.

### ℹ️ Antes de instalar

- **Windows:** esta versión aún no está firmada digitalmente. SmartScreen puede avisar antes de ejecutarla: **Más información › Ejecutar de todas formas**. Cuando Smart App Control está activado, Windows rechaza programas sin firmar; consulta la [política de firma de código](https://github.com/CyberGems/.github/blob/main/CODE_SIGNING.md). Verifica la descarga con los checksums SHA256 que aparecen más abajo.

</details>

---

### ℹ️ Before you install

- **Windows:** this release is not code-signed yet. SmartScreen may ask before it runs: **More info › Run anyway**. Where Smart App Control is on, Windows refuses unsigned programs; see the [code signing policy](https://github.com/CyberGems/.github/blob/main/CODE_SIGNING.md). Verify the download with the SHA256 checksums below.

---

### 📦 Downloads & Packages

> ⬇️ **Direct download:** click a file name to download it now. Same files as in **Assets** at the bottom of this page.

| File | Description | Platform |
| :--- | :--- | :--- |
| **[`CyberPDF-Setup-{{VERSION_BARE}}.exe`](https://github.com/CyberGems/CyberPDF/releases/download/{{VERSION}}/CyberPDF-Setup-{{VERSION_BARE}}.exe)** | 🚀 **Recommended Installer** (Inno Setup, optional `.pdf` association, no administrator rights) | Windows 10 / 11 (x64) |
| **[`CyberPDF-{{VERSION}}-Portable-win-x64.zip`](https://github.com/CyberGems/CyberPDF/releases/download/{{VERSION}}/CyberPDF-{{VERSION}}-Portable-win-x64.zip)** | 💼 **Portable package** (unzip into any folder and run `CyberPDF.exe`) | Windows 10 / 11 (x64) |

---

### 🔐 VirusTotal and SHA256

> 🇺🇸 🛡️ The report opens on VirusTotal and does not download anything. Sometimes one or two antivirus providers flag a safe file while the rest clear it; that is usually a false alarm. Our software is threat-free and the [source code is public](https://github.com/CyberGems/CyberPDF), so anyone can check it. Compare the SHA-256 below with your download and use only the links on this page.
> 🇪🇸 🛡️ El informe se abre en VirusTotal y no descarga nada. A veces uno o dos proveedores de antivirus marcan un archivo seguro como amenaza, mientras los demás lo dan por limpio; suele ser una falsa alarma. Nuestro software está libre de amenazas y el [código es público](https://github.com/CyberGems/CyberPDF), cualquiera puede comprobarlo. Compara el SHA-256 de abajo con tu descarga y usa solo los enlaces de esta página.

**Installer**: [View VirusTotal report](https://www.virustotal.com/gui/file/{{INSTALLER_HASH}})

```text
{{INSTALLER_HASH}}
```

**Portable**: [View VirusTotal report](https://www.virustotal.com/gui/file/{{PORTABLE_HASH}})

```text
{{PORTABLE_HASH}}
```

The checksums are also available as a downloadable [SHA256SUMS.txt](https://github.com/CyberGems/CyberPDF/releases/download/{{VERSION}}/SHA256SUMS.txt).

---

📜 **Full changelog:** browse every version in [CHANGELOG.md](https://github.com/CyberGems/CyberPDF/blob/main/CHANGELOG.md).

*Crafted with precision by [CyberGems](https://cybergems.org) · 🇺🇸 Support the project: [Donate](https://cybergems.org/donate) · 🇪🇸 Apoya el proyecto: [Donar](https://cybergems.org/donate)*