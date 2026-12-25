[Inicio](../README.md) · [Primera partida](guia.md) · [Regalos y efectos](regalos.md)

# Ayuda y actualizaciones

## Antes de emitir

| Problema | Qué revisar |
|---|---|
| Jugar está deshabilitado | Sigue el paso rojo de Inicio. Confirma los controles de cada consola y al menos una regla de regalo activa. Si solo habilitas el shuffler, incluye dos juegos. |
| Una ROM no arranca | Extrae los archivos comprimidos, comprueba el [formato](guia.md) y repite Probar arranque. Omite el archivo si quieres seguir con los demás. Algunos sistemas requieren firmware propio. |
| El mando aparece pero no responde | En **Config → Controllers**, confirma el dispositivo y el jugador. Prueba dentro del juego cuando no haya efectos activos. El dibujo en pantalla solo muestra pulsaciones. |
| No aparece la actualización | Abre **Ajustes y versiones**, entra en las actualizaciones y pulsa **Buscar Actualizaciones** con conexión a internet. |

## Durante el directo

**El regalo aparece pero no activa lo esperado.** Comprueba el nombre, el valor unitario y la regla activa. Revisa si hay reglas de «Cualquier regalo» o rangos que también coincidan. Comprueba que la partida esté en marcha. Prueba la acción en **Pruebas rápidas** y luego [simula el regalo](regalos.md#ensayo-con-tres-rosas). Si ambos funcionan, revisa la conexión al directo y el regalo que realmente llegó.

**La velocidad parece incorrecta.** Mira el porcentaje en **Inicio**. Las velocidades diferentes esperan su turno y los regalos repetidos alargan el efecto. **Velocidad 100%** restablece la velocidad y vacía la cola de aceleraciones y cámara lenta. Úsalo con cuidado durante el directo.

**La pantalla está negra pero se oye el juego.** Revisa si está activo **Modo ciego**. Varios regalos suman segundos. Espera a que termine sin reiniciar la partida.

**No puedo rebobinar.** Juega unos segundos después de abrir, cambiar o reiniciar el juego. El historial se construye durante la partida y depende del núcleo. No permite retroceder al juego anterior de la rotación.

**TikTok no conecta.** Confirma que el canal está en vivo, que el nombre de usuario es correcto y que completaste los pasos de Inicio. Una simulación local no confirma la conexión a TikTok.

## Actualizar y volver a una versión anterior

1. Guarda la partida antes de actualizar. Si aparece una versión nueva, lee sus novedades y elige instalarla o posponerla.
2. Mantén la aplicación abierta durante la descarga y verificación del tamaño y de la huella SHA-256 del instalador. La aplicación se reiniciará al completar la instalación.
3. Revisa las novedades y pulsa **Entendido**.

![Novedades después de actualizar desde la versión 2.2.14](screenshots/update-notes.png)

Para volver atrás, usa **Ajustes y versiones → Actualizaciones y versiones anteriores**. Busca actualizaciones, selecciona una versión del historial y pulsa **Instalar versión seleccionada**. También tienes el [archivo de instaladores](../releases-archive/).

**Antes de retroceder**, cierra la aplicación y haz una copia privada de las carpetas `config` y `shuffler` de tu instalación. La ruta predeterminada es `%LOCALAPPDATA%\Programs\ShufflerPilotControl`. Las versiones antiguas pueden desconocer reglas nuevas, por ejemplo la aceleración unificada de la 2.2.17.

Al desinstalar puedes elegir si borras también la configuración y las partidas guardadas. Los juegos importados se conservan.

## Informar de un problema

Abre una [incidencia](https://github.com/Nirvanatistos/ShufflerPilotControl/issues) con la versión, consola, pasos, resultado esperado y lo que ocurrió. Indica si fue en Pruebas rápidas, Simulador o TikTok LIVE. Oculta nombres de espectadores, rutas personales y datos de acceso. No adjuntes juegos ni firmware.
