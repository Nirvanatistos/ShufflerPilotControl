# ShufflerPilotControl

Convierte los regalos de TikTok LIVE en desafíos para tu partida retro. Elige qué hace cada regalo, juega en una sola ventana y deja que el shuffler alterne entre tus juegos sin perder el progreso.

**[Descargar para Windows x64 · 2.2.17](https://github.com/Nirvanatistos/ShufflerPilotControl/releases/download/v2.2.17/ShufflerPilotControl-Setup-v2.2.17.exe)** · [Guía paso a paso](docs/guia.md) · [Regalos y efectos](docs/regalos.md) · [Solución de problemas](docs/ayuda.md)

![Inicio de ShufflerPilotControl 2.2.17 y sus cuatro pasos de preparación](docs/screenshots/main-window.png)

## ¿Qué cambió desde la 2.2.14?

- **Una sola acción para acelerar.** Con **Aumentar velocidad**, elige de 1,05× a 5× y de 1 a 60 segundos por regalo. Las reglas anteriores conservan la velocidad y el tiempo que les diste.
- **Cada regalo suma tiempo.** Tres rosas de 10 segundos a 2× dan 30 segundos a 2×. Si llega otra velocidad, espera su turno.
- **Modo ciego.** Oculta la imagen mientras siguen el juego, el audio y los controles. La pantalla vuelve al terminar el tiempo.
- **Pruebas sin directo.** Ajusta la aceleración desde Pruebas rápidas o Simulador sin cambiar las reglas guardadas.

## Tu primera partida

1. Ejecuta el instalador. La primera instalación necesita internet para descargar y verificar BizHawk 2.11.1. El programa es gratuito y no incluye juegos ni firmware.
2. En **Inicio**, sigue los botones rojos. Importa tus juegos, prueba el arranque, configura el mando o teclado y asigna al menos un regalo. Los pasos completados quedan verdes.
3. Pulsa **Jugar** y ensaya en **Simulador**. Cuando estés en directo, escribe tu usuario en **Inicio** y pulsa **Conectar TikTok**.

Puedes jugar con NES, Super Nintendo, Nintendo 64, Sega Genesis / Mega Drive, Game Boy, Game Boy Color y Game Boy Advance. Consulta los [formatos de archivo y la configuración de controles](docs/guia.md).

## Elige qué quieres hacer

| Quiero… | Dónde empezar |
|---|---|
| Alternar juegos, retirar uno al cumplir la meta o continuar mañana | [Rotación y partidas](docs/guia.md#rotación-y-partidas) |
| Asignar una Rosa a 2× y una Galaxia a 4× | [Tutorial de regalos](docs/regalos.md) |
| Ver las 15 acciones y entender los combos | [Catálogo de efectos](docs/regalos.md#las-15-acciones) |
| Probar sin gastar monedas | [Ensayo con tres rosas](docs/regalos.md#ensayo-con-tres-rosas) |
| Actualizar, volver a otra versión o resolver un problema | [Ayuda](docs/ayuda.md) |

[Última publicación](https://github.com/Nirvanatistos/ShufflerPilotControl/releases/latest) · [Instaladores anteriores](releases-archive/) · [Registro de cambios](CHANGELOG.md) · [Informar un problema](https://github.com/Nirvanatistos/ShufflerPilotControl/issues)

## Créditos y desarrollo

Proyecto de **Nirvana Tis Tos** · [NirvanaRuns](https://nirvanaruns.cl). Usa [BizHawk](https://github.com/TASEmulators/BizHawk) para emular, [bizhawk-shuffler-2 de authorblues](https://github.com/authorblues/bizhawk-shuffler-2) para la rotación y [PirateTok/live-js](https://github.com/PirateTok/live-js) para los eventos de TikTok LIVE. [Avisos de terceros](docs/licencias/).

La interfaz WPF se compila con .NET 8 para Windows. Para empaquetar, publica el proyecto de interfaz en `src/CrowdControlPlus.UI/publish/local` como ejecutable único autocontenido para win-x64. Prepara el motor de authorblues en `App/shuffler` y Node.js 24.13.0 con las dependencias de `src/tiktok-bridge` en `App/tiktok-bridge`. Compila `src/installer/ShufflerPilotControl.iss` con Inno Setup 6. El repositorio contiene el código de la aplicación y requiere preparar esas dependencias por separado.
