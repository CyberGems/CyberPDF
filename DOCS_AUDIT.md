# Auditoría documental de CyberPDF

**Fecha:** 7 de diciembre de 2026
**Alcance:** `README.md`, `README.es.md`, `AI-DISCLOSURE.md`, `AI-DISCLOSURE.es.md`,
`THIRD_PARTY_NOTICES.md`, `CHANGELOG.md`, `docs/architecture.md`, las 14 páginas de
`CyberPDF.wiki`, la ficha `_Website/src/data/apps/cyberpdf.json` y la fila de CyberPDF en
`SUITE-I18N.md`.
**Versión auditada:** repositorio en `d1b2469`, 74 commits por delante de la etiqueta
`v0.3.1`. `Directory.Build.props` declara `0.3.1`.
**Modo:** solo lectura. No se modificó ningún archivo del repositorio, la wiki ni el sitio.

## Método

Cada afirmación documental se contrastó contra el código fuente, el instalador `.iss`, los
flujos de trabajo de CI y los artefactos del repositorio. Los números de línea citados
corresponden al estado actual del árbol de trabajo. Un hallazgo se marca como **confirmado**
solo cuando existe una línea concreta de código o configuración que lo demuestra; lo que no
pudo comprobarse sin ejecutar la aplicación aparece al final, separado.

## Resumen

| ID | Severidad | Asunto |
|---|---|---|
| P-01 | Alta | La wiki dice que `Alt+M` resalta texto; el resaltado es `Alt+L` |
| P-02 | Alta | El instalador no marca por defecto la asociación `.pdf`, pero cuatro documentos lo afirman |
| P-03 | Alta | No existe `PRIVACY.md` y la app hace una petición de red activada por defecto |
| P-04 | Media-alta | `architecture.md` da el actualizador por no implementado y las instalaciones por manuales |
| P-05 | Media | `Ctrl+Shift+T` existe y no está documentado; la wiki niega que haya atajos de dos modificadores |
| P-06 | Media | Se documentan seis idiomas; la última release publicada es anterior a ellos |
| P-07 | Media | El nombre del ZIP portátil documentado omite el prefijo `v` que la release usa |
| P-08 | Media | La licencia no usa el identificador SPDX `GPL-3.0-only` |
| P-09 | Media-baja | La wiki describe tipos de contenido que no existen en un lector de PDF |
| P-10 | Baja | `SUITE-I18N.md` dice 294 claves; los seis catálogos tienen 295 |
| P-11 | Baja | Un comentario del instalador dice 117 MB; README y arquitectura dicen 122 MB |
| P-12 | Baja | «Windows 10 1803 o posterior» no es verificable desde el repositorio |
| P-13 | Baja | `architecture.md` sigue redactado como esqueleto de fase 0 |
| W-01 | Alta | La ficha declara `"license": "GPLv3"` en lugar de `GPL-3.0-only` |
| W-02 | Alta | La ficha promete «privado y sin conexión» con una comprobación de red activa por defecto |
| W-03 | Media | El README enlaza a `cybergems.org/apps/cyberpdf`, que no se genera mientras la ficha esté en borrador |
| W-04 | Baja | La ficha no tiene captura aunque el repositorio sí tiene una |
| W-05 | Baja | La ficha describe seis idiomas como disponibles |

---

# Hallazgos del repositorio y la wiki

## P-01 — La wiki dice que `Alt+M` resalta texto; el resaltado real es `Alt+L`

**Severidad: alta.** Es el único hallazgo que hace que un usuario que siga la documentación
ejecute la acción equivocada.

- `CyberPDF.wiki/How-Do-You-Use.md:22` — «…y `Alt+M` resalta todo el rango.»
- `CyberPDF.wiki/How-Do-You-Use.md:31` — «Selecciona texto y pulsa `Alt+M` para resaltarlo…»
- `CyberPDF.wiki/How-Do-You-Use-es.md:22` y `:31` — las mismas dos frases en español.

