<p align="center">
  <a href="./README.md">English</a> · Español
</p>

<p align="center">
  <a href="https://github.com/CyberGems/CyberPDF">
    <img src="https://cybergems.org/banners/es/cyberpdf.png" alt="CyberPDF, un lector de PDF rápido y ligero para Windows" />
  </a>
</p>

<p align="center">
  <a href="https://github.com/CyberGems/CyberPDF/releases/latest"><img src="https://img.shields.io/badge/Descargar-Última%20versión-0891B2?style=for-the-badge" alt="Descargar la última versión" /><img src="https://img.shields.io/badge/Windows_10%2F11_(64--bit)-2563EB?style=for-the-badge" alt="Windows 10/11 (64 bits)" /></a>
  &nbsp;<a href="https://github.com/CyberGems/CyberPDF/releases"><img src="https://img.shields.io/badge/Todas_las_versiones-30363D?style=for-the-badge&logo=github&logoColor=white" alt="Todas las versiones" /></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Licencia-GPL--3.0--only-1F2428.svg?style=flat-square&color=334155" alt="Licencia: GPL-3.0-only" />&nbsp;
  <img src="https://img.shields.io/badge/Plataforma-Windows_10%2F11-1F2428.svg?style=flat-square&color=334155" alt="Plataforma" />&nbsp;
  <img src="https://img.shields.io/badge/.NET-10-1F2428.svg?style=flat-square&logo=dotnet&logoColor=white&color=334155" alt=".NET 10" />&nbsp;
  <a href="https://github.com/CyberGems/CyberPDF/wiki"><img src="https://img.shields.io/badge/Wiki-Documentación-1F2428?style=flat-square&logo=gitbook&logoColor=white&color=334155" alt="Wiki" /></a>&nbsp;
  <a href="https://github.com/CyberGems/CyberPDF/blob/main/CHANGELOG.md"><img src="https://img.shields.io/badge/Changelog-475569?style=flat-square" alt="Registro de cambios" /></a>
</p>

---

<div align="center">

### Un lector de PDF rápido y ligero para Windows que no estorba mientras lees.

</div>

---

## 📑 Tabla de contenidos

