# Changelog

All notable changes to CyberPDF are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/), and the project follows
[Semantic Versioning](https://semver.org/).

## [1.0.0] - 2027-01-01

### 🇺🇸 English

- Added Markdown annotation export for local highlights and personal bookmarks, with independent toggles for each section, page numbers, quoted text and no changes to the PDF
- Added an accent intensity control with press-and-hold appearance preview that briefly clears the modal veil
- Opened merged, extracted and saved-page PDFs in their own tab instead of replacing the source, reusing an existing tab when the file is already open
- Polished the sidebar and tabs: thumbnails follow page rotation, width is capped at 320 px, the handle hover is softer and its tooltip only appears when collapsed, and the add-tab button uses a dashed outline
- Softened hover on recent files and tab switcher rows, and aligned Windows taskbar titles with the suite format and an asterisk for unsaved changes
- Streamed print pages through a one-page look-ahead buffer, kept print rasters out of the page cache, and removed stale runtime files on upgrade
- Fixed tab switcher search contrast in the dark and gray themes and made the inline Close all confirmation respond to hover and clicks
- Standardized tray pin tip buttons and icons, let clicks outside the card pass through and removed the highlight tile behind the dragged icon
- Rebuilt page layout at the active monitor DPI while keeping the current page and relative position
- Protected annotations with recovery copies and clear save failure guidance, and clarified in Save As that annotations stay local
- Hardened reading, links, search, merging and settings edge cases, added side panel keyboard navigation and replaced remaining native message boxes with themed dialogs
- Verified the PDFium runtime by SHA-256 on every fetch and cache hit, and made configured VirusTotal upload failures fail the release

### 🇪🇸 Español

- Añadida la exportación de anotaciones a Markdown para resaltados locales y marcadores personales, con interruptores independientes por sección, números de página, texto citado y sin modificar el PDF
- Añadido un control de intensidad del acento con vista previa al mantener pulsado que aclara brevemente el velo modal
- Abiertos los PDF fusionados, extraídos y guardados como página en su propia pestaña sin reemplazar el origen, reutilizando una pestaña existente si el archivo ya está abierto
- Pulidas la barra lateral y las pestañas: las miniaturas siguen la rotación de la página, el ancho se limita a 320 px, el hover del tirador es más suave y su tooltip solo aparece contraída, y el botón de nueva pestaña usa un contorno discontinuo
- Suavizado el hover de los archivos recientes y las filas del selector de pestañas, y alineados los títulos de la barra de tareas de Windows con el formato de la suite y un asterisco para cambios sin guardar
- Procesadas las páginas de impresión con un búfer de una página, sacados los rásteres de impresión de la caché de páginas y eliminados los archivos runtime obsoletos al actualizar
- Corregidos el contraste de búsqueda del selector de pestañas en los temas oscuro y gris y la confirmación en línea de Cerrar todas, que ahora responde al hover y a los clics
- Uniformados los botones e iconos del consejo de bandeja, permitido que los clics fuera de la tarjeta pasen a través y eliminado el recuadro de resaltado del icono arrastrado
- Reconstruido el diseño de página con la DPI del monitor activo manteniendo la página actual y la posición relativa
- Protegidas las anotaciones con copias de recuperación y avisos claros al fallar el guardado, y aclarado en Guardar como que las anotaciones siguen siendo locales
- Endurecidos los casos límite de lectura, enlaces, búsqueda, fusión y ajustes, añadida la navegación por teclado del panel lateral y sustituidos los cuadros de mensaje nativos restantes por diálogos temáticos
- Verificado el runtime de PDFium con SHA-256 en cada descarga y acierto de caché, y hechos fallar la publicación cuando una subida configurada a VirusTotal no se completa

## [0.5.0] - 2026-12-27

### 🇺🇸 English

- Added PDF merging with custom page ranges and drag-to-reorder rows, page extraction (`Ctrl+E`) with quick presets, **Save page as...**, and grouped Explorer context menu verbs for opening and merging PDFs
- Added thumbnail drag reordering, per-session Undo/Redo for page edits (`Ctrl+Z`, `Ctrl+Shift+Z`, `Ctrl+Y`) and Undo/Redo entries in the thumbnail context menu, with unsaved close confirmation for merged or reordered tabs
- Added a bottom-anchored zoom HUD with smooth fade and action pills for copy, bookmark, rotate, view mode, dark page, highlight, page edits, save, extract and merge, plus a footer zoom slider with a live drag bubble, fit-mode indicator, inline custom zoom entry and symmetric export menus
- Added a searchable Settings header (`Ctrl+F`) with grouped results and keyboard navigation, section intros, and a searchable keyboard shortcuts sheet in the Help menu
- Migrated first-run onboarding to the compact three-step Quick setup standard with dimmed modal backdrops, shorter labels and corrected localized guidance
- Redesigned Settings, About and modal dialogs with a unified theme and accent tint picker including the Silver preset, adaptive branding, higher-contrast icons, shared key-hint badges, and persisted window state
- Elevated the tray menu with the official CyberGems logo, the suite app catalog from `suite.json`, faster flyouts, a tray-pinned tip anchored to the tray display, and an in-app Help flyout aligned with the suite
- Added a responsive toolbar overflow menu, repeat-click toggles for the overflow and More menus, Lucide icons, refined tooltip borders, title truncation and a sidebar handle
- Smoothed tab and Settings scrolling with direct wheel handling, an unsaved dot on merge tabs, persisted merge dialog preferences, refined inactive tab styling and themed context menus
- Removed composited redraw hacks to stop maximize flicker, fixed About backdrop clicks and minimized restore, and confirmed when closing unsaved merged or reordered tabs
- Made language switching reapply immediately to every open surface and clear translated hover caches, with corrected onboarding text and localized tooltips for merge dialog actions
- Required a valid SHA-256 digest for update packages before installation, and hardened the release workflow with pinned actions, build provenance attestation and an SBOM
- Placed a single `<ProductName>.lnk` shortcut at the root of Programs and removed the legacy CyberPDF folder on install or uninstall
- Clarified update and download privacy wording, grouped bilingual release highlights by category in the release template and notes, and added a donation link

### 🇪🇸 Español

- Añadida la fusión de PDF con rangos de páginas personalizados y reordenación arrastrando filas, la extracción de páginas (`Ctrl+E`) con preajustes rápidos, **Guardar página como...** y entradas agrupadas en el menú contextual del Explorador para abrir y fusionar PDF
- Añadida la reordenación de páginas arrastrando miniaturas, Deshacer/Rehacer por sesión para ediciones de páginas (`Ctrl+Z`, `Ctrl+Shift+Z`, `Ctrl+Y`) y entradas de Deshacer/Rehacer en el menú contextual de miniaturas, con confirmación al cerrar pestañas fusionadas o reordenadas sin guardar
- Añadido un HUD de zoom anclado abajo con fundido suave y píldoras para copiar, marcar, rotar, cambiar vista, página oscura, resaltar, editar páginas, guardar, extraer y fusionar, junto a un deslizador de zoom en la barra de pie con burbuja en vivo al arrastrar, indicador de modo de ajuste, entrada de zoom personalizada en línea y menús de exportación simétricos
- Añadida una búsqueda en la cabecera de Ajustes (`Ctrl+F`) con resultados agrupados y navegación por teclado, introducciones por sección y una hoja de atajos de teclado buscable en el menú Ayuda
- Migrada la configuración inicial al estándar de Configuración rápida de tres pasos compactos con fondos modales atenuados, etiquetas más cortas y textos localizados corregidos
- Rediseñados Ajustes, Acerca de y los diálogos modales con un selector unificado de tema y tinte de acento que incluye el preajuste Plata, branding adaptativo, iconos de mayor contraste, insignias de teclas compartidas y estado de ventana recordado
- Renovado el menú de bandeja con el logo oficial de CyberGems, el catálogo de apps de la suite desde `suite.json`, flyouts más rápidos, un consejo anclado al monitor de la bandeja y un flyout de Ayuda alineado con la suite
- Añadido un menú de desbordamiento adaptable en la barra de herramientas, alternancia de los menús de desbordamiento y Más con clics repetidos, iconos Lucide, bordes de tooltips refinados, truncado de títulos y un tirador lateral
- Suavizado el desplazamiento de pestañas y Ajustes con rueda directa, punto de cambios sin guardar en pestañas fusionadas, preferencias del diálogo de fusión recordadas, estilo refinado de pestañas inactivas y menús contextuales temáticos
- Eliminados los trucos de repintado compuesto que causaban parpadeo al maximizar, corregidos el cierre de Acerca de al hacer clic en el fondo y la restauración desde minimizado, y añadida la confirmación al cerrar pestañas fusionadas o reordenadas sin guardar
- Hecho que el cambio de idioma se aplique de inmediato a todas las ventanas abiertas y limpie las cachés de textos traducidos, con textos de configuración rápida corregidos y tooltips localizados para las acciones de fusión
- Exigido un digest SHA-256 válido en los paquetes de actualización antes de ofrecer su instalación, y endurecido el flujo de publicación con acciones fijadas por SHA, acreditación de procedencia y un SBOM
- Colocado un único acceso directo `<ProductName>.lnk` en la raíz de Programas y eliminada la carpeta antigua de CyberPDF al instalar o desinstalar
- Aclarados los textos de privacidad sobre actualizaciones y descargas, agrupadas las novedades bilingües por categoría en la plantilla y las notas del release, y añadido un enlace de donación

## [0.4.0] - 2026-12-09

### 🇺🇸 English

- Added German, French, Italian and Brazilian Portuguese interfaces alongside English and Spanish, with live switching from Settings, the onboarding wizard and the tray menu, and an installer that offers all six languages on every interactive install
- The installer now selects the `.pdf` association by default, which is what the README and the wiki already described
- Added a privacy policy covering the files the app writes and the single network request of the update check
- Fixed selection, link clicks and highlight placement on `/Rotate` 90 and 270 pages by mapping text boxes and link rects through the page's own rotation, verified against rendered ink, and restored the document's reading order for copied text on rotated pages
- Rebuilt the tray menu as a floating card with flyouts and themed tooltips, and rebuilt the tab bar on the suite pattern with a per-monitor switcher, drag-and-drop onto tabs and hover reveal for clipped tabs
- Made the window chrome flicker-free with maximize into the window's own monitor work area, titlebar double-click maximize, the suite More menu and composited transitions
- Added a full in-app update flow with version badges and cleanup of stale update packages, real portable mode via a publish marker, and an exact match for the `.pdf` association command
- Restored the previous session with its open tabs on startup, rebuilt Settings as a sectioned modal and hardened the settings and annotation stores with atomic saves
- Prerendered print pages outside the UI thread, honoring rotation and dialog orientation, and release their bitmaps once after the job
- Hardened the engine and text layer: spatial grid for text queries, bulk search extraction that yields to rendering, per-page extraction caps, bounded retries for transient render failures and geometry-less characters excluded from queries
- Localized accessible names for icon-only toolbar buttons, grab-style pan cursors with DPI-aware hotspots and a single computed status label width
- The update notice now lists every highlight with the app's own scrollbar, and error logs keep their stack traces

### 🇪🇸 Español

- Añadidos los idiomas alemán, francés, italiano y portugués de Brasil junto al inglés y el español, con cambio en vivo desde Ajustes, el asistente inicial y el menú de la bandeja, y un instalador que ofrece los seis idiomas en cada instalación interactiva
- El instalador ahora marca por defecto la asociación `.pdf`, que es lo que ya describían el README y la wiki
- Añadida una política de privacidad con los archivos que escribe la app y la única petición de red de la comprobación de actualizaciones
- Corregida la selección, el clic en enlaces y la colocación de resaltados en páginas `/Rotate` 90 y 270 mapeando los boxes de texto y los rect de enlaces por la rotación propia de la página, verificado contra la tinta renderizada, y restaurado el orden de lectura del documento para el texto copiado en páginas rotadas
- Reconstruido el menú de bandeja como tarjeta flotante con flyouts y tooltips temáticos, y la barra de pestañas con el patrón de la suite, switcher por monitor, arrastre y soltado sobre pestañas y autodespliegue de pestañas recortadas
- Cromo de ventana sin parpadeos: maximizar al área de trabajo del monitor propio de la ventana, doble clic en el título, menú Más de la suite y transiciones composicionadas
- Añadido el flujo completo de actualización dentro de la app con insignias de versión y limpieza de paquetes obsoletos, modo portable real vía marker de publicación y comparación exacta del comando de asociación `.pdf`
- Restaurada la sesión anterior con sus pestañas al iniciar, Ajustes reconstruido como modal por secciones y los almacenes de ajustes y anotaciones endurecidos con guardados atómicos
- Páginas de impresión pre-renderizadas fuera del hilo de UI, respetando rotación y orientación del diálogo, y sus bitmaps liberados una sola vez al terminar el trabajo
- Motor y capa de texto endurecidos: grid espacial para consultas, extracción masiva de búsqueda que cede al renderizado, topes por página, reintentos acotados de fallos transitorios y caracteres sin geometría excluidos de las consultas
- Nombres accesibles localizados para botones solo de icono, cursores de mano estilo grab con hotspots DPI y ancho de etiqueta de estado calculado en un solo lugar
- El aviso de actualización lista ahora todos los resaltados con el scrollbar de la app y el log de errores conserva sus stack traces

## [0.3.1] - 2026-11-27

### 🇺🇸 English

- Fixed `Parameter is not valid` crash when scrolling or zooming tall multiband PDFs by reference-counting rendered page bands across cache and viewer
- Repaired text selection drag updates, line-edge precision, and async extraction races, and extended text selection and highlights across multiple pages with edge auto-scrolling
- Added side-by-side **Hand** (`Alt+H`, default) and **Select text** (`Alt+S`) toolbar buttons with a clearer text selection icon and clickable links in Hand mode
- Added **Save as...** (`Ctrl+S`) in the toolbar, page context menu, and Settings menu to save a byte-exact copy along with local highlights and bookmarks
- Added the suite-standard **Close window** confirmation dialog (`Minimize to tray` with `Enter` or `Quit` with `Space`, plus `Remember my choice`) and corresponding Settings control
- Centered the active document filename in the titlebar, made the left CyberPDF branding clickable to open About, aligned window hotkeys (`Win+Down`, `Win+Up`, `Alt+F4`), and enabled tooltips on disabled buttons

### 🇪🇸 Español

- Corregido el cierre inesperado `Parameter is not valid` al desplazar o hacer zoom en PDFs altos multibanda mediante conteo de referencias entre caché y visor
- Reparada la selección de texto al arrastrar, la precisión al final de línea y las carreras asíncronas, ampliándola además a múltiples páginas con desplazamiento automático en bordes
- Añadidos lado a lado los botones **Mano** (`Alt+H`, predeterminado) y **Selección de texto** (`Alt+S`) con un icono más claro y enlaces clicables también en modo Mano
- Añadida la opción **Guardar como...** (`Ctrl+S`) en la barra de herramientas, el menú contextual de la página y el menú de Ajustes para guardar una copia exacta junto con resaltados y marcadores
- Añadido el diálogo estándar **Cerrar ventana** (`Minimizar a la bandeja` con `Enter` o `Salir` con `Espacio`, más `Recordar mi elección`) y su ajuste correspondiente en Configuración
- Centrado el nombre del archivo activo en la barra de título, branding izquierdo clicable para abrir Acerca de, atajos de ventana alineados (`Win+↓`, `Win+↑`, `Alt+F4`) y tooltips visibles en botones deshabilitados

## [0.3.0] - 2026-11-27

### 🇺🇸 English

- System tray icon and themed context menu matching the suite layout (Show/Hide window, Open PDF, Settings, Most recent files, Help submenu, About/update check, and Exit), with `<App> · <document>` tooltip capped at 63 characters
- Frameless About dialog matching the suite layout with official artwork, GitHub release update check, four randomized sibling CyberGems suite apps, one-click diagnostics copy, and Website/Wiki/GitHub/Issues/Releases/Donate links
- Official CyberPDF icon assets updated across the titlebar, welcome screen, taskbar, About dialog, system tray, and installer
- Per-user default PDF reader registration (`HKCU`) in Settings and enabled by default in the installer, opening Windows Default Apps when another reader already owns `UserChoice`
- Inline personal bookmark renaming (double-click or right-click in the side panel) and selectable/remembered highlight color with swatch indicators on the highlighter button and context menus

### 🇪🇸 Español

- Icono y menú contextual temático en la bandeja del sistema siguiendo el patrón de la suite (Mostrar/Ocultar, Abrir PDF, Configuración, Más recientes, submenú Ayuda, Acerca de/actualizaciones y Salir), con tooltip de hasta 63 caracteres
- Diálogo Acerca de adaptado al diseño de la suite con icono oficial, búsqueda de actualizaciones en GitHub, cuatro apps aleatorias de CyberGems, copia rápida de diagnósticos y enlaces a Web, Wiki, GitHub, Issues, Versiones y Donar
- Icono oficial de CyberPDF integrado en barra de título, pantalla de inicio, barra de tareas, Acerca de, bandeja del sistema e instalador
- Registro por usuario como lector de PDF predeterminado (`HKCU`) desde Ajustes y marcado por defecto en el instalador, abriendo Aplicaciones predeterminadas de Windows cuando otro lector ya bloquea `UserChoice`
- Renombrado en línea de marcadores personales (doble clic o clic derecho en el panel lateral) y selector de color de resaltado recordado con muestras visuales en el botón y menús

## [0.2.0] - 2026-11-27

### 🇺🇸 English

- Multi-document tabs above the toolbar (`Ctrl+Tab` to switch, `Ctrl+W` to
  close, and `+` / `Ctrl+T` to open a Welcome start tab with recent files)
- Continuous, single-page, and two-page reading modes, plus an optional dark
  page reading filter (`Alt+N`)
- Floating top-right search pill (`Ctrl+F`) with `Aa` match case, `ab` whole
  word toggles, match counter, custom cue-text painting without placeholder
  flicker, and zero layout jump
- Lightweight reading annotations persisted locally per document in
  `%LOCALAPPDATA%\CyberPDF\annotations.json`: four-color text highlights
  (`Alt+M` or page context menu) and personal page bookmarks (`Ctrl+B`) shown in
  the side panel and as thumbnail ribbons
- Redesigned vector icons across the chrome (including a clearer Default theme
  crescent moon), custom themed context menus on all text inputs, non-activating
  themed tooltips with shortcut chips, and live English/Spanish switching in
  Settings
- Clickable internal and external PDF links with link target previews in an
  interactive status bar (prev/next page, click page counter for `Ctrl+G` jump,
  click zoom percentage for presets)
- Document properties dialog (`Ctrl+D`), themed password dialog for encrypted
  PDFs, printing (`Ctrl+P`), reload (`F5`), horizontal scrolling with middle-drag
  and hand pan (`Alt+H`), and drag-resizable side panel

### 🇪🇸 Español

- Pestañas para múltiples documentos sobre la barra de herramientas (`Ctrl+Tab`
  para alternar, `Ctrl+W` para cerrar y `+` / `Ctrl+T` para abrir una pestaña
  de inicio con archivos recientes)
- Modos de lectura continuo, página única y dos páginas, más un filtro nocturno
  de lectura opcional (`Alt+N`)
- Píldora flotante de búsqueda arriba a la derecha (`Ctrl+F`) con botones `Aa` y
  `ab`, contador de coincidencias, texto guía sin parpadeos al pasar el puntero
  y sin saltos de diseño
- Anotaciones ligeras de lectura guardadas localmente por documento en
  `%LOCALAPPDATA%\CyberPDF\annotations.json`: resaltados de texto en cuatro
  colores (`Alt+M` o menú contextual) y marcadores personales (`Ctrl+B`) en el
  panel lateral y en las miniaturas
- Iconos vectoriales rediseñados en toda la interfaz (incluida una luna
  creciente más clara en el tema Predeterminado), menús contextuales temáticos
  en todos los campos de texto, tooltips con atajos sin pérdida de foco y cambio
  de idioma español/inglés en vivo desde Ajustes
- Enlaces internos y externos clicables con vista previa del destino en una
  barra de estado interactiva (página anterior/siguiente, salto con `Ctrl+G` y
  preajustes de zoom)
- Propiedades del documento (`Ctrl+D`), diálogo temático de contraseña,
  impresión (`Ctrl+P`), recarga (`F5`), desplazamiento horizontal con botón
  central y herramienta mano (`Alt+H`), y panel lateral redimensionable

## [0.1.0] - 2026-11-25

### 🇺🇸 English

- Initial reader skeleton built on Chromium's PDFium through direct P/Invoke
- Continuous vertical scrolling with themed scrollbar, mouse wheel, keyboard and
  drag-to-pan
- Zoom from 10% to 800%, fit width and actual size
- Page rotation in 90 degree steps
- Three themes: Default, Gray and Light
- English and Spanish interface
- Recent files, and page, zoom and rotation restored per document
- Password protected documents are detected and reported with a clear message
- Text selection with copy: drag to select, double click for a word, triple click
  for a line, Ctrl+C to copy, and a themed context menu on the page
- Search across the document with Ctrl+F: every match is highlighted, the active
  one in a stronger color, F3 and Shift+Enter walk the hits and the view scrolls
  to each one
- Side panel with page thumbnails, generated around the visible page instead of
  up front, and the document's bookmarks with their nesting. Its edge can be
  dragged, and its state is remembered per document
- Fit page command for documents taller than the screen, where fitting the width
  still leaves a page split across scrolls
- Window chrome with minimize, maximize and close, drag by the native title strip
  (Snap included), and themed tooltips that show each shortcut
- One window per session: opening another PDF in Explorer hands it to the running
  window instead of starting a second copy
- Inno Setup installer with optional `.pdf` association, both languages and no
  administrator rights required
- Pages render in horizontal bands, straight into the window bitmap, so pixels
  are stored once and a tall page never needs a single huge buffer
- Hidden `--diag`, `--diag --stress` and `--shot` modes for verifying a build and
  its memory behavior on a real machine

### 🇪🇸 Español

- Esqueleto inicial del lector construido sobre PDFium de Chromium mediante
  P/Invoke directo
- Desplazamiento vertical continuo con barra temática, rueda del ratón, teclado y
  arrastre
- Zoom de 10% a 800%, ajustar al ancho y tamaño real
- Rotación de página en pasos de 90 grados
- Tres temas: Predeterminado, Gris y Claro
- Interfaz en inglés y español
- Archivos recientes, y página, zoom y rotación restaurados por documento
- Los documentos protegidos con contraseña se detectan y se informan con un
  mensaje claro
- Selección de texto con copia: arrastra para seleccionar, doble clic para una
  palabra, triple clic para una línea, Ctrl+C para copiar, y un menú contextual
  temático sobre la página
- Búsqueda en todo el documento con Ctrl+F: cada coincidencia se resalta y la
  activa en un color más fuerte, F3 y Shift+Enter recorren los resultados y la
  vista se desplaza hasta cada uno
- Panel lateral con miniaturas de las páginas, generadas alrededor de la página
  visible en lugar de todas de una vez, y los marcadores del documento con su
  anidación. Su borde se puede arrastrar y su estado se recuerda por documento
- Comando de ajustar página para documentos más altos que la pantalla, donde
  ajustar el ancho todavía deja una página partida entre desplazamientos
- Barra de ventana con minimizar, maximizar y cerrar, arrastre por la franja
  nativa del título (incluye Snap) y tooltips temáticos con cada atajo
- Una sola ventana por sesión: abrir otro PDF desde el Explorador lo entrega a la
  ventana activa en lugar de iniciar una segunda copia
- Instalador Inno Setup con asociación `.pdf` opcional, ambos idiomas y sin
  necesidad de administrador
- Las páginas se generan en franjas horizontales, directamente sobre el mapa de
  bits de la ventana, así los píxeles se guardan una sola vez y una página alta
  nunca necesita un búfer enorme
- Modos ocultos `--diag`, `--diag --stress` y `--shot` para verificar una
  compilación y su comportamiento de memoria en una máquina real
