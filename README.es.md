<p align="center">
  <picture><img src="docs/readme/banner.svg" alt="LUAW: control aéreo y tráfico IA para Microsoft Flight Simulator 2024" width="100%" /></picture>
</p>

<p align="center">
  <picture><img alt="MSFS 2024" src="https://img.shields.io/badge/MSFS-2024-4CC2FF?style=for-the-badge&labelColor=0E1826" /></picture>
  <picture><img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-7BE3A6?style=for-the-badge&labelColor=0E1826" /></picture>
  <picture><img alt="Avalonia" src="https://img.shields.io/badge/UI-Avalonia-8B7CF6?style=for-the-badge&labelColor=0E1826" /></picture>
  <picture><img alt="Estado" src="https://img.shields.io/badge/estado-beta-F5A524?style=for-the-badge&labelColor=0E1826" /></picture>
  <picture><img alt="Licencia GPL-3.0" src="https://img.shields.io/badge/licencia-GPL--3.0-7BE3A6?style=for-the-badge&labelColor=0E1826" /></picture>
  <picture><img alt="Idiomas del ATC" src="https://img.shields.io/badge/ATC-espa%C3%B1ol%20%C2%B7%20ingl%C3%A9s-E6EDF5?style=for-the-badge&labelColor=0E1826" /></picture>
</p>

<p align="center">
  <b>Un controlador aéreo y un aeropuerto con vida para MSFS 2024.</b><br/>
  Solo lógica: sin modelos 3D nuevos, sin IA generativa decidiendo y cuidando los FPS.
</p>

<p align="center">
  <a href="#que-hace">Qué hace</a> ·
  <a href="#asi-se-ve">Así se ve</a> ·
  <a href="#un-vuelo-completo">Un vuelo completo</a> ·
  <a href="#en-numeros">En números</a> ·
  <a href="#empezar">Empezar</a> ·
  <a href="#estado">Estado</a> ·
  <a href="README.md">English</a>
</p>

> [!NOTE]
> Proyecto libre e independiente, en **beta**. No está afiliado a Microsoft, Asobo, VATSIM, Navigraph (SimBrief),
> FSLTL ni AIG, ni cuenta con su respaldo.

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="que-hace"></a>

## Qué hace

<table>
<tr>
<td width="50%" valign="top">

### ATC de todo el vuelo
Delivery, Ground, Torre, Salida, Centro, Aproximación y la Torre y el Ground del destino. Fraseología OACI en
**español o inglés** (y capa FAA en EE. UU.), basada en reglas y plantillas: nada inventado. Reemplaza el ATC nativo.

</td>
<td width="50%" valign="top">

### Tres formas de hablar
**Texto** (TAB, flechas y Enter), **voz** con reconocimiento local, o un **copiloto** que colaciona y sintoniza por ti.
Para hablar sirve una **tecla o cualquier botón de un mando**: joystick, HOTAS, palanca de gases o mando de consola
(cruceta incluida), aunque el simulador esté en primer plano. Las voces del ATC y de los otros pilotos corren en la CPU,
con efecto de radio.

</td>
</tr>
<tr>
<td valign="top">

### Tráfico real en cualquier aeropuerto
Vuelos reales por indicativo, con rutas de VATSIM o por aerovías del simulador. Pushbacks, rodajes con cruces y
sentidos, colas en el punto de espera, despegues, llegadas secuenciadas, esperas, motor y al aire y salidas de pista
suaves. Las pistas salen del viento y de la demanda: una sola mixta con poco tráfico, llegadas y salidas separadas en
paralelas cuando hay mucho. Usa los modelos de **FSLTL** y **AIG** que ya tengas.

</td>
<td valign="top">

### Un aeropuerto creíble
Cada aerolínea se estaciona en sus puestos y su terminal cuando el escenario lo indica (también escenarios de la
comunidad); la carga va a las plataformas de carga, los fuselajes anchos a las puertas grandes y un A380 a los puestos
donde cabe. Libreas reales, tipos de avión según la distancia y sin aerolíneas que ya no vuelan. Siempre quedan puestos
libres para las llegadas de la próxima hora.

</td>
</tr>
<tr>
<td valign="top">

### Plan desde SimBrief
Briefing, SID, STAR y aproximación dibujadas como en el FMS. Al cargar el plan eliges la pista de salida entre las que
están en uso; el ATC sigue la carta: restricciones de la STAR, velocidad publicada, «ILS Zulu … via SNOOK», vectores a
la final. Entras a la secuencia de llegadas como un vuelo más.

</td>
<td valign="top">

