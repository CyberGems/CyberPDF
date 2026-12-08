[English](PRIVACY.md) · **Español**

# Privacidad

CyberPDF se ejecuta en local y no tiene servidor propio. No crea cuentas, no recoge telemetría y no envía analítica a ninguna parte. Los documentos que abres nunca salen de tu equipo.

## Qué sale de tu equipo

Una sola petición, y solo si la comprobación de actualizaciones está activada:

- **Comprobación de actualizaciones.** Tres segundos después de abrir la ventana, una vez por sesión, CyberPDF consulta `https://api.github.com/repos/CyberGems/CyberPDF/releases/latest`. La petición no lleva contenido de documentos, ni nombres de archivo, ni ningún identificador tuyo. GitHub ve tu dirección IP y el User-Agent de la app, que incluye la versión instalada (`CyberPDF/<versión>`).

Puedes desactivarla en **Ajustes**. Con la comprobación automática apagada no se pide nada al arrancar; las comprobaciones manuales desde **Acerca de** y desde el menú de la bandeja siguen disponibles y solo se ejecutan cuando las pulsas.

### Si aceptas una actualización

Cuando existe una versión más reciente y la aceptas, CyberPDF descarga el instalador desde `github.com` o `githubusercontent.com` —no se acepta ningún otro dominio—, lo verifica contra el SHA-256 publicado con la versión y después lo ejecuta. Es el mismo instalador que descargarías tú desde la página de versiones. Si lo rechazas, la app no cambia.

## Qué se queda en tu equipo

Todo lo demás, en la carpeta de datos de la app:

- `settings.json`: tema, idioma, preferencias de lectura y el interruptor de actualizaciones
- `annotations.json`: tus resaltados de texto y marcadores personales de página, por documento
- `logs/cyberpdf.log`: un registro con tamaño limitado que puedes copiar desde **Acerca de** al informar de un problema

Las instalaciones normales guardan esa carpeta en `%LOCALAPPDATA%\CyberPDF`. Las versiones portátiles la guardan junto al ejecutable, porque la publicación incluye un archivo vacío `portable.marker`. Al desinstalar se elimina la aplicación; borra la carpeta para eliminar también los datos.

## Documentos y PDFium

El renderizado ocurre por completo en tu equipo mediante la biblioteca PDFium incluida. La compilación se distribuye sin el motor JavaScript V8 y sin soporte XFA, así que ninguno de los dos puede ejecutar scripts ni alcanzar la red. CyberPDF no abre documentos remotos, no descarga nada de lo que un PDF apunte y no sube archivos a ninguna parte.

## Nada se sincroniza

No hay sincronización en la nube, ni servicio de copia de seguridad, ni registro remoto. Tus resaltados, marcadores y posición de lectura se quedan en la carpeta anterior salvo que los copies tú.

## Registro como lector predeterminado

Si pides que CyberPDF sea tu lector de PDF predeterminado, escribe un registro por usuario bajo `HKCU` en el registro de Windows para que abrir un archivo `.pdf` lo lance. Ese registro no sale del equipo, y al desinstalar se elimina cuando todavía apunta a CyberPDF.
