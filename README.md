# WiFi Audio – Consola Behringer → VBAN → OBS

Envía la mezcla de una consola **Behringer** (XR18/MR18, X32/M32 o FLOW 8) desde la **PC 1** hasta **OBS** en la **PC 2**
por la red local, usando el protocolo público **VBAN**. No necesita VB-Audio Matrix ni Voicemeeter.

```
Consola ──USB──► PC 1: WiFi Audio Sender ──VBAN (UDP 6980)──► PC 2: OBS + plugin "VBAN Audio Input"
                      ▲                                                │
                      └──────────── confirmación de emparejamiento ◄───┘   (luz verde / roja)
```

## Contenido

| Carpeta | Qué es |
|---|---|
| `sender/` | App de Windows (C# / .NET 8) para la PC 1: captura un par de canales del driver ASIO y los envía por VBAN. |
| `obs-plugin/` | Plugin nativo de OBS (C++, plantilla oficial) para la PC 2: fuente **"Entrada de audio VBAN"** y dock **"Estado VBAN"**. |
| `installer/` | Scripts de Inno Setup que generan los dos instaladores. |
| `.github/workflows/build.yml` | Compila todo en GitHub y genera los instaladores. |

## Publicar una versión y actualizaciones automáticas

**Publicar (tú):** cada vez que cambies algo y quieras que las PC se actualicen:
1. Sube los cambios a `main` (`git push`) y espera a que **Actions → build** termine en verde.
2. En **Actions → build → Run workflow**, escribe la versión (por ejemplo `0.5.0`, siempre mayor que la anterior) y pulsa **Run workflow**.
   Eso crea la etiqueta `v0.5.0` y una **Release** con los instaladores (emisor de 64 y de 32 bits, plugin de OBS y zip manual).
   (Alternativa: `git tag v0.5.0 && git push origin v0.5.0`.)

**Actualizar (automático):**

| | Cuándo busca | Cómo se instala |
|---|---|---|
| **Emisor (PC 1)** | 4 s después de abrir y cada 6 horas | En silencio, sin permisos de administrador; la app se reinicia sola y retoma la transmisión. Si hay una transmisión ya emparejada, espera a que no la haya o a que pulses **Actualizar ahora**. |
| **Plugin (PC 2)** | Al abrir OBS | Se descarga en segundo plano y se instala **al cerrar OBS** (Windows no permite reemplazar un plugin cargado). Estado y opciones en el dock **Estado VBAN**. |

Ambos descargan solo desde las releases de este repositorio y comprueban la huella SHA-256 que publica GitHub.
El emisor tiene un interruptor **"Instalar actualizaciones automáticamente"** y el plugin otro en su dock.

**Primera vez (migración desde las versiones 1-4):** los instaladores nuevos se instalan solo para tu usuario (sin administrador).
Desinstala antes, desde *Configuración → Aplicaciones*, **"WiFi Audio Sender"** y **"WiFi Audio - Plugin VBAN para OBS"**.
El instalador del plugin avisa si encuentra la copia antigua dentro de la carpeta de OBS. Desde la versión nueva en adelante todo se actualiza solo.

## Obtener los instaladores a mano

Pestaña **Releases** del repositorio (o **Actions → build → Artifacts** para compilaciones sin publicar).

## Consolas compatibles y elección de la mezcla

En la app eliges **Consola**, **Driver ASIO** y **Fuente a transmitir** (un par estéreo de canales del driver).
La app detecta la consola por el nombre del driver. Qué mezcla llega a cada par (Main LR o un bus) lo decide la
consola, y el botón **"¿Cómo asigno Main o un bus en la consola?"** explica los pasos de cada modelo.

| Consola | Driver | Fuente recomendada | Buses |
|---|---|---|---|
| **XR18 / MR18** (XR16, XR12) | ASIO de X AIR | USB 17-18, con Main LR o un bus asignado en *In/Out → USB Sends* | Sí, asignándolos a USB 17/18 |
| **X32 / M32** | ASIO de la tarjeta X-USB o X-UF | Par de tarjeta al que enrutes Main LR o un bus (*Routing → Card Out*) | Sí, vía ruteo de salidas |
| **FLOW 8** | ASIO de FLOW 8 | Streaming: canales 1-2 (Main). Recording: canales 9-10 (Main L/R) | No: solo Main y entradas |
| Otra interfaz | Cualquier ASIO | Cualquier par de entradas | Según la interfaz |

Notas: la X32 necesita la tarjeta de expansión X-USB (o X-UF). Los nombres de pantalla de los menús pueden variar según el firmware.
La app no modifica el ruteo de la consola; solo captura el par que elijas.

## PC 1 – WiFi Audio Sender

1. Cierra cualquier otra app que use el driver ASIO de la consola (VB-Audio Matrix, DAW, etc.): el driver solo admite una.
2. Instala y abre **WiFi Audio Sender**.
3. Elige **consola**, **driver**, **fuente**, la **IP de la PC 2**, nombre del stream (`XR18LR` por defecto), puerto `6980` y 48000 Hz.
4. Pulsa **Iniciar transmisión**. Los medidores deben moverse.

Si el driver deja de entregar audio, la app reintenta cada 5 s.

## PC 2 – Plugin para OBS

1. Cierra OBS e instala **WifiAudio-OBS-Plugin-Setup** (detecta la carpeta de OBS y abre el puerto UDP 6980 en el Firewall).
   Alternativa manual: copia el contenido del zip (`bin/64bit` → `obs-plugins/64bit`, `data` → `data/obs-plugins/obs-vban-audio`).
2. En OBS: **Fuentes → + → Entrada de audio VBAN**. Deja el nombre `XR18LR` y el puerto `6980`.
3. Si el audio se adelanta o atrasa respecto al video: *Propiedades de audio avanzadas → Desfase de sincronización*.

Opciones de la fuente: nombre del stream (vacío = acepta cualquiera), puerto UDP y **búfer anti-cortes** (40 ms por defecto).

## Aspecto

- **Emisor (PC 1):** interfaz moderna en dos columnas con tarjetas (*Transmisión*, *Destino*, *Origen del audio*, *Opciones*).
  Sigue el **tema claro u oscuro de Windows** y usa su **color de acento**; si cambias el tema con la app abierta, se actualiza sola.
  La barra de título también toma el tema. Las listas, interruptores y medidores son propios (no los controles clásicos de Windows).
- **Plugin (OBS):** el dock **Estado VBAN** muestra una tarjeta por fuente (punto de color, nombre, puerto y estado) y otra de actualizaciones.
  Toma los colores de la paleta de OBS, así que acompaña a su tema.

## Luces de emparejamiento

El plugin responde al emisor con un pequeño paquete de confirmación (`WACK`) cada 0,5 s mientras recibe audio.

| Color | En el emisor (PC 1) | En OBS (PC 2) |
|---|---|---|
| 🟢 Verde | Emparejado con OBS | Emparejado con *IP del emisor* |
| 🟡 Ámbar | Buscando el plugin (primeros 4 s) | Esperando al emisor |
| 🔴 Rojo | Sin confirmación durante más de 2 s | Conexión perdida / puerto UDP en uso |
| ⚪ Gris | Detenido o sin verificación | — |

- **Emisor:** luz junto a "Emparejamiento" y el **icono de la bandeja** cambian de color.
- **OBS:** dock **Estado VBAN** (menú *Docks → Estado VBAN*, si no aparece actívalo ahí) con un punto de color por fuente,
  y en las *Propiedades* de la fuente una línea de estado con botón *Actualizar estado*.
- Con receptores que no sean este plugin (VB-Audio Matrix, Voicemeeter…) desmarca **"Verificar emparejamiento"**: el audio funciona, pero no llegará confirmación.

## Si algo falla

- **La lista de drivers ASIO está vacía:** pulsa **Actualizar lista** y luego **Diagnóstico ASIO** (copia el informe al portapapeles).
  Si el driver de la consola aparece solo en "de 32 bits", instala `WifiAudio-Sender-x86-Setup` (versión de 32 bits del emisor).
  Si no aparece en ninguna lista: reinstala el driver de la consola, reinicia Windows y vuelve a probar con la consola encendida y conectada.

- **Sin audio en OBS:** comprueba IP de destino (la de la PC 2), nombre del stream, puerto y Firewall. Una IP fija en la PC 2 evita sorpresas.
- **Luz roja con audio funcionando:** el receptor no es este plugin, o el plugin es de una versión anterior (reinstálalo).
- **Cortes:** cable de red en ambas PC o más búfer en la fuente. En FLOW 8, sube el búfer ASIO de su panel de control.
- **"El driver solo ofrece N entradas":** el driver no expone ese par; cambia de fuente o revisa el modo USB de la consola.
- Logs del plugin: *Ayuda → Archivos de registro* en OBS (busca `obs-vban-audio`).

## Detalles técnicos

- VBAN audio PCM, 2 canales, 24 bits, 44,1 o 48 kHz, 128 muestras por paquete (≈ 2,7 ms), UDP.
- Confirmación de emparejamiento (extensión propia, 26 bytes): `"WACK"`, versión, banderas, nombre del stream (16), último contador de trama.
- El receptor entiende PCM 8/16/24/32 bits, float 32/64, y 1 o más canales (usa mono o los 2 primeros).
- Licencia: GPL-2.0 o posterior (el plugin parte de la plantilla oficial de OBS).