### Radar y frecuencia viva
Radar en la app y en la **EFB** del avión, con las pistas en uso, rutas, procedimientos, siluetas y la ficha de cada
vuelo («por qué este avión» incluido). Puede ir en su propia ventana, siempre encima. En la frecuencia escuchas a los
controladores hablar con los demás aviones.

</td>
</tr>
<tr>
<td valign="top">

### Bajo consumo
El motor no asigna memoria en su ciclo caliente. Solo los vuelos cercanos están en el simulador (60 NM por defecto); el
resto sigue volando virtual y **ningún avión desaparece a la vista**. Cero VRAM.

</td>
<td valign="top">

### Hecho para probarse
Interfaz en **español o inglés**. LUAW avisa cuando hay una versión nueva y qué trae, te dice qué modelos de tráfico te
faltan, y **Reportar un problema** junta tus logs en un zip (sin tu usuario de Windows) y abre el formulario por ti.

</td>
</tr>
<tr>
<td colspan="2" valign="top">

### En el móvil, en la EFB y en la barra (experimental)
El radar, la radio, el plan y el pushback en el navegador del móvil (se escanea un QR), en una app de la tablet del
simulador o en una ventana de la barra. Son pantallas **experimentales**: pueden fallar o ir más lentas que LUAW en el
escritorio, que sigue siendo la forma recomendada de usarlo.

</td>
</tr>
</table>

<details>
<summary><b>Ajustes que conviene conocer</b></summary>

| Ajuste | Qué hace |
|---|---|
| Nivel de tráfico | **Promedio** (el aeropuerto como es, recomendado), **Bajo**, **Medio**, **Alto** o **Personalizado** (estacionados y % del horario real) |
| Radio de carga | Los vuelos dentro de él están en el simulador (20 a 100 NM); los demás siguen volando virtuales y vuelven al acercarte |
| Tecla o botón para hablar | **Elegir…** y luego cualquier tecla o botón de un mando; funciona con el simulador en primer plano |
| Copiloto | Colaciona por ti, hace los llamados de rutina, o solo responde cuando no colacionas a tiempo |
| Vigilancia de la aproximación | Completa (avisos y motor y al aire), solo avisos o apagada: velocidad, senda y estabilización en final |
| Hora del simulador (experimental) | Apagada por defecto: el tráfico sigue la hora UTC real de tu PC. Encendida: sigue el reloj del simulador y se acelera con el simrate |

</details>

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="asi-se-ve"></a>

## Así se ve

**En el simulador** (Newark, tráfico IA con modelos de FSLTL y AIG)

<p align="center">
  <img src="docs/readme/sim/night-overview.webp" alt="Newark de noche con aviones IA en todas las terminales" width="100%" />
  <br/><sub>Todas las terminales ocupadas: estacionados por aerolínea real, con puestos libres para las llegadas.</sub>
</p>

<table>
<tr>
<td width="50%"><img src="docs/readme/sim/night-gates.webp" alt="Aviones IA en las puertas de noche" width="100%" /><br/><sub>Puertas con liveries reales.</sub></td>
<td width="50%"><img src="docs/readme/sim/day-apron.webp" alt="Avión IA rodando en la plataforma" width="100%" /><br/><sub>Los IA ruedan por las calles reales.</sub></td>
</tr>
<tr>
<td><img src="docs/readme/sim/night-departure.webp" alt="Avión IA en el punto de espera mientras otro despega" width="100%" /><br/><sub>En el punto de espera mientras despega el anterior.</sub></td>
<td><img src="docs/readme/sim/night-lineup.webp" alt="Avión IA alineado en la pista de noche" width="100%" /><br/><sub>Alineado y autorizado: salidas una tras otra, separadas por la Torre.</sub></td>
</tr>
<tr>
<td colspan="2"><img src="docs/readme/sim/cockpit-frequency.webp" alt="Cabina con el panel de radio de LUAW: un IA habla con Ground" width="100%" /><br/><sub>En la frecuencia escuchas a los IA: aquí un United pide pushback a Newark Ground.</sub></td>
</tr>
</table>

**La app**

<p align="center">
  <img src="docs/readme/radar.png" alt="Radar con la tarjeta del ATC y el panel de comunicaciones" width="100%" />
  <br/><sub>Radar con las pistas en uso (verde llegadas, azul salidas), la tarjeta «Qué decir ahora» y la radio.</sub>
</p>

<p align="center">
  <img src="docs/readme/plan.png" alt="Plan de vuelo: selector de pista con las que están en uso" width="100%" />
  <br/><sub>Plan de vuelo: la pista de salida con el punto verde en las que están en uso, su rol y el viento.</sub>
</p>

<sub>Capturas generadas sin el simulador con <code>tools/SimATC.UiShots</code> (datos de prueba de SCEL).</sub>

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="un-vuelo-completo"></a>

