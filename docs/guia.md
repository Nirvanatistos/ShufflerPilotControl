[Inicio](../README.md) · [Regalos y efectos](regalos.md) · [Ayuda](ayuda.md)

# Del instalador al primer directo

Descarga el archivo **ShufflerPilotControl-Setup-v2.2.17.exe** desde [GitHub Releases](https://github.com/Nirvanatistos/ShufflerPilotControl/releases/tag/v2.2.17). Los archivos «Source code» son para desarrollo. Ejecuta el instalador con internet y abre ShufflerPilotControl. El emulador y los scripts se cargan desde la aplicación.

## Los cuatro pasos de Inicio

![Vista de Inicio con el primer paso pendiente](screenshots/main-window.png)

### 1. Importar juegos

Elige tus propios archivos. La aplicación copia los juegos a la biblioteca. Activa **Cambios de juego** para alternarlos y **Efectos universales** para las acciones sobre el juego activo. Para probar una sola ROM, deja activados los efectos y desactiva los cambios.

| Consola | Archivos |
|---|---|
| NES | `.nes`, `.fds` |
| Super Nintendo | `.sfc`, `.smc` |
| Sega Genesis / Mega Drive | `.md`, `.gen`, `.smd`, `.bin` |
| Nintendo 64 | `.z64`, `.n64`, `.v64` sin comprimir |
| Game Boy, Color y Advance | `.gb`, `.gbc`, `.gba` sin comprimir |

Para NES, Super Nintendo y Genesis también puedes usar un ZIP con un solo juego. Extrae primero los archivos RAR. La extensión por sí sola no garantiza que el juego arranque.

### 2. Probar arranque

Espera mientras BizHawk intenta abrir cada juego incluido. Si alguno falla, ve a **Juegos**, haz clic derecho en su fila y omítelo. También puedes seleccionarlo y usar el botón de la biblioteca. El juego omitido se conserva para volver a incluirlo más adelante. Repite la prueba si cambias la lista.

### 3. Configurar controles

Conecta el mando antes de iniciar la prueba. En el menú de BizHawk dentro del área de juego, abre **Config → Controllers** y asigna el teclado o mando. Prueba Start, la cruceta y los botones dentro de un nivel. Pulsa **Confirmar controles** y repite para cada consola pendiente. El dibujo del mando en **Ajustes y versiones → Apariencia y mandos** sirve para mostrar las pulsaciones.

### 4. Asignar regalos

Abre **Asignar regalos**, deja activa al menos una regla de regalo que corresponda a un modo habilitado y pulsa **Confirmar asignación de regalos**. Un comando del chat por sí solo no completa este paso. Si eliges únicamente cambios de juego, incluye al menos dos juegos y asigna un regalo al cambio.

Sigue el [ejemplo con una Rosa](regalos.md) para comprobar la regla antes de emitir.

## Rotación y partidas

![Biblioteca y opciones de rotación en Juegos](screenshots/shuffler-options.png)

- En **Juegos**, elige el intervalo mínimo y máximo en segundos, el orden y si quieres cambios automáticos. Prueba con 20 y 60 segundos. Activa por separado la cuenta visual y el sonido si quieres anticipar el cambio. Pulsa **Guardar y Aplicar en Vivo**.
- El shuffler guarda el estado al cambiar de juego y lo recupera cuando ese juego vuelve. **Cambiar juego ahora** fuerza el siguiente cambio. **Meta cumplida** retira el juego actual de la rotación de esa partida después de confirmar. También puedes configurar su atajo en **Juegos**.
- **Nueva partida** empieza desde cero. Deja el nombre vacío para usar uno automático. Para hacer una pausa, usa **Pausar partida** en la barra superior. Al cerrar la ventana durante una partida activa, elige guardar si quieres retomar el avance.
- Para volver, selecciona la sesión en **Inicio** y pulsa **Continuar partida**. **Guardar copia** duplica una partida guardada. Puedes renombrarla sin empezar de nuevo.

## Conectar TikTok LIVE

1. Inicia la partida y confirma que puedes mover al personaje. Deja **Prueba automática** desmarcada.
2. Inicia la transmisión en TikTok. En **Inicio**, escribe el usuario del canal que está en vivo y pulsa **Conectar TikTok**.
3. Comprueba el indicador de conexión. Abre **Chat** para revisar regalos y alertas. **Panel** muestra u oculta los ajustes mientras juegas.
4. Si aparece el regalo pero no ocurre lo esperado, revisa la [lista de comprobaciones](ayuda.md).