El código no coincide:

- `src/CyberPDF.UI/MainWindow.cs:3582` — `case Keys.L when e.Alt:` → `AddHighlight(...)`
- `src/CyberPDF.UI/MainWindow.cs:3586` — `case Keys.M when e.Alt:` → `ShowMoreMenu()`

El propio repositorio documenta lo correcto en otros dos sitios: `README.md:239` y
`README.es.md:239` asignan `Alt+L` a «Highlight the selection», y
`CyberPDF.wiki/Keyboard-Shortcuts.md:31,37` hace lo mismo. La wiki se contradice a sí misma:
`How-Do-You-Use` envía al menú More y `Keyboard-Shortcuts` dice la verdad.

**Corrección:** sustituir `Alt+M` por `Alt+L` en las cuatro apariciones (dos por idioma).

## P-02 — El instalador no marca por defecto la asociación `.pdf`

**Severidad: alta.** La documentación describe como comportamiento por defecto algo que el
instalador no hace, en cinco documentos distintos.

`CyberPDF.iss:99`:

```
Name: "assocpdf"; Description: "{cm:AssocPdf}"; GroupDescription: "{cm:AssocGroup}"
```

No hay `Flags: checkedonce` (ni `checked`). En Inno Setup una entrada de `[Tasks]` sin esa
bandera aparece **desmarcada**. La sección `[Code]` no la marca en ningún momento: el único
uso de `WizardIsTaskSelected('assocpdf')` está en `CyberPDF.iss:177`, ya en `ssPostInstall`,
es decir, leyendo la decisión del usuario, no imponiéndola. `InitializeWizard`
(`CyberPDF.iss:165-167`) solo asigna un texto de ayuda a la lista de tareas; no marca nada.

Documentos que afirman lo contrario:

- `README.md:104` — «default PDF reader setup in Settings (and checked by default in the installer)»
- `README.es.md:104` — «(y activada por defecto en el instalador)»
- `CyberPDF.wiki/Installation-and-Setup.md:10` — «offers to set CyberPDF as your default PDF reader (checked by default)»
- `CyberPDF.wiki/FAQ.md:21` — «The installer also keeps `.pdf` association checked by default.»
- `CHANGELOG.md` (0.3.0, EN y ES) — «enabled by default in the installer» / «marcado por defecto en el instalador»

**Corrección:** decidir cuál es la intención real. Si la asociación debe venir marcada,
añadir `Flags: checkedonce` a la tarea `assocpdf`. Si debe ser una elección explícita del
usuario, corregir los cinco textos. La primera opción es coherente con el changelog y con el
resto de la suite; la segunda respeta mejor la decisión del usuario sobre el manejador
predeterminado de Windows. Cualquiera de las dos exige tocar código o documentación, pero no
ambos.

## P-03 — No existe `PRIVACY.md` y la app hace una petición de red activada por defecto

**Severidad: alta.** El resto de la suite publica `PRIVACY.md` y `PRIVACY.es.md`. CyberPDF no
tiene ninguno de los dos, y sin embargo abre una conexión a Internet sin intervención del
usuario.

Comportamiento real:

- `src/CyberPDF.Common/Settings/AppSettings.cs:36` — `public bool AutoCheckForUpdates { get; set; } = true;`
- `src/CyberPDF.UI/MainWindow.Updates.cs:30` — `await Task.Delay(TimeSpan.FromSeconds(3), ...)`
  seguido de `CheckForUpdatesAsync(manual: false)`. La comprobación ocurre tres segundos
  después de abrir la ventana, una vez por sesión (`_updateCheckedThisSession`).
- `src/CyberPDF.UI/Services/UpdateService.cs:50` — destino
  `https://api.github.com/repos/CyberGems/CyberPDF/releases/latest`.
- `src/CyberPDF.UI/Services/UpdateService.cs:318-324` — el cliente envía
  `User-Agent: CyberPDF/<versión>`, de modo que GitHub conoce la versión instalada.
