<p align="center">
  <img src="https://raw.githubusercontent.com/CyberGems/CyberPDF/main/src/CyberPDF.UI/Assets/CyberPDF.png" width="120" alt="CyberPDF">
</p>

## 📄 CyberPDF {{VERSION}}: Release Notes

### 🚀 What's new in this release

<!-- LENGTH: GitHub cuts release bodies around 10,000 characters on the releases list page and can split a link or table there, so keep this rendered body under 9,700 characters. `node .github/scripts/validate-release-summary.mjs` enforces it. -->
<!-- changelog-summary:start -->
This release adds PDF merging with page ranges and Explorer integration, page extraction and reordering, a zoom HUD with footer controls, searchable Settings and shortcuts, Quick setup, suite-standard theming and dialogs, and verified update downloads.
<!-- changelog-summary:end -->

---

### ✨ Key Features & Highlights

**New features**

- 🧩 **Merge and extract PDFs anywhere**: combine documents with page ranges and drag-to-reorder rows, extract pages to a new PDF (`Ctrl+E`), save one page, and merge or extract from the Explorer context menu
- 🔀 **Reorder and undo page edits**: drag thumbnails to rearrange pages, undo or redo with `Ctrl+Z`, `Ctrl+Shift+Z` and `Ctrl+Y`, or from the thumbnail context menu
- 🔍 **Zoom HUD and footer controls**: a live zoom HUD with smooth fade and action pills for copy, bookmark, rotate, view mode, dark page, highlight, page edits, save, extract and merge, plus a footer zoom slider with drag bubble, fit-mode indicator and custom zoom entry
- 🗂️ **Search Settings and shortcuts**: find any option from the searchable Settings header (`Ctrl+F`) with grouped results and keyboard navigation, or filter every shortcut in the Help menu's keyboard sheet
- 🧭 **Quick setup and modal backdrops**: a compact three-step first-run wizard follows the suite standard with dimmed backdrops, shorter labels and corrected localized guidance

**Improvements**

- 🎨 **Suite-standard Settings, About and themes**: sectioned Settings with intros and direct wheel scrolling, a unified theme and tint picker with the Silver preset, adaptive branding and higher-contrast icons, a redesigned About dialog with shared key-hint badges, and persisted window state
- 🛎️ **Elevated tray menu and Help flyout**: the tray card gains the CyberGems logo, the suite app catalog, faster flyouts, a tip anchored to the right monitor and an in-app Help flyout aligned with the suite
- 🧰 **Responsive toolbar and themed menus**: a toolbar overflow menu keeps actions reachable on narrow windows, repeat clicks toggle the overflow and More menus, and refined tooltip borders, title truncation and a sidebar handle polish everyday interaction
- ✨ **Smoother tabs and scrolling**: smooth scrolling and direct wheel handling in Settings, an unsaved dot on merge tabs, persisted merge dialog preferences, refined inactive tabs and themed context menus

**Fixes**

- 🪟 **Flicker-free window chrome and reliable dialogs**: removed composited redraw hacks that caused maximize flicker, fixed About backdrop clicks and minimized restore, and added unsaved close confirmation
- 🌐 **Live language refresh and localized polish**: switching language reapplies immediately to every open surface and clears translated hover caches, with corrected onboarding text and localized merge dialog tooltips

**Security**

- 🔐 **Verified update downloads**: update packages must carry a valid SHA-256 digest before installation is offered, and the release workflow attests build provenance and publishes an SBOM

<details>
<summary><b>🇪🇸 Ver notas de la versión en Español</b></summary>

### 🚀 Novedades de esta versión

Esta versión añade fusión de PDF con rangos de páginas e integración con el Explorador, extracción y reordenación de páginas, HUD de zoom con controles de pie, búsqueda en Ajustes y atajos, Configuración rápida, temas y diálogos al estilo de la suite y descargas de actualización verificadas.

---

### ✨ Novedades destacadas

**Funciones nuevas**

- 🧩 **Fusión y extracción de PDF desde cualquier lugar**: combina documentos con rangos de páginas y reordenación arrastrando filas, extrae páginas a un PDF nuevo (`Ctrl+E`), guarda una página e inicia fusiones o extracciones desde el menú contextual del Explorador
- 🔀 **Reordena y deshace cambios en páginas**: arrastra miniaturas para reordenar páginas, deshaz o rehaz con `Ctrl+Z`, `Ctrl+Shift+Z` y `Ctrl+Y`, o desde el menú contextual de miniaturas
- 🔍 **HUD de zoom y controles de pie**: un HUD de zoom en vivo con fundido suave y píldoras para copiar, marcar, rotar, cambiar vista, página oscura, resaltar, editar páginas, guardar, extraer y fusionar, junto a un deslizador de zoom en el pie con burbuja al arrastrar, indicador de ajuste y entrada de zoom personalizado
- 🗂️ **Busca en Ajustes y en los atajos**: encuentra cualquier opción desde la búsqueda de Ajustes (`Ctrl+F`) con resultados agrupados y navegación por teclado, o filtra todos los atajos en la hoja de teclado del menú Ayuda
- 🧭 **Configuración rápida y fondos modales**: un asistente compacto de tres pasos sigue el estándar de la suite con fondos modales atenuados, etiquetas más cortas y textos localizados corregidos

**Mejoras**

- 🎨 **Ajustes, Acerca de y temas al estilo de la suite**: Ajustes por secciones con introducciones y desplazamiento directo con la rueda, selector unificado de tema y tinte con el preajuste Plata, branding adaptativo e iconos de mayor contraste, diálogo Acerca de rediseñado con insignias de teclas compartidas y estado de ventana recordado
- 🛎️ **Menú de bandeja y flyout de Ayuda renovados**: la tarjeta de la bandeja incorpora el logo de CyberGems, el catálogo de apps de la suite, flyouts más rápidos, un consejo anclado al monitor derecho y un flyout de Ayuda alineado con la suite
- 🧰 **Barra de herramientas adaptable y menús temáticos**: el menú de desbordamiento mantiene las acciones accesibles en ventanas estrechas, los clics repetidos alternan los menús de desbordamiento y Más, y bordes de tooltips refinados, truncado de títulos y un tirador lateral pulen el uso diario
- ✨ **Pestañas y desplazamiento más fluidos**: desplazamiento suave y rueda directa en Ajustes, punto de cambios sin guardar en pestañas fusionadas, preferencias del diálogo de fusión recordadas, pestañas inactivas refinadas y menús contextuales temáticos

**Correcciones**

- 🪟 **Ventana sin parpadeos y diálogos fiables**: eliminados los trucos de repintado compuesto que causaban parpadeo al maximizar, corregidos el cierre de Acerca de al hacer clic en el fondo y la restauración desde minimizado, y añadida la confirmación al cerrar pestañas sin guardar
- 🌐 **Cambio de idioma en vivo y textos localizados**: cambiar de idioma se aplica de inmediato a todas las ventanas abiertas y limpia las cachés de textos traducidos, con textos de configuración rápida corregidos y tooltips localizados de fusión

**Seguridad**

- 🔐 **Descargas de actualización verificadas**: los paquetes de actualización deben incluir un digest SHA-256 válido antes de ofrecer su instalación, y el flujo de publicación acredita la procedencia de la compilación y publica un SBOM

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
