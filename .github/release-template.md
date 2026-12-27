<p align="center">
  <img src="https://raw.githubusercontent.com/CyberGems/CyberPDF/main/src/CyberPDF.UI/Assets/CyberPDF.png" width="120" alt="CyberPDF">
</p>

## 📄 CyberPDF {{VERSION}}: Release Notes

### 🚀 What's new in this release

<!-- changelog-summary:start -->
This release adds PDF merging with page ranges and Explorer integration, page extraction and reordering, a zoom HUD with footer controls, searchable Settings and shortcuts, Quick setup, suite-standard theming and dialogs, and verified update downloads.
<!-- changelog-summary:end -->

> **New to CyberPDF?** A fast, lightweight PDF reader for Windows, built to open in under half a second.

---

### ✨ Key Features & Highlights

**New features**

- 🧩 **Merge and extract PDFs anywhere**: combine several documents with custom page ranges and drag-to-reorder rows, extract selected pages to a new PDF (`Ctrl+E`), save a single page as a file, and start merges or extraction from the Windows Explorer context menu
- 🔀 **Reorder and undo page edits**: drag thumbnails to rearrange pages, undo or redo edits with `Ctrl+Z`, `Ctrl+Shift+Z` and `Ctrl+Y`, and use Undo/Redo straight from the thumbnail context menu
- 🔍 **Zoom HUD and footer controls**: see a live zoom HUD with smooth fade and action pills for copy, bookmark, rotate, view mode, dark page, highlight, page edits, save, extract and merge, plus a footer zoom slider with a live drag bubble, fit-mode indicator, inline custom zoom entry and symmetric export menus
- 🗂️ **Search Settings and shortcuts**: find any option from the searchable Settings header (`Ctrl+F`) with grouped results and keyboard navigation, or browse and filter every shortcut in the Help menu's keyboard sheet
- 🧭 **Quick setup and modal backdrops**: a compact three-step first-run wizard follows the suite standard with dimmed modal backdrops, shorter labels and corrected localized guidance

**Improvements**

- 🎨 **Suite-standard Settings, About and themes**: redesigned sectioned Settings with intros and direct wheel scrolling, a unified theme and accent tint picker with the Silver preset, adaptive branding and higher-contrast icons, a redesigned About dialog with shared key-hint badges, and persisted window state
- 🛎️ **Elevated tray menu and Help flyout**: the tray card gains the official CyberGems logo, the suite app catalog, faster flyouts, a tray-pinned tip anchored to the right monitor and an in-app Help flyout aligned with the suite
- 🧰 **Responsive toolbar and themed menus**: a toolbar overflow menu keeps actions reachable on narrow windows, repeat clicks toggle the overflow and More menus, and Lucide icons, refined tooltip borders, title truncation and a sidebar handle polish everyday interaction
- ✨ **Smoother tabs and scrolling**: smooth scrolling and direct wheel handling in Settings, an unsaved dot on merge tabs, persisted merge dialog preferences, refined inactive tab styling and themed context menus across the viewer

**Fixes**

- 🪟 **Flicker-free window chrome and reliable dialogs**: removed composited redraw hacks to stop maximize flicker, fixed About backdrop clicks and minimized restore, and added unsaved close confirmation for merged or reordered tabs
- 🌐 **Live language refresh and localized polish**: switching language reapplies immediately to every open surface and clears translated hover caches, with corrected onboarding text and localized tooltips for merge dialog actions

**Security**

- 🔐 **Verified update downloads**: update packages must carry a valid SHA-256 digest before installation is offered, and the release workflow now attests build provenance and publishes an SBOM

**Maintenance**

- 🧹 **Cleaner Start Menu entry**: the installer places a single `<ProductName>.lnk` shortcut at the root of Programs and removes any legacy folder on install or uninstall

**Documentation**

- 📚 **Clearer privacy wording and grouped release notes**: the update and download privacy text is more explicit, release notes group highlights by category in both languages and carry a donation link

<details>
<summary><b>🇪🇸 Ver notas de la versión en Español</b></summary>

### 🚀 Novedades de esta versión

Esta versión añade fusión de PDF con rangos de páginas e integración con el Explorador, extracción y reordenación de páginas, HUD de zoom con controles de pie, búsqueda en Ajustes y atajos, Configuración rápida, temas y diálogos al estilo de la suite y descargas de actualización verificadas.

