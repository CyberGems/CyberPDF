# Changelog

All notable changes to CyberPDF are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/), and the project follows
[Semantic Versioning](https://semver.org/).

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