- `src/CyberPDF.UI/Services/UpdateService.cs:202` — `DownloadUpdateAsync` descarga el paquete
  y `:289` lo ejecuta con `Process.Start`.

Es una práctica razonable y bien acotada (las descargas solo se aceptan desde `github.com` y
`githubusercontent.com`, `UpdateService.cs:312-316`), pero no está divulgada en ningún
documento de privacidad. `README.md:66` dice «no ads, no tracking, no telemetry» y eso es
cierto: no hay telemetría. Lo que falta es la divulgación de una conexión de red con la
versión del cliente.

**Corrección:** crear `PRIVACY.md` y `PRIVACY.es.md` con, como mínimo, una sección
«Update checks» que diga qué se pide (`api.github.com`, releases de CyberPDF), cuándo (tres
segundos después del arranque, una vez por sesión), qué se envía (la versión en el
User-Agent), cómo desactivarlo (Settings → actualizaciones automáticas) y que desactivarlo no
impide comprobar manualmente desde Acerca de. Añadir el enlace desde `README.md` y desde la
wiki.

## P-04 — `architecture.md` da el actualizador por no implementado

**Severidad: media-alta.** El documento afirma que el actualizador no existe y que las
instalaciones son manuales. El código descarga y lanza el instalador.

`docs/architecture.md:97-99`, bajo el título **«What is not implemented yet»**:

```
- Updater (the About dialog checks GitHub releases, but installs stay manual)
```

Código:

- `src/CyberPDF.UI/Services/UpdateService.cs:202` — `DownloadUpdateAsync`, con progreso
  (`UpdateDownloadProgress`) y verificación SHA-256 (`UpdateAsset.Sha256`).
- `src/CyberPDF.UI/Services/UpdateService.cs:289` — `Process.Start(start)` sobre el
  instalador descargado.
- `src/CyberPDF.UI/MainWindow.Updates.cs` — fases de aviso, descarga y error
  (`UpdateNoticePhase`, `_updateDownload`, `_updatePackage`, `_updateError`).

La documentación de usuario también se queda corta: `README.md:106` describe «GitHub update
check», que sugiere solo una consulta, cuando el flujo completo descarga y ejecuta el
instalador.

**Corrección:** sacar el actualizador de «What is not implemented yet» y describirlo en su
propia sección. Conviene que `README.md` y la wiki digan con claridad que la actualización
descarga y ejecuta el instalador, porque es una acción con consecuencias para el usuario.

## P-05 — `Ctrl+Shift+T` existe y no está documentado

**Severidad: media.** Además contradice una afirmación explícita de la wiki.

- `src/CyberPDF.UI/MainWindow.cs:3614` — `case Keys.T when e.Control && e.Shift:` →
  `ReopenClosedTab()`.

No aparece en `README.md:215-250`, ni en `README.es.md`, ni en
`CyberPDF.wiki/Keyboard-Shortcuts.md`, ni en `-es.md`.

El problema no es solo la omisión. `CyberPDF.wiki/Keyboard-Shortcuts.md:5` afirma:

> **Shortcuts use one modifier.** […] Two-modifier combinations are reserved for hotkeys that
> work from any app, and **CyberPDF has none**.

`Ctrl+Shift+T` es una combinación de dos modificadores y es local, no global. La frase es
falsa tal como está escrita.

**Corrección:** añadir `Ctrl+Shift+T` («Reopen closed tab» / «Reabrir pestaña cerrada») a las
cuatro tablas y reformular la frase de la wiki para que describa la convención sin negar la
excepción.

## P-06 — Se documentan seis idiomas; la última release publicada es anterior a ellos

**Severidad: media.** Quien siga las instrucciones de instalación no obtiene lo que el README
describe.

- `CHANGELOG.md:7-15` sitúa los idiomas alemán, francés, italiano y portugués bajo
  **`## [Unreleased]`**.
- La última etiqueta es `v0.3.1`; `HEAD` está 74 commits por delante
  (`git describe` → `v0.3.1-74-gd1b2469`).
