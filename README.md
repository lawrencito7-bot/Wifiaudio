# WiFi Audio – XR18 → VBAN → OBS

Envía la mezcla principal (Main LR) de una **Behringer XR18** desde la **PC 1** hasta **OBS** en la **PC 2**
por la red local, usando el protocolo público **VBAN**. No necesita VB-Audio Matrix ni Voicemeeter.

```
XR18 ──USB──► PC 1: WiFi Audio Sender ──VBAN (UDP 6980)──► PC 2: OBS + plugin "VBAN Audio Input"
```

## Contenido

| Carpeta | Qué es |
|---|---|
| `sender/` | App de Windows (C# / .NET 8) para la PC 1: captura 2 canales del driver ASIO de la XR18 y los envía por VBAN. |
| `obs-plugin/` | Plugin nativo de OBS (C++, basado en la plantilla oficial) para la PC 2: fuente **"Entrada de audio VBAN"**. |
| `installer/` | Scripts de Inno Setup que generan los dos instaladores. |
| `.github/workflows/build.yml` | Compila todo en GitHub y genera los instaladores. |

## Obtener los instaladores

1. Sube este contenido a tu repositorio (rama `main`).
2. Entra en la pestaña **Actions** → ejecución **build** → sección **Artifacts**.
3. Descarga `WifiAudio-Sender-Setup` (PC 1) y `WifiAudio-OBS-Plugin` (PC 2).
4. Para publicarlos como *Release*: crea una etiqueta, por ejemplo `git tag v0.1.0 && git push origin v0.1.0`.

## Configuración de la XR18 (una sola vez, en X AIR Edit)

En **In/Out → USB Sends** asigna **USB 17 = Main L** y **USB 18 = Main R**.
(Si prefieres otra mezcla, usa un bus estéreo y asígnalo a esos canales.) Usa 48 kHz.

## PC 1 – WiFi Audio Sender

1. Cierra cualquier otra app que use el driver ASIO de la XR18 (VB-Audio Matrix, DAW, etc.): el driver solo admite una.
2. Instala y abre **WiFi Audio Sender**.
3. Elige el **driver ASIO** de la XR18, **primer canal = 17**, la **IP de la PC 2**, nombre del stream `XR18LR`, puerto `6980`, 48000 Hz.
4. Pulsa **Iniciar transmisión**. Los medidores deben moverse. Marca *Iniciar con Windows* y *Transmitir automáticamente* si quieres que arranque solo.

Si el driver deja de entregar audio (consola apagada, USB desconectado), la app reintenta cada 5 s.

## PC 2 – Plugin para OBS

1. Cierra OBS e instala **WifiAudio-OBS-Plugin-Setup** (detecta la carpeta de OBS y abre el puerto UDP 6980 en el Firewall).
   Alternativa manual: copia el contenido del zip (`bin/64bit` → `obs-plugins/64bit`, `data` → `data/obs-plugins/obs-vban-audio`).
2. En OBS: **Fuentes → + → Entrada de audio VBAN**. Deja el nombre `XR18LR` y el puerto `6980`.
3. El audio aparece en el mezclador de OBS. Si se adelanta o atrasa respecto al video, usa *Propiedades de audio avanzadas → Desfase de sincronización*.

Opciones de la fuente: nombre del stream (vacío = acepta cualquiera), puerto UDP y **búfer anti-cortes** (40 ms por defecto; súbelo si hay cortes en WiFi).

## Si algo falla

- **Sin audio en OBS:** comprueba que la IP de destino sea la de la PC 2, que el nombre del stream coincida y que el puerto no esté bloqueado. Una IP fija en la PC 2 evita sorpresas.
- **Cortes:** usa cable de red en ambas PC o sube el búfer de la fuente.
- **"El driver solo ofrece N entradas":** el driver no expone los canales 17/18; revisa el modo de la XR18 / el driver USB.
- Logs del plugin: *Ayuda → Archivos de registro* en OBS (busca `obs-vban-audio`).

## Detalles técnicos

- VBAN audio PCM, 2 canales, 24 bits, 44,1 o 48 kHz, 128 muestras por paquete (≈ 2,7 ms), UDP.
- El receptor entiende PCM 8/16/24/32 bits, float 32/64 y 1 o más canales (usa mono o los 2 primeros).
- Licencia: GPL-2.0 o posterior (el plugin parte de la plantilla oficial de OBS).
