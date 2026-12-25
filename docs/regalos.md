[Inicio](../README.md) · [Primera partida](guia.md) · [Ayuda](ayuda.md)

# Regalos, combos y efectos

## Configura dos velocidades con una misma acción

![Ejemplo de reglas para Rosa, Helado y Galaxia](screenshots/gifts.png)

1. Abre **Regalos y Efectos**. Comprueba si ya existe una regla para **Rosa**. Si existe, usa **Ajustar** en su fila. Si no existe, elige **Regalo Exacto (Nombre)**, escribe `ros` y selecciona la Rosa de 1 moneda. Fíjate en el valor para distinguir regalos con el mismo nombre.
2. Selecciona **Aumentar velocidad**. Pulsa **Ajustar** y mueve los controles a **2×** y **10 s**. Guarda el ajuste. Si estás creando una regla, pulsa también **Agregar**.
3. Repite con **Galaxia**, esta vez a **4×** durante **20 s**. Si usas las reglas del ejemplo de la imagen, desactiva antes la de Galaxia para que no active también el modo ciego.
4. Revisa las filas activas y pulsa **Confirmar asignación de regalos**. Si más adelante cambias las reglas, vuelve a confirmar.

![Ventana para ajustar la duración y la velocidad de una recompensa](screenshots/speed.png)

Cada regla guarda sus propios valores. **Restablecer** devuelve la aceleración a 2× durante 10 s. Las reglas creadas con las cuatro velocidades antiguas se convierten al abrir la versión 2.2.17.

## Elige el disparador

| Disparador | Cuándo se activa |
|---|---|
| Regalo exacto | Al recibir ese regalo. Si conoces su ID, también puedes escribirlo con el prefijo `#`. |
| Rango de monedas | Cuando el valor de **una unidad** entra en el intervalo. Tres rosas de una moneda siguen siendo regalos de una moneda. |
| Cualquier regalo | En todos los regalos. Puede coincidir con otra regla activa. |
| Comando de chat | Cuando el mensaje coincide con el comando configurado, por ejemplo `!turbo`. |

El catálogo puede variar según el país y el directo. La aplicación aprende regalos recibidos y permite importar un catálogo JSON. **Cargar reglas recomendadas** reemplaza las reglas actuales.

## Ensayo con tres rosas

![Simulador con campos de espectador, regalo y cantidad](screenshots/simulator.png)

1. Empieza una partida y entra a un nivel donde puedas moverte. Para esta prueba usa la regla de Rosa a 2× durante 10 s.
2. En **Simulador** elige la misma Rosa, escribe **3** en **Cantidad** y pulsa **Simular regalo**. No necesitas emitir ni gastar monedas.
3. Comprueba en **Inicio** la velocidad del emulador. Debe marcar 200 % durante unos 30 segundos y regresar al 100 % si no hay otra velocidad en espera. Prueba con un regalo sin regla para comprobar que no active la acción.

**Pruebas rápidas** aplica la acción directamente al juego. Al probar la aceleración puedes elegir otros valores sin editar reglas. **Prueba automática** ensaya acciones mientras juegas sin conexión a TikTok. Déjala desactivada al emitir. El simulador comprueba las reglas locales, pero no verifica la entrega de eventos desde TikTok ni reproduce la espera entre eventos reales.

## Qué se acumula

- Cada regalo con duración añade su tiempo, incluso si llega en una racha o mientras la misma acción está activa. Aumenta el tiempo, no el multiplicador. Las velocidades diferentes esperan en orden. Un cambio de juego conserva los efectos temporales, salvo el historial de rebobinado, que pertenece al juego activo.
- **Suma tiempo** es automático. **xCombo** se reserva para acciones instantáneas. Si lo marcas, se envían hasta seis repeticiones por evento aceptado. **Cooldown** fija la espera entre activaciones de esas reglas. Los comandos del chat también conservan su espera.
- Start queda bloqueado durante los efectos temporales. La pausa de la barra superior permite detener la sesión.

## Las 15 acciones

Los tiempos de la tabla son los iniciales. Los efectos temporales permiten de 1 a 60 segundos por regalo, excepto el rebobinado.

| Acción | Qué hace |
|---|---|
| Aumentar velocidad | De 1,05× a 5×. Empieza en 2× por 10 s. El rendimiento depende del equipo y del juego. |
| Cámara lenta | De 0,10× a 0,95×. Empieza en 0,5× por 10 s. |
| Modo ciego | Cubre la imagen durante 5 s. El juego y el audio continúan. Si capturas esa ventana, tu audiencia también verá la pantalla negra. |
| Mantener izquierda | Fuerza la dirección durante 3 s. |
| Mantener derecha | Fuerza la dirección durante 3 s. |
| Mantener arriba | Fuerza la dirección durante 3 s. |
| Mantener abajo | Fuerza la dirección durante 3 s. |
| Invertir cruceta | Intercambia izquierda y derecha, arriba y abajo durante 10 s. |
| Congelar controles | Bloquea botones durante 4 s mientras el juego sigue. |
| Caos de controles | Introduce pulsaciones aleatorias durante 8 s. |
| Rebobinar en pantalla | Retrocede visualmente 5 s por defecto. El límite es 15 s o el historial disponible, según el núcleo. |
| Reiniciar el juego actual | Reinicia la ROM que está en pantalla. Puedes perder avance del nivel. |
| Cambiar de juego YA | Pide al shuffler el siguiente juego de la rotación. |
| Guardar trampa | Guarda un punto de retorno para esa partida. |
| Devolver a la trampa | Recupera el punto guardado. Úsalo después de guardar una trampa en el mismo juego. |
