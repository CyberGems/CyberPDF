namespace CyberPDF.Common.I18n;

/// <summary>
/// Single source of truth for user-facing text. Every entry carries both
/// languages so a missing translation is a compile-time problem, not a runtime
/// surprise: the tuple is required by the dictionary.
/// </summary>
public static class Strings
{
    public static Lang Current { get; set; } = Lang.Es;

    private static readonly Dictionary<string, (string En, string Es)> Map = new()
    {
        // Window and app chrome
        ["GitHubStar"] = ("Star on GitHub", "Dar una estrella en GitHub"),
        ["GitHubStarBusy"] = ("Starring…", "Enviando estrella…"),
        ["GitHubStarStarred"] = ("Starred, thank you", "Estrella añadida, gracias"),
        ["GitHubStarOpened"] = ("Complete your star on GitHub", "Completa la estrella en GitHub"),
        ["GitHubStarFailed"] = ("Could not open GitHub. Retry", "No se pudo abrir GitHub. Reintentar"),
        ["AppTitle"] = ("CyberPDF", "CyberPDF"),
        ["AppSubtitle"] = ("Fast PDF reader", "Lector de PDF rápido"),

        // Commands
        ["Open"] = ("Open", "Abrir"),
        ["OpenFile"] = ("Open PDF...", "Abrir PDF..."),
        ["SaveAs"] = ("Save as...", "Guardar como..."),
        ["SaveAsTitle"] = ("Save PDF copy", "Guardar copia del PDF"),
        ["PdfFilter"] = ("PDF documents (*.pdf)|*.pdf", "Documentos PDF (*.pdf)|*.pdf"),
        ["DefaultPdfTypeName"] = ("PDF document", "Documento PDF"),
        ["DefaultPdfDescription"] = ("Fast, lightweight PDF reader", "Lector de PDF rápido y ligero"),
        ["AllFilesFilter"] = ("All files (*.*)|*.*", "Todos los archivos (*.*)|*.*"),
        ["SavedAsStatus"] = ("Saved as {0}.", "Guardado como {0}."),
        ["SaveAsError"] = ("Could not save a copy of the document.", "No se pudo guardar una copia del documento."),
        ["CloseDocument"] = ("Close document", "Cerrar documento"),
        ["ReloadDocument"] = ("Reload", "Recargar"),
        ["ZoomIn"] = ("Zoom in", "Acercar"),
        ["ZoomOut"] = ("Zoom out", "Alejar"),
        ["ZoomReset"] = ("Actual size", "Tamaño real"),
        ["FitWidth"] = ("Fit width", "Ajustar ancho"),
        ["FitPage"] = ("Fit page", "Ajustar página"),
        ["RotateLeft"] = ("Rotate left", "Girar a la izquierda"),
        ["RotateRight"] = ("Rotate right", "Girar a la derecha"),
        ["Settings"] = ("Settings", "Ajustes"),
        ["SettingsSubtitle"] = ("Personalize how CyberPDF looks and behaves.", "Personaliza el aspecto y el comportamiento de CyberPDF."),
        ["SettingsNavGeneral"] = ("General", "General"),
        ["SettingsNavAppearance"] = ("Appearance", "Apariencia"),
        ["SettingsNavPerformance"] = ("Performance", "Rendimiento"),
        ["SettingsNavSystem"] = ("System", "Sistema"),
        ["AutosavePill"] = ("Autosave", "Autoguardado"),
        ["SettingsClose"] = ("Close", "Cerrar"),
        ["TitleRestoreSession"] = ("Restore session", "Restaurar sesión"),
        ["TitleRememberPage"] = ("Remember page position", "Recordar posición de página"),
        ["ToggleOn"] = ("On", "Sí"),
        ["ToggleOff"] = ("Off", "No"),
        ["MoreOptions"] = ("More options", "Más opciones"),
        ["MoreDocs"] = ("Documentation and wiki", "Documentación y wiki"),
        ["MoreFaq"] = ("FAQ", "Preguntas frecuentes"),
        ["MoreChangelog"] = ("Changelog", "Registro de cambios"),
        ["MoreWebsite"] = ("Website", "Sitio web"),
        ["ExitApp"] = ("Exit CyberPDF", "Salir de CyberPDF"),
        ["TabsClose"] = ("Close", "Cerrar"),
        ["TabsCloseOthers"] = ("Close others", "Cerrar las demás"),
        ["TabsCloseRight"] = ("Close tabs to the right", "Cerrar las pestañas a la derecha"),
        ["TabsCloseAll"] = ("Close all", "Cerrar todas"),
        ["TabsReopen"] = ("Reopen closed tab", "Reabrir la pestaña cerrada"),
        ["TabsCloseDuplicates"] = ("Close duplicate tabs", "Cerrar pestañas duplicadas"),
        ["TabsList"] = ("View open tabs ({0})", "Ver pestañas abiertas ({0})"),
        ["TabsScrollPrev"] = ("Scroll tabs left", "Desplazar pestañas a la izquierda"),
        ["TabsScrollNext"] = ("Scroll tabs right", "Desplazar pestañas a la derecha"),
        ["TabsSwitcherTitle"] = ("Open tabs", "Pestañas abiertas"),
        ["TabsSwitcherSearch"] = ("Search open tabs", "Buscar pestañas abiertas"),
        ["TabsSwitcherEmpty"] = ("No open tab matches the search", "Ninguna pestaña coincide con la búsqueda"),
        ["TabsCloseConfirmOne"] = ("Close this tab?", "¿Cerrar esta pestaña?"),
        ["TabsCloseConfirmMany"] = ("Close {0} tabs?", "¿Cerrar {0} pestañas?"),
        ["TabsCancel"] = ("Cancel", "Cancelar"),
        ["RestoreSessionDesc"] = ("Reopen the window size and the documents that were open in the previous session.", "Reabre el tamaño de ventana y los documentos abiertos en la sesión anterior."),
        ["RememberPagePositionDesc"] = ("Reopen each document at its last page, zoom and rotation.", "Reabre cada documento en su última página, zoom y rotación."),
        ["CloseBehaviorDesc"] = ("Choose what happens when you close the window.", "Elige qué ocurre al cerrar la ventana."),
        ["ThemeDesc"] = ("Applied instantly, without restarting the app.", "Se aplica al instante, sin reiniciar la app."),
        ["LanguageDesc"] = ("Interface language. By default it follows Windows.", "Idioma de la interfaz. Por defecto sigue a Windows."),
        ["RenderCacheBudgetDesc"] = ("Memory limit for rendered page bands. A higher budget keeps more pages ready.", "Límite de memoria para las franjas renderizadas. Más memoria mantiene más páginas listas."),
        ["DefaultPdfAppDesc"] = ("Make CyberPDF the reader Windows uses to open PDF files.", "Hacer que Windows use CyberPDF para abrir archivos PDF."),
        ["ChangeTheme"] = ("Change theme", "Cambiar tema"),
        ["Thumbnails"] = ("Pages", "Páginas"),
        ["Bookmarks"] = ("Bookmarks", "Marcadores"),
        ["NoBookmarks"] = ("This document has no bookmarks", "Este documento no tiene marcadores"),
        ["PageNumber"] = ("Page {0}", "Página {0}"),
        ["ToggleSidePanel"] = ("Pages and bookmarks", "Páginas y marcadores"),
        ["Minimize"] = ("Minimize", "Minimizar"),
        ["Maximize"] = ("Maximize", "Maximizar"),
        ["Restore"] = ("Restore", "Restaurar"),
        ["CloseWindow"] = ("Close window", "Cerrar ventana"),

        // Status bar
        ["PageOf"] = ("Page {0} of {1}", "Página {0} de {1}"),
        ["ZoomPercent"] = ("{0}%", "{0}%"),
        ["NoDocument"] = ("No document open", "Ningún documento abierto"),
        ["Ready"] = ("Ready", "Listo"),
        ["Loading"] = ("Loading...", "Cargando..."),
        ["Rendering"] = ("Rendering page {0}...", "Generando página {0}..."),

        // Empty state
        ["DropHint"] = ("Drop a PDF here or press Ctrl+O", "Arrastra un PDF aquí o pulsa Ctrl+O"),
        ["OpenRecent"] = ("Recent documents", "Documentos recientes"),
        ["NoRecent"] = ("No recent documents yet", "Todavía no hay documentos recientes"),
        ["RemoveFromList"] = ("Remove from list", "Quitar de la lista"),
        ["ClearRecent"] = ("Clear list", "Limpiar lista"),
        ["GoToPage"] = ("Go to page", "Ir a la página"),
        ["PreviousPage"] = ("Previous page", "Página anterior"),
        ["NextPage"] = ("Next page", "Página siguiente"),
        ["ZoomLevel"] = ("Zoom level", "Nivel de zoom"),
        ["HandTool"] = ("Hand tool (pan)", "Herramienta mano (desplazar)"),
        ["SelectTool"] = ("Select text", "Selección de texto"),

        // Errors
        ["ErrorTitle"] = ("Cannot open the document", "No se puede abrir el documento"),
        ["ErrorNotFound"] = ("The file no longer exists.", "El archivo ya no existe."),
        ["ErrorAccess"] = ("Windows denied access to the file.", "Windows denegó el acceso al archivo."),
        ["ErrorCorrupt"] = ("The file is not a valid PDF or it is damaged.", "El archivo no es un PDF válido o está dañado."),
        ["ErrorPassword"] = ("This document is password protected.", "Este documento está protegido con contraseña."),
        ["ErrorUnsupported"] = ("This document uses features this reader does not support yet.", "Este documento usa funciones que este lector aún no admite."),
        ["ErrorUnknown"] = ("The document could not be opened (code {0}).", "No se pudo abrir el documento (código {0})."),
        ["PasswordRequired"] = ("Password required", "Contraseña necesaria"),
        ["PasswordPrompt"] = ("Enter the password for this document.", "Escribe la contraseña de este documento."),
        ["Password"] = ("Password", "Contraseña"),
        ["WrongPassword"] = ("That password is not correct.", "La contraseña no es correcta."),

        // About & settings
        ["About"] = ("About CyberPDF", "Acerca de CyberPDF"),
        ["Engine"] = ("PDF engine", "Motor PDF"),
        ["VersionLabel"] = ("Version {0}", "Versión {0}"),
        ["Theme"] = ("Theme", "Tema"),
        ["ThemeDefault"] = ("Default", "Predeterminado"),
        ["ThemeGray"] = ("Gray", "Gris"),
        ["ThemeLight"] = ("Light", "Claro"),
        ["Language"] = ("Language", "Idioma"),
        ["LanguageEn"] = ("English", "Inglés"),
        ["LanguageEs"] = ("Spanish", "Español"),
        ["RememberPagePosition"] = ("Remember last page, zoom and rotation per document", "Recordar última página, zoom y rotación por documento"),
        ["RestoreSession"] = ("Restore window size and open documents on startup", "Restaurar ventana y documentos abiertos al iniciar"),
        ["RenderCacheBudget"] = ("Render cache budget", "Memoria de caché de renderizado"),
        ["CacheMbFormat"] = ("{0} MB", "{0} MB"),
        ["Print"] = ("Print...", "Imprimir..."),
        ["PrintError"] = ("Could not print the document.", "No se pudo imprimir el documento."),
        ["DocumentProperties"] = ("Document properties", "Propiedades del documento"),
        ["PropTitle"] = ("Title", "Título"),
        ["PropAuthor"] = ("Author", "Autor"),
        ["PropSubject"] = ("Subject", "Asunto"),
        ["PropCreator"] = ("Creator", "Creador"),
        ["PropProducer"] = ("Producer", "Productor"),
        ["PropFile"] = ("File", "Archivo"),
        ["PropSize"] = ("Size", "Tamaño"),
        ["PropPages"] = ("Pages", "Páginas"),
        ["PropPageDimensions"] = ("Page size", "Tamaño de página"),
        ["PropNone"] = ("(none)", "(ninguno)"),
        ["GoToPageNumber"] = ("Go to page {0}", "Ir a página {0}"),
        ["ViewMode"] = ("View mode", "Modo de vista"),
        ["ViewContinuous"] = ("Continuous", "Continuo"),
        ["ViewSinglePage"] = ("Single page", "Página única"),
        ["ViewTwoPages"] = ("Two pages", "Dos páginas"),
        ["DarkPageMode"] = ("Dark page mode", "Modo nocturno de página"),
        ["NewTab"] = ("Open another PDF", "Abrir otro PDF"),
        ["NewTabTitle"] = ("New tab", "Nueva pestaña"),
        ["CloseTab"] = ("Close tab", "Cerrar pestaña"),

        // Search
        ["Search"] = ("Search", "Buscar"),
        ["SearchPlaceholder"] = ("Search in document...", "Buscar en el documento..."),
        ["SearchNext"] = ("Next match", "Siguiente coincidencia"),
        ["SearchPrevious"] = ("Previous match", "Coincidencia anterior"),
        ["SearchNoResults"] = ("No results", "Sin resultados"),
        ["SearchResults"] = ("{0} of {1}", "{0} de {1}"),
        ["SearchNoDocument"] = ("Open a document to search", "Abre un documento para buscar"),
        ["SearchClear"] = ("Clear search", "Borrar búsqueda"),
        ["MatchCase"] = ("Match case", "Distinguir mayúsculas"),
        ["WholeWord"] = ("Whole word", "Palabra completa"),

        // Text selection
        ["Copy"] = ("Copy", "Copiar"),
        ["Cut"] = ("Cut", "Cortar"),
        ["Paste"] = ("Paste", "Pegar"),
        ["Undo"] = ("Undo", "Deshacer"),
        ["Redo"] = ("Redo", "Rehacer"),
        ["Delete"] = ("Delete", "Eliminar"),
        ["SelectAll"] = ("Select all", "Seleccionar todo"),
        ["NothingSelected"] = ("Select some text first.", "Selecciona texto primero."),
        ["CopiedCharacters"] = ("Copied {0} characters.", "Se copiaron {0} caracteres."),
        ["SelectTextHint"] = ("Drag to select text. Middle-drag to scroll.", "Arrastra para seleccionar texto. Arrastra con el botón central para desplazarte."),

        // Annotations
        ["Highlight"] = ("Highlight", "Resaltar"),
        ["RemoveHighlight"] = ("Remove highlight", "Quitar resaltado"),
        ["HighlightYellow"] = ("Yellow", "Amarillo"),
        ["HighlightGreen"] = ("Green", "Verde"),
        ["HighlightBlue"] = ("Blue", "Azul"),
        ["HighlightPink"] = ("Pink", "Rosa"),
        ["ToggleBookmark"] = ("Toggle bookmark", "Alternar marcador"),
        ["AddBookmark"] = ("Bookmark this page", "Marcar esta página"),
        ["RemoveBookmark"] = ("Remove bookmark", "Quitar marcador"),
        ["MyBookmarks"] = ("My bookmarks", "Mis marcadores"),
        ["DocumentOutline"] = ("Document outline", "Índice del documento"),
        ["BookmarkPageLabel"] = ("Page {0}", "Página {0}"),
        ["RenameBookmark"] = ("Rename bookmark", "Renombrar marcador"),
        ["HighlightColor"] = ("Highlight color", "Color de resaltado"),

        // Default PDF app
        ["DefaultPdfApp"] = ("Default PDF reader", "Lector de PDF predeterminado"),
        ["DefaultPdfActive"] = ("CyberPDF is your default PDF reader", "CyberPDF es tu lector de PDF predeterminado"),
        ["SetDefaultPdf"] = ("Set CyberPDF as default PDF reader", "Establecer CyberPDF como lector predeterminado"),
        ["DefaultPdfSettingsHint"] = ("Opened Windows Default Apps. Select CyberPDF for .pdf.", "Se abrió Aplicaciones predeterminadas. Elige CyberPDF para .pdf."),

        // About dialog
        ["AboutMenu"] = ("About...", "Acerca de..."),
        ["AboutTitle"] = ("About CyberPDF", "Acerca de CyberPDF"),
        ["AboutDesc"] = ("Your fast, lightweight PDF reader. Local, private and direct on PDFium.", "Tu lector de PDF rápido y ligero. Local, privado y directo sobre PDFium."),
        ["AboutMaintenance"] = ("System & Updates", "Sistema y actualizaciones"),
        ["CheckUpdates"] = ("Check for updates", "Buscar actualizaciones"),
        ["UpdateChecking"] = ("Checking for updates…", "Buscando actualizaciones…"),
        ["UpToDateHeadline"] = ("CyberPDF is up to date", "CyberPDF está actualizado"),
        ["UpToDate"] = ("You're up to date on {0}", "Estás al día con la versión {0}"),
        ["UpdateAvailable"] = ("Version {0} is available on GitHub.", "La versión {0} está disponible en GitHub."),
        ["UpdateError"] = ("Could not check for updates right now.", "No se pudo buscar actualizaciones ahora."),
        ["CopyDiagnostics"] = ("Copy diagnostics info", "Copiar info de diagnóstico"),
        ["DiagnosticsCopied"] = ("Diagnostics copied", "Info de diagnóstico copiada"),
        ["AboutSuiteTitle"] = ("More from CyberGems", "Más de CyberGems"),
        ["AboutSuiteMore"] = ("See all", "Ver todas"),
        ["WebsiteTooltip"] = ("Visit CyberGems website", "Visitar el sitio de CyberGems"),
        ["DocsTooltip"] = ("Open online documentation", "Abrir la documentación en línea"),
        ["GitHubTooltip"] = ("View project on GitHub", "Ver el proyecto en GitHub"),
        ["IssuesTooltip"] = ("Report a bug or open an issue", "Reportar un error o abrir un issue"),
        ["ReleasesTooltip"] = ("Browse releases and changelog", "Ver versiones y notas de cambios"),
        ["DonateTooltip"] = ("Donate to the project", "Donar al proyecto"),
        ["SuiteClock"] = ("CyberClock: clock, calendar and timers", "CyberClock: reloj, calendario y temporizadores"),
        ["SuiteFeeds"] = ("CyberFeeds: distraction-free RSS reader", "CyberFeeds: lector RSS sin distracciones"),
        ["SuiteLauncher"] = ("CyberLauncher: hot-corner app launcher", "CyberLauncher: lanzador con esquinas activas"),
        ["SuiteManager"] = ("CyberManager: lightweight task manager", "CyberManager: gestor de tareas ligero"),
        ["SuiteNotes"] = ("CyberNotes: personal offline notes", "CyberNotes: notas personales sin conexión"),
        ["SuitePaste"] = ("CyberPaste: clipboard history manager", "CyberPaste: historial del portapapeles"),
        ["SuiteSnap"] = ("CyberSnap: screenshots and annotations", "CyberSnap: capturas y anotaciones"),
        ["SuiteTray"] = ("CyberTray: tray quick launcher", "CyberTray: lanzador rápido en bandeja"),
        ["SuiteViewer"] = ("CyberViewer: fast image viewer", "CyberViewer: visor de imágenes"),
        ["SuiteWall"] = ("CyberWall: per-app Windows firewall", "CyberWall: firewall por aplicación"),

        // System tray menu
        ["TrayShow"] = ("Show", "Mostrar"),
        ["TrayHide"] = ("Hide", "Ocultar"),
        ["TrayOpenPdf"] = ("Open PDF...", "Abrir PDF..."),
        ["TraySettings"] = ("Settings...", "Configuración..."),
        ["TrayMostRecent"] = ("Most recent", "Más recientes"),
        ["TraySeeAllRecents"] = ("See all recent documents ({0})", "Ver todos los recientes ({0})"),
        ["TrayNoRecents"] = ("No recent documents", "Ningún documento reciente"),
        ["TrayHelp"] = ("Help", "Ayuda"),
        ["TrayMoreFromCyberGems"] = ("More from CyberGems", "Más de CyberGems"),
        ["TrayGitHub"] = ("GitHub", "GitHub"),
        ["TrayAllApps"] = ("All apps", "Todas las apps"),
        ["TrayPinIcon"] = ("Pin icon to taskbar...", "Fijar icono en la barra..."),
        ["TrayFaq"] = ("Frequently Asked Questions", "Preguntas frecuentes"),
        ["TrayChangelog"] = ("Changelog", "Changelog"),
        ["TrayWebsite"] = ("Website", "Sitio web"),
        ["TrayDonate"] = ("Donate", "Donar"),
        ["TrayAbout"] = ("About...", "Acerca de..."),
        ["TrayCheckUpdates"] = ("Check for Update...", "Buscar actualizaciones..."),
        ["TrayExit"] = ("Exit", "Salir"),
        ["TrayStatusVisible"] = ("Window visible", "Ventana visible"),
        ["TrayStatusHidden"] = ("Running in the background", "En segundo plano"),
        ["TraySectionRecents"] = ("Recent documents", "Documentos recientes"),
        ["TraySectionHelp"] = ("Help and support", "Ayuda y soporte"),
        ["TrayUnavailableTitle"] = ("Tray icon unavailable", "Icono de bandeja no disponible"),
        ["TrayUnavailableDesc"] = ("CyberPDF stayed open because the tray icon could not be registered. Close the window again to retry.", "CyberPDF sigue abierto porque no se pudo registrar el icono de la bandeja. Cierra la ventana de nuevo para reintentar."),

        // Close window confirmation modal
        ["CloseToTray"] = ("Close to tray", "Cerrar a la bandeja"),
        ["CloseDialogTitle"] = ("Close window", "Cerrar ventana"),
        ["CloseDialogDesc"] = ("What would you like to do when closing the window? Minimizing to tray keeps CyberPDF in the background; quitting closes it completely.", "¿Qué te gustaría hacer al cerrar la ventana? Minimizar a la bandeja mantiene CyberPDF en segundo plano; salir la cierra por completo."),
        ["CloseOptionTrayTitle"] = ("Minimize to tray", "Minimizar a la bandeja"),
        ["CloseOptionTrayDesc"] = ("Keeps CyberPDF in the background", "Mantiene CyberPDF en segundo plano"),
        ["CloseOptionQuitTitle"] = ("Quit", "Salir"),
        ["CloseOptionQuitDesc"] = ("Closes CyberPDF completely", "Cierra CyberPDF por completo"),
        ["CloseKeySpace"] = ("Space", "Espacio"),
        ["RememberChoice"] = ("Remember my choice", "Recordar mi elección"),
        ["CloseBehaviorLabel"] = ("When closing the window", "Al cerrar la ventana"),
        ["CloseBehaviorAsk"] = ("Ask every time", "Preguntar siempre"),
        ["CloseBehaviorTray"] = ("Tray", "Bandeja"),
        ["CloseBehaviorQuit"] = ("Quit", "Salir"),

        // Common dialog buttons
        ["Cancel"] = ("Cancel", "Cancelar"),
        ["Accept"] = ("Accept", "Aceptar"),
    };

    private static readonly Dictionary<string, (string En, string Es)> MapFallback = Map;

    public static string Get(string key)
    {
        if (!MapFallback.TryGetValue(key, out var pair))
        {
            // A missing key is a programming error; surface the key instead of an
            // empty string so it is visible during development and in reports.
            return "{" + key + "}";
        }
        return Current == Lang.Es ? pair.Es : pair.En;
    }

    public static string Format(string key, params object[] args)
        => string.Format(System.Globalization.CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>Every key defined, for completeness tests.</summary>
    public static IEnumerable<string> Keys => Map.Keys;
}