## Un vuelo completo

<p align="center">
  <picture><img src="docs/readme/flight.svg" alt="Dependencias del vuelo: Delivery, Ground, Torre, Salida, Centro, Aproximación, Torre y Ground" width="100%" /></picture>
</p>

Cada instrucción espera su colación, y el ATC la revisa: si dices otro número, te corrige.

<p align="center">
  <picture><img src="docs/readme/comms.svg" alt="Autorización IFR con Santiago Delivery y su colación" width="100%" /></picture>
</p>

<details>
<summary><b>Qué pasa en cada fase</b></summary>

| Fase | Quién | Qué hace LUAW |
|---|---|---|
| En el puesto | Delivery | Autorización IFR con pista, SID, nivel inicial y squawk |
| Pushback y rodaje | Ground | Pushback con personal de tierra, rodaje por calles reales, ceder el paso, punto de espera |
| Despegue | Torre | Te secuencia con los IA: «line up and wait», estela, autorización |
| Ascenso y crucero | Salida y Centro | «Climb via SID», directos, traspasos por FIR |
| Descenso | Centro y Aproximación | Descenso por la STAR con sus restricciones, velocidad de la carta, vectores si hace falta |
| Final | Torre | Vigila velocidad, altura y estabilización; si no, motor y al aire con reintegro |
| En tierra | Ground | Salida de pista hacia tu puesto y rodaje hasta él; el vuelo queda en «Mis vuelos» |

</details>

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="en-numeros"></a>

## En números

<table>
<tr>
<td align="center"><h3>65 000</h3><sub>líneas de C#</sub></td>
<td align="center"><h3>950+</h3><sub>tests en verde</sub></td>
<td align="center"><h3>626 000</h3><sub>rutas reales por indicativo</sub></td>
<td align="center"><h3>&lt; 0,5 ms</h3><sub>por paso del motor (p50)</sub></td>
<td align="center"><h3>0 B</h3><sub>asignados en el ciclo caliente</sub></td>
</tr>
</table>

```mermaid
flowchart LR
    MSFS[("MSFS 2024")] <-- SimConnect --> Sim["SimATC.Sim<br/>puente"]
    Sim <--> Core["SimATC.Core<br/>tráfico · ATC · rodaje · plan"]
    Core <--> App["SimATC.App<br/>radar · radio · plan (Avalonia)"]
    Core --> Voice["SimATC.Voice<br/>Piper · Whisper (CPU)"]
    App --> EFB["Radar en la EFB"]
    Headless["Headless<br/>escenarios sin simulador"] --> Core
    Tests["xUnit · benchmarks"] --> Core

    classDef core fill:#0F2233,stroke:#4CC2FF,color:#E6EDF5
    classDef edge fill:#0E1826,stroke:#1E2A3A,color:#C9D4E2
    class Core core
    class MSFS,Sim,App,Voice,EFB,Headless,Tests edge
```

Toda la lógica vive en `SimATC.Core`, que no conoce SimConnect ni la interfaz: se prueba entera sin el simulador. El
**Headless** corre aeropuertos completos acelerados y mide separaciones, bloqueos y tiempo por paso.

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="empezar"></a>

## Empezar

**Necesitas**

- Windows 10/11 (64 bits) y **Microsoft Flight Simulator 2024**.
- Para el tráfico: modelos de **FSLTL** y/o **AIG**, con sus inyectores **apagados**.
- Opcional: usuario de **SimBrief**; voz **Piper** y reconocimiento **Whisper**, que se instalan desde Configuración.

**Pasos**