- `CHANGELOG.md` para `[0.3.1]` no menciona idiomas nuevos.

Afirmaciones que describen seis idiomas como estado actual: `README.md:64` («six interface
languages»), `README.md:104`, `CHANGELOG.md:11,15` (el instalador «offers all six languages»),
`CyberPDF.wiki/Home.md:9,28` y `CyberPDF.wiki/Installation-and-Setup.md:30`. En el
repositorio es cierto: `src/CyberPDF.Common/I18n/Locales/` contiene los seis catálogos y
`CyberPDF.iss:53-58` declara las seis lenguas del instalador. Pero `README.md:115` remite a
`releases/latest`, y esa release es la 0.3.1.

**Corrección:** publicar la versión que ya contiene el trabajo (el changelog la tiene lista) o
acotar la afirmación mientras no exista. Un release 0.4.0 resuelve el hallazgo por completo y
también P-02 si se decide marcar la asociación por defecto.

## P-07 — El nombre del ZIP portátil documentado omite el prefijo `v`

**Severidad: media.**

`README.md:121` y `README.es.md:121` prometen `CyberPDF-<version>-Portable-win-x64.zip`.
`CyberPDF.wiki/Installation-and-Setup.md:17` repite `CyberPDF-{version}-Portable-win-x64.zip`.

El flujo real construye el nombre con la etiqueta completa:

- `.github/workflows/release.yml:66-72` — `$v = "${{ github.ref_name }}"` y `VERSION=$v`, es
  decir `v0.3.1`.
- `.github/workflows/release.yml:85` — `./CyberPDF-${{ env.VERSION }}-Portable-win-x64.zip`.

El resultado es `CyberPDF-v0.3.1-Portable-win-x64.zip`, con `v`. Lo confirma el artefacto que
sigue en el árbol de trabajo: `CyberPDF-v0.1.0-Portable-win-x64.zip`.

Nótese que el instalador sí usa la versión sin prefijo, y el propio flujo lo comenta en
`release.yml:90-91` («The installer version has no 'v' prefix; the tag keeps it»). La
documentación aplicó al ZIP la convención del instalador.

**Corrección:** escribir `CyberPDF-v<version>-Portable-win-x64.zip` en los tres documentos, o
cambiar `release.yml:85` para que use `$bare`. La primera opción es un cambio de una línea por
documento.

## P-08 — La licencia no usa el identificador SPDX `GPL-3.0-only`

**Severidad: media.** Es una convención de la suite y afecta a cómo GitHub y los empaquetadores
identifican la licencia.

El archivo `LICENSE` es correcto: 674 líneas, 35.149 bytes, sha256 que empieza por
`3972dc9744f6499f`, exactamente el texto canónico GPL-3.0 de la suite. El problema está en la
redacción que lo acompaña:

- `README.md:17` — insignia `License-GPL--3.0`
- `README.md:309` — «distributed under the terms of the GNU General Public License v3.0»
- `README.es.md:17` y `:309` — lo mismo en español
- `CyberPDF.wiki/_Footer.md:1` — «licensed under [GPLv3]» y «con licencia [GPLv3]», ambos en la
  misma línea

**Corrección:** usar `GPL-3.0-only` en la insignia, en la sección License y en el pie de la
wiki, en inglés y en español. El texto completo del `LICENSE` no se toca.

## P-09 — La wiki describe tipos de contenido que no existen en un lector de PDF

**Severidad: media-baja.** Es texto heredado de otra app de la suite y delata que la página no
se revisó al adaptarla.

`CyberPDF.wiki/Languages-and-Localization.md:27`:

> User content is not translated. **Article titles, notes, file names and clipboard items**
> keep the language they were created in.

`CyberPDF.wiki/Languages-and-Localization-es.md:27`:

> Los **títulos de artículos, notas**, nombres de archivo y **elementos del portapapeles**
> conservan el idioma en que se crearon.