> **¿Nuevo en CyberPDF?** Un lector de PDF rápido y ligero para Windows, que abre en menos de medio segundo.

---

### ✨ Novedades destacadas

**Funciones nuevas**

- 🧩 **Fusión y extracción de PDF desde cualquier lugar**: combina varios documentos con rangos de páginas personalizados y reordenación arrastrando filas, extrae páginas seleccionadas a un PDF nuevo (`Ctrl+E`), guarda una página suelta como archivo e inicia fusiones o extracciones desde el menú contextual del Explorador de Windows
- 🔀 **Reordena y deshace cambios en páginas**: arrastra miniaturas para reordenar páginas, deshaz o rehaz ediciones con `Ctrl+Z`, `Ctrl+Shift+Z` y `Ctrl+Y`, y accede a Deshacer/Rehacer directamente desde el menú contextual de miniaturas
- 🔍 **HUD de zoom y controles de pie**: consulta un HUD de zoom en vivo con fundido suave y píldoras para copiar, marcar, rotar, cambiar vista, página oscura, resaltar, editar páginas, guardar, extraer y fusionar, junto a un deslizador de zoom en la barra de pie con burbuja en vivo al arrastrar, indicador de modo de ajuste, entrada de zoom personalizada en línea y menús de exportación simétricos
- 🗂️ **Busca en Ajustes y en los atajos**: encuentra cualquier opción desde la búsqueda de la cabecera de Ajustes (`Ctrl+F`) con resultados agrupados y navegación por teclado, o consulta y filtra todos los atajos en la hoja de teclado del menú Ayuda
- 🧭 **Configuración rápida y fondos modales**: un asistente compacto de tres pasos para la primera ejecución sigue el estándar de la suite con fondos modales atenuados, etiquetas más cortas y textos localizados corregidos

**Mejoras**

- 🎨 **Ajustes, Acerca de y temas al estilo de la suite**: Ajustes rediseñados por secciones con introducciones y desplazamiento directo con la rueda, selector unificado de tema y tinte de acento con el preajuste Plata, branding adaptativo e iconos de mayor contraste, diálogo Acerca de rediseñado con insignias de teclas compartidas y estado de ventana recordado
- 🛎️ **Menú de bandeja y flyout de Ayuda renovados**: la tarjeta de la bandeja incorpora el logo oficial de CyberGems, el catálogo de apps de la suite, flyouts más rápidos, un consejo anclado al monitor de la bandeja y un flyout de Ayuda alineado con la suite
- 🧰 **Barra de herramientas adaptable y menús temáticos**: el menú de desbordamiento mantiene las acciones accesibles en ventanas estrechas, los clics repetidos alternan los menús de desbordamiento y Más, e iconos Lucide, bordes de tooltips refinados, truncado de títulos y un tirador lateral pulen el uso diario
- ✨ **Pestañas y desplazamiento más fluidos**: desplazamiento suave y rueda directa en Ajustes, punto de cambios sin guardar en pestañas fusionadas, preferencias del diálogo de fusión recordadas, estilo refinado de pestañas inactivas y menús contextuales temáticos en el visor

**Correcciones**

- 🪟 **Ventana sin parpadeos y diálogos fiables**: eliminados los trucos de repintado compuesto que causaban parpadeo al maximizar, corregidos el cierre de Acerca de al hacer clic en el fondo y la restauración desde minimizado, y añadida la confirmación al cerrar pestañas fusionadas o reordenadas sin guardar
- 🌐 **Cambio de idioma en vivo y textos localizados**: cambiar de idioma se aplica de inmediato a todas las ventanas abiertas y limpia las cachés de textos traducidos, con textos de configuración rápida corregidos y tooltips localizados para las acciones de fusión

**Seguridad**

- 🔐 **Descargas de actualización verificadas**: los paquetes de actualización deben incluir un digest SHA-256 válido antes de ofrecer su instalación, y el flujo de publicación ahora acredita la procedencia de la compilación y publica un SBOM

**Mantenimiento**

- 🧹 **Entrada más limpia en el menú Inicio**: el instalador coloca un único acceso directo `<ProductName>.lnk` en la raíz de Programas y elimina cualquier carpeta antigua al instalar o desinstalar

**Documentación**

- 📚 **Privacidad más clara y notas agrupadas**: el texto de privacidad sobre actualizaciones y descargas es más explícito, las notas agrupan las novedades por categoría en ambos idiomas e incluyen un enlace de donación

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