- [👋 Introducción](#-introducción)
- [🖼️ Capturas](#️-capturas)
- [📕 ¿Por qué CyberPDF?](#-por-qué-cyberpdf)
- [✨ Funciones principales](#-funciones-principales)
- [⬇️ Instalación](#️-instalación)
- [🧭 Cómo usar la app](#-cómo-usar-la-app)
- [🛠️ Stack tecnológico y arquitectura](#️-stack-tecnológico-y-arquitectura)
- [⌨️ Atajos de teclado](#️-atajos-de-teclado)
- [⭐ Dale una estrella a CyberPDF](#-dale-una-estrella-a-cyberpdf)
- [❤️ Donar](#️-donar)
- [📄 Licencia](#-licencia)
- [❓ Preguntas frecuentes](#-preguntas-frecuentes)
- [🔗 Ver también](#-ver-también)

<details>
<summary><strong>🔗 Enlaces relacionados (fuera de este README)</strong></summary>

- 🌐 [CyberPDF en GitHub](https://github.com/CyberGems/CyberPDF) — código, versiones e incidencias
- 📚 [Documentación y FAQ — Wiki](https://github.com/CyberGems/CyberPDF/wiki) — guías y solución de problemas
- 💾 [Versiones](https://github.com/CyberGems/CyberPDF/releases) — instaladores, portátiles y registro de cambios
- 🟣 [Suite CyberGems](https://github.com/CyberGems) — todas las apps de código abierto

</details>

---

## 👋 Introducción

CyberPDF es un lector de PDF rápido y ligero para Windows. Abre varios documentos en pestañas, retoma la lectura donde la dejaste y te deja resaltar texto y añadir marcadores personales sin cambiar el PDF original. Busca, imprime y organiza tu lectura sin salir de la ventana.

Elige entre tres temas con 10 tintes de acento (incluido Plata) y seis idiomas de interfaz (inglés, español, alemán, francés, italiano y portugués), sin cuentas ni servicios en la nube.

*Gratis y de código abierto (GPL-3.0-only): sin anuncios, sin rastreo, sin telemetría y sin SDK de análisis. Tus PDF y anotaciones se quedan en tu equipo. CyberPDF se conecta a GitHub para comprobar si hay actualizaciones o descargar una cuando lo pides. Puedes desactivar las comprobaciones automáticas en Ajustes.*

> 🌐 La interfaz admite varios idiomas. Consulta [Idiomas y localización](https://github.com/CyberGems/CyberPDF/wiki/Languages-and-Localization-es) para ver la lista actual y cómo cambiarlos.

---

## 🖼️ Capturas

<img src="./docs/screenshots/main-es.png" alt="Ventana principal de CyberPDF mostrando CyberGems Horizonte, panel de marcadores y resaltado amarillo" />

_Ventana del lector en tema predeterminado con el panel lateral (marcadores personales e índice del documento) y un resaltado guardado._

Consulta la galería completa de capturas en [cybergems.org](https://cybergems.org/es/apps/cyberpdf#capturas).

---

## 📕 ¿Por qué CyberPDF?

Muchos lectores ligeros arrancan rápido pero no tienen las herramientas que usas cada día, o las añaden y se vuelven lentos. CyberPDF se mantiene ágil y sencillo e incluye pestañas, búsqueda, organización de páginas, anotaciones locales e impresión.

La parte técnica queda fuera de la vista: PDFium, el motor de PDF que usa Chromium, funciona dentro de una ventana nativa de Windows, sin cargar un navegador. Consulta [Funciones](https://github.com/CyberGems/CyberPDF/wiki/Features-es) para ver todas las herramientas y [docs/architecture.md](docs/architecture.md) para el diseño de renderizado y las mediciones.

---

## ✨ Funciones principales

- **Lectura rápida y sencilla.** Arranca rápido y se desplaza con fluidez incluso en documentos grandes, con modos Continuo, Página única y Dos páginas, zoom del 10 % al 800 %, ajuste al ancho o a la página, rotación y filtro de página oscuro.
- **Pestañas y sesiones.** Mantén varios PDF abiertos en una ventana, cambia con un selector de pestañas buscable, reabre pestañas cerradas y restaura la sesión anterior cuando quieras.
- **Búsqueda y navegación.** Buscador flotante con mayúsculas, palabra completa, contador en vivo y navegación con `F3`, además de miniaturas, índice, marcadores personales y salto de página con `Ctrl+G`.
- **Organización de páginas.** Reordena miniaturas, gira o elimina páginas, extrae rangos, combina PDF con rangos por archivo y deshaz o rehaz ediciones antes de guardar.
- **Anotaciones locales.** Los resaltados en cuatro colores y marcadores personales se guardan por documento en tu equipo y no se incrustan en el PDF, así que otros lectores no los muestran. **Guardar documento como...** conserva una copia local de las anotaciones dentro de CyberPDF, y **Exportar anotaciones...** las guarda en un archivo Markdown para compartir con interruptores independientes de resaltados y marcadores.
- **Privado por diseño.** Sin cuentas, nube, telemetría ni analítica, y los PDF no pueden ejecutar scripts dentro del lector. La comprobación de actualizaciones opcional es la única petición automática de red.
- **Listo para cada día.** Tres temas con diez tintes de acento e intensidad ajustable, seis idiomas de interfaz, Ajustes con búsqueda, hoja de atajos, acciones del Explorador e icono en la bandeja.

Consulta [Funciones](https://github.com/CyberGems/CyberPDF/wiki/Features-es) para ver todos los controles y detalles.

---

## ⬇️ Instalación

### Instalar (recomendado)

1. Descarga el último instalador desde [Versiones](https://github.com/CyberGems/CyberPDF/releases/latest).
2. Ejecuta `CyberPDF-Setup-<version>.exe`. No necesita permisos de administrador y puede asociar los archivos `.pdf` con CyberPDF.
3. Inicia CyberPDF. No hace falta el runtime de .NET ni herramientas de desarrollo: la compilación publicada es autocontenida.

### Versión portátil

- Descarga `CyberPDF-v<version>-Portable-win-x64.zip` desde la [última versión](https://github.com/CyberGems/CyberPDF/releases/latest).
- Descomprime en cualquier carpeta y ejecuta `CyberPDF.exe`.
- La publicación incluye un archivo vacío `portable.marker`: los ajustes, resaltados y logs se guardan junto al ejecutable, así que la carpeta puede viajar en un USB. Borra ese archivo (o usa el instalador) para una instalación por usuario, donde los datos viven en `%LOCALAPPDATA%\CyberPDF`.

### 🛡️ Windows SmartScreen

Windows puede avisar la primera vez que ejecutes el instalador porque la app aún no está firmada digitalmente. El código es público, así que puedes comprobar exactamente qué hace. Cuando Smart App Control está activado, Windows rechaza programas sin firmar; consulta la [política de firma de código](https://github.com/CyberGems/.github/blob/main/CODE_SIGNING.md). Verifica la descarga con los checksums SHA-256 de las notas de la versión.

---

## 🧭 Cómo usar la app

Arrancas en la pestaña de inicio con tus archivos recientes. Abre un PDF con `Ctrl+O`, arrástralo a la ventana o pasa una ruta por línea de comandos. Elige Continuo, Página única o Dos páginas desde la barra de herramientas y usa el panel lateral para miniaturas, marcadores e índice del documento.

Los resaltados y marcadores se guardan localmente por documento, así que no hace falta una cuenta. Se quedan en el almacén local de anotaciones de CyberPDF en este equipo: **Guardar documento como...** crea una copia idéntica del PDF y conserva las anotaciones de esa copia dentro de CyberPDF, pero no se incrustan en el archivo y otros lectores de PDF no las mostrarán. Los PDF protegidos piden contraseña en un diálogo temático, y la última página, el zoom y la rotación vuelven al reabrir el documento.

Para la guía completa, consulta [Cómo usar CyberPDF](https://github.com/CyberGems/CyberPDF/wiki/How-Do-You-Use-es).

---

## 🛠️ Stack tecnológico y arquitectura


### Requisitos del sistema

| Requisito | Mínimo |
|---|---|
| **Sistema operativo** | Windows 10 de 64 bits o posterior |
| **Arquitectura** | x64 |
| **Procesador** | Doble núcleo a 2 GHz o equivalente |
| **Memoria** | 2 GB |
| **Espacio en disco** | ~125 MB |
| **Entorno de ejecución** | Ninguno (compilación autocontenida) |
| **Privilegios** | Usuario estándar |

### Entorno de ejecución

CyberPDF es una aplicación WinForms sobre .NET 10 que llama a PDFium de Chromium mediante P/Invoke directo. La compilación publicada es autocontenida, así que Windows no necesita tener instalado el runtime de .NET.

### Por qué es rápido

CyberPDF llama directamente a PDFium de Chromium desde una ventana nativa de WinForms y renderiza solo las páginas visibles en franjas horizontales, así los píxeles existen una sola vez en memoria y el consumo se mantiene estable. Consulta [docs/architecture.md](docs/architecture.md) para el hilo único del motor, el diseño por franjas, la caché de 64 MB por defecto y las mediciones que respaldan estas decisiones.

### Medido

Compilación autocontenida en carpeta, medida en la máquina de desarrollo con un perfil limpio y escalado al 150 %. Son resultados medidos, no estimaciones:

| | |
|---|---|
| Arranque hasta la primera ventana | ~2,5-4,6 s |
| Memoria, ventana vacía | 20-22 MB privados (63-69 MB residentes) |
| Memoria, documento normal | 28-30 MB privados (76-86 MB residentes) |
| Memoria, página alta extrema | 51-52 MB privados (99-103 MB residentes) |
| Descarga del instalador | 39 MB |
| Instalado | 121 MB |

Los detalles completos y las alternativas descartadas están en [docs/architecture.md](docs/architecture.md).

### Compilar desde el código

Requisitos: Windows 10 o posterior (64 bits), .NET SDK 10 y PowerShell 5.1 o posterior.

```powershell
# Restaurar el motor nativo (descarga y verifica PDFium)
./scripts/Fetch-Pdfium.ps1

# Compilar y ejecutar
dotnet build CyberPDF.slnx -c Release
./src/CyberPDF.UI/bin/Release/net10.0-windows/CyberPDF.exe

# Ejecutar sin compilar aparte, con un documento opcional
dotnet run --project src/CyberPDF.UI/CyberPDF.UI.csproj -c Release -- documento.pdf

# Pruebas (unitarias e integración; el test de extremo a extremo queda fuera)
dotnet test CyberPDF.slnx -c Release --filter "FullyQualifiedName!~CyberPDF.E2E"

# Test de extremo a extremo de escritorio: lanza la ventana real y la controla con UI Automation
node scripts/e2e.mjs --release

# Compilación autocontenida en carpeta
./scripts/Publish-CyberPDF.ps1
```

### Verificar una compilación

Hay dos modos ocultos para comprobar una compilación en una máquina real:

```powershell
# Imprime métricas de diseño, franjas y memoria para un documento
CyberPDF.exe --diag documento.pdf --diag-out informe.txt

# Igual, pero se desplaza y hace zoom antes: ahí es donde aparecería una fuga
CyberPDF.exe --diag --stress documento.pdf --diag-out informe.txt

# Guarda la ventana tal como la pinta la propia aplicación
CyberPDF.exe --shot salida.png documento.pdf
```

### 🌍 Ayuda a traducir

¿Encontraste una redacción mejor o un error en una traducción? Abre un pull request contra el catálogo de un idioma en este repositorio. Cambia solo el valor traducido, usa un pull request por idioma y ejecuta la verificación de localización antes de enviarlo. Consulta la [guía de traducciones](https://cybergems.org/es/translations/) o la [ruta del catálogo y el comando](https://github.com/CyberGems/CyberPDF/wiki/Languages-and-Localization-es).

---

## ⌨️ Atajos de teclado

Pulsa `Ctrl+/` dentro de la app para abrir la hoja de atajos buscable, o consulta [Atajos de teclado](https://github.com/CyberGems/CyberPDF/wiki/Keyboard-Shortcuts-es) para ver la lista completa.

| Teclas | Acción |
|---|---|
| `Ctrl+O` / `Ctrl+P` | Abrir / imprimir |
| `Ctrl+F` / `Ctrl+G` | Buscar / ir a página |
| `Ctrl+S` / `Ctrl+T` | Guardar una copia / nueva pestaña |
| `Ctrl+B` / `Alt+L` | Marcador / resaltar |
| `F4` / `Ctrl+,` | Panel lateral / Ajustes |

---

## ⭐ Dale una estrella a CyberPDF

¿Te sirve **CyberPDF**? Deja una ⭐ en GitHub para apoyar el desarrollo y ayudar a más personas a encontrarla.

<p align="center">
  <a href="https://github.com/CyberGems/CyberPDF">
    <img src="https://cybergems.org/media/star/cyberpdf-star-es.gif" alt="Dale una estrella a CyberPDF en GitHub" width="680" />
  </a>
</p>

---

## ❤️ Donar

**CyberPDF** es 100% gratuito y de código abierto. Si te resulta útil, considera [donar](https://cybergems.org/es/donate) o [dar una estrella al repo en GitHub](https://github.com/CyberGems/CyberPDF) para apoyar el desarrollo. [Lee la historia completa](https://cybergems.org/es/about/) detrás del proyecto. ¡Gracias! 🙏

<p align="center">
  <a href="https://github.com/sponsors/CyberGems"><img src="https://img.shields.io/badge/Sponsor-GitHub-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white" alt="Patrocina a CyberGems en GitHub" /></a>
</p>

<p align="center">
  <a href="https://www.paypal.com/donate/?hosted_button_id=M4PY3UPJA5Y6Q"><img src="https://img.shields.io/badge/Donar-PayPal-0070BA?style=for-the-badge&logo=paypal" alt="Donar con PayPal" /></a>
</p>

<p align="center">
  <a href="https://ko-fi.com/cybergems"><img src="https://img.shields.io/badge/Apóyame_en_Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Apoyar en Ko-fi" /></a>
</p>

<p align="center">
  <a href="https://buymeacoffee.com/cybergems"><img src="https://img.shields.io/badge/Cómprame%20un%20café-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=black" alt="Comprar un café" /></a>
</p>

<div align="center">

<details>
<summary><b>Donaciones en cripto (BTC, ETH, USDT, LTC, DOGE) — pulsa para ver las direcciones</b></summary>

| Activo | Dirección | QR |
|---|---|---|
| **<img src="src/assets/donate/btc.svg" width="18" height="18" alt="" />&nbsp;&nbsp;BTC** | <pre><code>bc1q5mxzz05nmvsheqzx7970euswta3fksxzcfzag4</code></pre> | <img src="src/assets/donate/qr-btc.png" width="90" height="90" alt="QR de BTC" /> |
| **<img src="src/assets/donate/eth.svg" width="18" height="18" alt="" />&nbsp;&nbsp;ETH** | <pre><code>0x79b703Ec0f77493679Fcd280aF3b983E20c580B8</code></pre> | <img src="src/assets/donate/qr-eth.png" width="90" height="90" alt="QR de ETH" /> |
| **<img src="src/assets/donate/usdt.svg" width="18" height="18" alt="" />&nbsp;&nbsp;USDT (ERC20 / BEP20)** | <pre><code>0x79b703Ec0f77493679Fcd280aF3b983E20c580B8</code></pre> | <img src="src/assets/donate/qr-eth.png" width="90" height="90" alt="QR de USDT" /> |
| **<img src="src/assets/donate/usdt.svg" width="18" height="18" alt="" />&nbsp;&nbsp;USDT (TRC20)** | <pre><code>TSVbSk1HSyZ1NprCnAYiw56ECwXgH887mD</code></pre> | <img src="src/assets/donate/qr-usdt-tron.png" width="90" height="90" alt="QR de USDT TRC20" /> |
| **<img src="src/assets/donate/ltc.svg" width="18" height="18" alt="" />&nbsp;&nbsp;LTC** | <pre><code>LWGnEHgcFCE2BRkzLnsdPDD8Y8ZeDK577X</code></pre> | <img src="src/assets/donate/qr-ltc.png" width="90" height="90" alt="QR de LTC" /> |
| **<img src="src/assets/donate/doge.svg" width="18" height="18" alt="" />&nbsp;&nbsp;DOGE** | <pre><code>DRJ8XKP6PiSZ2amMWDeBawkfD2Sy2WTBsy</code></pre> | <img src="src/assets/donate/qr-doge.png" width="90" height="90" alt="QR de DOGE" /> |

> ⚠️ Envía solo el activo indicado en la red indicada. Usar la red equivocada puede perder los fondos de forma permanente.

</details>

</div>

---

## 📄 Licencia

CyberPDF se distribuye bajo los términos de la GNU General Public License v3.0 únicamente (GPL-3.0-only). Consulta [LICENSE](LICENSE) para leer el texto completo. PDFium y sus dependencias incluidas se distribuyen con sus propias licencias, que acompañan a la compilación publicada.

Este proyecto usa asistentes de programación con IA. Consulta la [declaración de uso de IA](AI-DISCLOSURE.es.md). Consulta la [política de privacidad](PRIVACY.es.md) para saber qué guarda la app en el equipo y cómo se conecta a GitHub para las actualizaciones.

Copyright (C) 2026 CyberGems

---

## ❓ Preguntas frecuentes

Para preguntas frecuentes y solución de problemas, consulta la [FAQ](https://github.com/CyberGems/CyberPDF/wiki/FAQ-es).

---

## 🔗 Ver también

Más apps gratuitas, de código abierto y que respetan tu privacidad, de [**CyberGems**](https://github.com/CyberGems):

| App | Descripción |
|:---:|---|
| 🕐&nbsp;[**CyberClock**](https://github.com/CyberGems/CyberClock#readme) | Reloj, calendario, temporizadores, sonidos ambientales y reloj hablado opcional en una app ligera. |
| 📢&nbsp;[**CyberFeeds**](https://github.com/CyberGems/CyberFeeds#readme) | Lector RSS y Atom local de alto rendimiento, rápido, privado y cómodo para leer. |
| 🚀&nbsp;[**CyberLauncher**](https://github.com/CyberGems/CyberLauncher#readme) | Lanzador de apps para Windows con esquinas activas, programador, monitor del sistema y terminal integrado. |
| 💻&nbsp;[**CyberManager**](https://github.com/CyberGems/CyberManager#readme) | Gestor de tareas ligero y rápido, virtualizado y nativo de NT, una alternativa potente al Administrador de tareas. |
| 📝&nbsp;[**CyberNotes**](https://github.com/CyberGems/CyberNotes#readme) | App de notas privada con texto enriquecido, carpetas, pestañas y almacenamiento local protegido con bcrypt. |
| ⚡&nbsp;[**CyberPaste**](https://github.com/CyberGems/CyberPaste#readme) | Gestor del portapapeles privado para texto, código, imágenes, HTML y archivos. |
| 📸&nbsp;[**CyberSnap**](https://github.com/CyberGems/CyberSnap#readme) | Suite de capturas y anotación con herramientas vectoriales, OCR rápido, grabación y cuentagotas. |
| ⭐&nbsp;[**CyberTray**](https://github.com/CyberGems/CyberTray#readme) | Lanzador de bandeja de alto rendimiento con hotspots, monitorización, gestor de procesos y una estantería con búsqueda de apps, archivos y enlaces. |
| 💫&nbsp;[**CyberViewer**](https://github.com/CyberGems/CyberViewer#readme) | Visor y editor de imágenes completo, pensado para usuarios ocasionales y avanzados. |
| 🛡️&nbsp;[**CyberWall**](https://github.com/CyberGems/CyberWall#readme) | Firewall de Windows fácil de usar con reglas por app en tiempo real basadas en el motor WFP del kernel. |

➡️ **[Todas las aplicaciones en cybergems.org](https://cybergems.org/es/)**

<div align="center" style="background:#0D0F17; border:1px solid rgba(0,255,255,0.12); border-radius:12px; padding:28px 20px; margin-top:32px;">

### ¡Gracias por usar CyberPDF! 🎉

Hecho por [**CyberGems**](https://cybergems.org/es/)

</div>