CyberPDF no tiene artículos, notas ni portapapeles. Lo que sí tiene y no se traduce son los
nombres de archivo, los resaltados y los marcadores personales.

**Corrección:** reescribir la frase con el contenido real de la app en ambos idiomas.

## P-10 — `SUITE-I18N.md` dice 294 claves; los catálogos tienen 295

**Severidad: baja.**

La fila de CyberPDF en `SUITE-I18N.md` dice «294 keys in
`src/CyberPDF.Common/I18n/Locales/*.json`». El recuento real, objeto por objeto, es 295 en los
seis archivos:

| Catálogo | Claves |
|---|---|
| `de.json` | 295 |
| `en.json` | 295 |
| `es.json` | 295 |
| `fr.json` | 295 |
| `it.json` | 295 |
| `pt-BR.json` | 295 |

**Corrección:** actualizar la cifra a 295. Conviene comprobar si el guard
`scripts/check-i18n.ps1` publica el número y tomar de ahí el valor, para no volver a
desincronizarse.

## P-11 — Un comentario del instalador dice 117 MB; README y arquitectura dicen 122 MB

**Severidad: baja.** Inconsistencia interna, sin impacto para el usuario.

- `CyberPDF.iss:104` — «the downloaded size is far smaller than the ~117 MB on disk»
- `README.md:166` — `| Installed | 122 MB |`
- `docs/architecture.md:77-78` — «38 MB (compresses the 122 MB install)» y «Installed | 122 MB»

**Corrección:** unificar en 122 MB, que es el valor medido y el que se repite en dos
documentos.

## P-12 — «Windows 10 1803 o posterior» no es verificable desde el repositorio

**Severidad: baja.** Puede ser correcto, pero nada en el repositorio lo respalda.

`README.md:172` exige «Windows 10 1803 or later». Ningún `.csproj` declara
`SupportedOSPlatformVersion` ni `MinimumOSVersion`; todos se limitan a
`<TargetFramework>net10.0-windows</TargetFramework>` (`src/CyberPDF.UI/CyberPDF.UI.csproj:5` y
equivalentes). El instalador tampoco restringe la versión: `CyberPDF.iss` fija
`ArchitecturesAllowed=x64compatible` pero no un mínimo de sistema operativo.

**Corrección:** o declarar el mínimo en el proyecto (`SupportedOSPlatformVersion`) para que la
afirmación tenga respaldo técnico, o rebajar el texto a lo que .NET 10 garantiza. Si se
mantiene 1803, conviene decir de dónde sale ese número.

## P-13 — `architecture.md` sigue redactado como esqueleto de fase 0

**Severidad: baja.** Documento interno, pero se enlaza desde el README y desde el FAQ.

- `docs/architecture.md:3` — «Phase 0 skeleton: the decisions that govern the code…»
- `docs/architecture.md:93-97` — el título «What is not implemented yet» introduce una frase
  que reconoce que «tabs, password entry, clickable links, printing and the suite-standard
  More menu and settings modal **all shipped since then**». Mezcla lo entregado con lo
  pendiente bajo un título que promete solo lo pendiente.

**Corrección:** quitar la referencia a fase 0 y separar en dos listas: lo que ya está y lo que
falta.

---

# Hallazgos de la ficha web

## W-01 — La ficha declara `"license": "GPLv3"` en lugar de `GPL-3.0-only`

**Severidad: alta.** Es el campo que el sitio publica como licencia de la app.

`_Website/src/data/apps/cyberpdf.json:9`:

```json
"license": "GPLv3",
```

El resto de fichas ya corregidas usan el identificador SPDX. Mismo problema que P-08, pero en
el dato que consume la web.

**Corrección:** `"license": "GPL-3.0-only"`.

## W-02 — La ficha promete «privado y sin conexión» con una comprobación de red activa por defecto

**Severidad: alta.** Es una afirmación de privacidad que el código no cumple al pie de la
letra.

