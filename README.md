# ShufflerPilotControl

Cambia automáticamente entre tus juegos retro durante una transmisión de TikTok LIVE. Asigna regalos reales a acciones como duplicar la velocidad, ralentizar, pausar, reiniciar o cambiar el juego actual. El shuffler guarda el progreso de cada juego cuando cambia de ROM. Pulsa **Meta cumplida** en la barra superior para retirar el juego activo de la rotación de la partida.

![Ventana principal de ShufflerPilotControl](docs/screenshots/main-window.png)

## Instalar y salir en vivo

1. Descarga el instalador para Windows de [GitHub Releases](https://github.com/Nirvanatistos/ShufflerPilotControl/releases/latest). El instalador descarga y verifica BizHawk 2.11.1 desde su publicación oficial.
2. Abre la aplicación, importa tus ROMs de NES, Super Nintendo, Sega Genesis, Nintendo 64, Game Boy, Game Boy Color o Game Boy Advance y prueba su arranque y controles.
3. Ajusta el intervalo de cambios y elige una acción para cada regalo en **Regalos y efectos**. Las reglas iniciales incluyen Rosa para velocidad 2× y Helado para cámara lenta.
4. Inicia la partida y tu transmisión. Escribe tu usuario de TikTok y pulsa **Conectar TikTok**. Cuando indique que está conectado, los regalos reales que coincidan con tus reglas activarán los efectos.

Para ensayar sin transmitir, usa **Pruebas rápidas** o **Simulador**. **Prueba automática** se activa manualmente y empieza desactivada.

## Actualizaciones y desinstalación

Al iniciar, la aplicación consulta GitHub Releases. Si hay una nueva versión, puedes descargarla e instalarla desde la aplicación. La descarga se verifica con el tamaño y la huella SHA-256 publicados por GitHub. Una ventana muestra el progreso y, al reiniciar, se abren las [novedades de la versión instalada](docs/screenshots/update-notes.png).

Consulta [Versiones anteriores](releases-archive/) y el [registro de cambios](CHANGELOG.md). Al desinstalar, puedes elegir si borras también la configuración y las partidas guardadas. Los juegos importados se conservan.

## Créditos y compilación

- [BizHawk](https://github.com/TASEmulators/BizHawk), emulador.
- [authorblues/bizhawk-shuffler-2](https://github.com/authorblues/bizhawk-shuffler-2), motor de cambios y estados.
- [PirateTok/live-js](https://github.com/PirateTok/live-js), puente para eventos de TikTok LIVE.
- Logo de inicio aportado por NirvanaRuns. [Avisos de terceros](docs/licencias/).

La interfaz se compila con .NET 8 para Windows. Para generar el instalador, publica la interfaz en src/CrowdControlPlus.UI/publish/local, prepara en App el motor de authorblues y Node.js 24.13.0 con las dependencias instaladas desde src/tiktok-bridge, y compila src/installer/ShufflerPilotControl.iss con Inno Setup 6.