1. Descarga el último `LUAW-…-win-x64.zip` de [Releases](https://github.com/ExOBrienX/LUAW/releases) o de
   [flightsim.to](https://flightsim.to/addon/119356/luaw-atc-and-ai-traffic-for-msfs-2024-beta).
2. Descomprímelo donde quieras y abre `LUAW\LUAW.exe` (trae .NET incluido). No está firmado, así que Windows puede
   preguntar: «Más información» → «Ejecutar de todas formas».
3. En el simulador, una vez: tráfico IA nativo apagado, volumen del ATC nativo en 0 y sin plan IFR cargado ahí.
4. Empieza el vuelo en un puesto, abre LUAW, carga el plan en **Plan de vuelo → Cargar de SimBrief** y pulsa
   **Iniciar tráfico**.

**Desde el código** (necesitas el **.NET 10 SDK** y el **SDK de MSFS 2024** para SimConnect):

```bash
dotnet build
dotnet test
dotnet run --project src/SimATC.App
powershell -ExecutionPolicy Bypass -File tools/package.ps1   # zip de la versión en artifacts/
```

Cuando sale una versión nueva, LUAW te avisa al abrir (consulta la última versión en GitHub como mucho una vez al día);
basta descomprimir la nueva: tu configuración se mantiene.

Abre MSFS primero. La app se conecta sola, detecta el aeropuerto donde estás y arranca con **Iniciar tráfico**. Puedes
cerrarla y volver a abrirla con el simulador abierto: limpia sus aviones al salir y ofrece retomar el vuelo.

<details>
<summary><b>Herramientas de desarrollo</b></summary>

```bash
dotnet run --project tools/SimATC.Probe -- --route SCIE SCEL 20                        # arma y muestra una ruta
dotnet run --project tools/SimATC.Probe -- --arrival EGLL 27R "FSLTL"                  # una sola llegada, de la final al puesto
dotnet run --project tools/SimATC.Probe -- --joystick                                   # los botones de tus mandos, en vivo
dotnet run --project tools/SimATC.Headless -- --scenario scel-busy-morning --speed 20  # tráfico sin el simulador
dotnet run --project tools/SimATC.UiShots -- ui-shots 1500 900 5                       # capturas de la interfaz
python tools/headless-batch.py --top 40                                                # lote en muchos aeropuertos
dotnet run -c Release --project tests/SimATC.Benchmarks
```

</details>

<details>
<summary><b>Estructura del repositorio</b></summary>

| Carpeta | Qué contiene |
|---|---|
| `src/SimATC.Core` | Toda la lógica de tráfico y ATC, sin SimConnect ni interfaz |
| `src/SimATC.Sim` | Puente con SimConnect |
| `src/SimATC.App` | Interfaz (Avalonia): radar, comunicaciones, plan, tráfico, configuración |
| `src/SimATC.Voice` | Voz (Piper), micrófono y reconocimiento (Whisper) |
| `src/SimATC.KokoroHost` | Voz Kokoro opcional, en un proceso aparte |
| `tools/SimATC.Headless` | Escenarios de tráfico sin MSFS (separación, bloqueos, rendimiento) |
| `tools/SimATC.Probe` | Consola de diagnóstico contra el simulador |
| `tools/SimATC.UiShots` | Capturas de la interfaz sin simulador |
| `tools/SimATC.EfbRadar` | App de la EFB (TypeScript) |
| `tests/` | Tests (xUnit) y benchmarks |
| `data/` | Fraseología, rutas del mundo, aerolíneas, flota, datos ATC de AIP |

</details>

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="estado"></a>

## Estado

**Beta (0.9.9).** Probado en vuelos IFR largos en Sudamérica, Europa y Estados Unidos, y cada cambio pasa por
escenarios de tráfico sin el simulador (separación, incursiones en pista, bloqueos). Límites conocidos: la Torre todavía
no coordina los cruces de pista del piloto, todavía no hay vuelos VFR ni saltos muy cortos, y la opción de hora del
simulador es experimental.

## Comentarios y bugs

Bugs, ideas y comentarios en el **[formulario](https://tally.so/r/9NQeXE)** (sin cuenta; pide un correo solo para
responderte). Lo más fácil es desde la app: **Configuración → Acerca de LUAW → Reportar un problema** guarda un zip con tus
logs en el escritorio (sin tu nombre de usuario de Windows), abre su carpeta y abre el formulario con tu versión y aeropuerto
ya escritos: arrastra el zip ahí.

## Apoyar el proyecto

LUAW es gratis y lo seguirá siendo, sin funciones de pago. Si te gusta, puedes apoyar su desarrollo con una donación
voluntaria en [Ko-fi](https://ko-fi.com/exo_brienx).

<a href="https://ko-fi.com/exo_brienx"><img alt="Apoyar en Ko-fi" src="https://img.shields.io/badge/Ko--fi-Apoyar%20LUAW-FF5E5B?style=for-the-badge&logo=kofi&logoColor=white&labelColor=0E1826" /></a>

## Datos y terceros

- Aeropuertos, pistas, calles, puestos, frecuencias y procedimientos: leídos del propio simulador (API de facilities).
- Rutas por indicativo: [vradarserver/standing-data](https://github.com/vradarserver/standing-data) (CC0).
- Rutas de pilotos y Centros: datos públicos de VATSIM y VATSpy. METAR: aviationweather.gov.
- Voces Piper con licencia que permite uso comercial; reconocimiento con Whisper (MIT).

No hay ingeniería inversa de otros addons ni del simulador: solo APIs oficiales y código propio.

LUAW es software libre con licencia [GNU GPL v3.0](LICENSE), © 2026 ExOBrienX. La lista completa de terceros está en
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

<p align="center">
  <picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture>
  <sub>Hecho en Chile · «Cleared for takeoff»</sub>
</p>