`_Website/src/data/apps/cyberpdf.json:20-21`, en la descripción:

> Everything stays private and offline: no accounts, no cloud sync and no telemetry.
>
> Todo permanece privado y sin conexión: sin cuentas, sin nube y sin telemetría.

«Sin cuentas» y «sin telemetría» son correctos. «Sin conexión» no: la app consulta
`api.github.com` tres segundos después del arranque con `AutoCheckForUpdates = true` por
defecto (P-03), y además puede descargar y ejecutar el instalador (P-04).

**Corrección:** sustituir «and offline» por una fórmula que distinga lo que es cierto (no hay
cuentas, no hay nube, no hay telemetría, los documentos no salen del equipo) de la única
conexión existente (comprobar actualizaciones en GitHub, desactivable). Enlazar al
`PRIVACY.md` que propone P-03.

## W-03 — El README enlaza a una página del sitio que no se genera

**Severidad: media.** El enlace está roto mientras la ficha siga en borrador.

`README.md:78` (y `README.es.md:78`) envían a
`https://cybergems.org/apps/cyberpdf#screenshots`.

La ficha tiene `"published": false` (`cyberpdf.json:3`) y las rutas se generan solo para las
fichas publicadas:

- `_Website/src/data/apps.ts:141` — `export const apps = appEntries.filter((app) => app.published === true);`
- `_Website/src/pages/apps/[slug].astro:7-9` — `getStaticPaths()` recorre `apps`.

Por tanto `/apps/cyberpdf` no se construye y el enlace devuelve 404.

**Corrección:** publicar la ficha cuando esté lista, o quitar el enlace del README hasta
entonces. Es preferible lo primero: la ficha ya está casi completa y solo le falta la captura
(W-04).

## W-04 — La ficha no tiene captura aunque el repositorio sí tiene una

**Severidad: baja.**

`cyberpdf.json:170` — `"screenshot": null`. El repositorio contiene
`docs/screenshots/main-en.png`, que es la imagen que el README usa en `README.md:74` y que
describe la ventana con panel lateral y un resaltado guardado.

**Corrección:** asignar esa captura a la ficha, o generar las versiones EN/ES con la escala
correcta siguiendo el registro de `_Website/docs/screenshots.md`.

## W-05 — La ficha describe seis idiomas como disponibles

**Severidad: baja.** Depende de P-06 y se resuelve con la misma release.

`cyberpdf.json:92` — «Default, Gray and Light themes, live switching between six languages and
system tray support».

Los temas son correctos: `src/CyberPDF.Common/Settings/AppSettings.cs:4-16` define exactamente
`Default`, `Gray` y `Light`. Los seis idiomas existen en el repositorio pero no en la release
publicada, como se detalla en P-06.

---

# Lo que se verificó y está correcto

Para que la corrección no toque lo que ya está bien:

- **Los 30 atajos de la tabla del README existen** en `MainWindow.cs`, uno por uno, con la
  acción declarada. Solo falta `Ctrl+Shift+T` (P-05).
- **`Ctrl+Rueda` y `Shift+Rueda`** están implementados en
  `src/CyberPDF.UI/Controls/PageViewer.cs:1434-1454`.
- **El rango de zoom 10 %–800 %** coincide con `Math.Clamp(zoom, 0.1f, 8f)`
  (`PageViewer.cs:265`).
- **Los cuatro colores de resaltado** son reales: `Yellow`, `Green`, `Blue`, `Pink` en
  `src/CyberPDF.Common/Settings/AnnotationStore.cs:13-18`.
- **Los tres temas** y sus nombres coinciden con la ficha web.
- **Las rutas de datos** son exactas: `%LOCALAPPDATA%\CyberPDF\annotations.json`
  (`AnnotationStore.cs:88,120`) y el marcador `portable.marker` (`AppPaths.cs:15`).
- **La restauración de sesión viene activada por defecto**, como dice el README:
  `AppSettings.cs:28` (`RestoreSession = true`).
- **Los modos ocultos de diagnóstico existen**: `--diag`, `--diag-out`, `--stress` y `--shot`
  están en `DiagnosticsProbe.cs`, `Program.cs:93` y `ScreenshotProbe.cs:16`.
- **El menú de la bandeja** contiene exactamente lo que el README enumera (Mostrar/Ocultar,
  Abrir PDF, Ajustes, recientes, Ayuda, Acerca de, actualizaciones y Salir), según las claves
  de `TrayController.cs`.
- **El instalador no pide administrador**: `PrivilegesRequired=lowest` en `CyberPDF.iss:42`.
- **El instalador ofrece las seis lenguas**: `CyberPDF.iss:53-58`.
- **Las licencias de terceros se empaquetan** donde dice el documento: 18 textos en
  `native/pdfium/licenses/` y `publish-win64/licenses/{pdfium,pdfium-binaries.txt}`.
- **Las rutas de imagen del README existen**, incluidos los SVG y QR de donación bajo
  `src/assets/donate/`.
- **El logo de la wiki** apunta a una ruta real
  (`src/CyberPDF.UI/Assets/CyberPDF.png`).
- **Los scripts que la wiki manda ejecutar existen**: `scripts/check-i18n.ps1` y
  `_dotgithub/scripts/phrasebook.py`.
- **`cybergems.org/translations/` existe** (`_Website/src/pages/translations.astro`).
- **La página de ajustes que cita el FAQ existe**: `CloseBehaviorLabel = "When closing the
  window"` en `en.json`.
- **El archivo `LICENSE` es el canónico de la suite** (674 líneas, sha256 `3972dc9744f6499f`).
- **El repositorio no versiona binarios**: `CyberPDF-Setup-*.exe` y `*-Portable-win-*.zip`
  están en `.gitignore`, así que los archivos 0.1.0 del árbol son residuos locales y no un
  problema del repositorio.

# Requiere verificación con la app en ejecución

Estos puntos no se pueden resolver leyendo el código y no se incluyen como hallazgos:

1. **Las cifras de rendimiento.** El README publica 0,24–0,36 s de arranque, 19/24/50 MB
   privados y 38 MB de descarga. `architecture.md` aporta tablas más detalladas. Son
   mediciones de una máquina concreta y solo se confirman ejecutando `--diag` en el equipo de
   referencia. Nótese que `README.md:162-164` y `architecture.md:79` dan cifras distintas para
   «memoria privada con un documento abierto» (24 MB frente a 41 MB) porque describen
   escenarios distintos —carpeta publicada frente a build instalado—; conviene decirlo
   explícitamente para que no parezca una contradicción.
2. **El texto del diálogo de cierre.** `CHANGELOG.md` (0.3.1) promete `Enter` para minimizar y
   `Espacio` para salir; las claves existen (`CloseKeySpace`), pero el orden y el
   comportamiento real del diálogo piden una comprobación visual.
3. **La captura `docs/screenshots/main-en.png`** debe contrastarse con la ventana real antes de
   usarla en la ficha web (W-04), especialmente ahora que el panel lateral y la barra de
   herramientas han cambiado.
4. **SmartScreen y Smart App Control.** El README describe el aviso como esperable en un
   binario sin firmar. Solo se confirma instalando en una máquina limpia.

# Prioridad sugerida

1. **P-01** — es el único que induce a error al usuario y se corrige en cuatro líneas.
2. **P-02** — decidir la intención y alinear código o los cinco textos.
3. **P-03 y W-02** — crear `PRIVACY.md` y ajustar la frase de la ficha. Van juntos.
4. **P-04 y P-05** — corregir `architecture.md` y documentar `Ctrl+Shift+T`.
5. **P-06, W-03, W-04, W-05** — publicar la release y la ficha; resuelve los cuatro a la vez.
6. **P-07, P-08, W-01, P-09** — correcciones de redacción de bajo riesgo.
7. **P-10 a P-13** — higiene documental.
