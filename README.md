<p align="center">
  <picture><img src="docs/readme/en/banner.svg" alt="LUAW: air traffic control and AI traffic for Microsoft Flight Simulator 2024" width="100%" /></picture>
</p>

<p align="center">
  <picture><img alt="MSFS 2024" src="https://img.shields.io/badge/MSFS-2024-4CC2FF?style=for-the-badge&labelColor=0E1826" /></picture>
  <picture><img alt="Status" src="https://img.shields.io/badge/status-beta-F5A524?style=for-the-badge&labelColor=0E1826" /></picture>
  <picture><img alt="License GPL-3.0" src="https://img.shields.io/badge/license-GPL--3.0-7BE3A6?style=for-the-badge&labelColor=0E1826" /></picture>
  <picture><img alt="ATC languages" src="https://img.shields.io/badge/ATC-English%20%C2%B7%20Spanish-E6EDF5?style=for-the-badge&labelColor=0E1826" /></picture>
</p>

<p align="center">
  <b>An air traffic controller and a living airport for MSFS 2024.</b><br/>
  Logic only: no new 3D models, no generative AI making decisions, and gentle on your FPS.
</p>

<p align="center">
  <a href="#what-it-does">What it does</a> ·
  <a href="#screenshots">Screenshots</a> ·
  <a href="#a-full-flight">A full flight</a> ·
  <a href="#install">Install</a> ·
  <a href="#status">Status</a> ·
  <a href="README.es.md">Español</a>
</p>

> [!NOTE]
> Free, independent project in **beta**. Not affiliated with or endorsed by Microsoft, Asobo, VATSIM, Navigraph
> (SimBrief), FSLTL or AIG.

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="what-it-does"></a>

## What it does

<table>
<tr>
<td width="50%" valign="top">

### ATC for the whole flight
Delivery, Ground, Tower, Departure, Center, Approach, and the destination Tower and Ground. ICAO phraseology in
**English or Spanish** (with FAA phraseology in the USA), built from rules and templates: nothing made up. It replaces
the simulator's ATC.

</td>
<td width="50%" valign="top">

### Three ways to talk
**Text** (TAB, arrow keys and Enter), **voice** with local speech recognition, or a **copilot** that reads back and
tunes for you. Push-to-talk works with a **keyboard key or any controller button**: joystick, HOTAS, throttle or a
gamepad (D-pad included), even with the simulator in front. ATC and other pilots' voices run on your CPU, with a radio
effect.

</td>
</tr>
<tr>
<td valign="top">

### Real traffic at any airport
Real flights by callsign, with VATSIM routes or simulator airways. Pushbacks, taxiing with crossings and one-way
taxiways, queues at the holding point, takeoffs, sequenced arrivals, holds, go-arounds and smooth runway exits. Runways
are chosen from the wind and the demand: one mixed runway when it is quiet, arrivals and departures split on
parallels when it is busy. It uses the **FSLTL** and **AIG** models you already have.

</td>
<td valign="top">

### A believable airport
Each airline parks at its own stands and terminal when the scenery says so (add-on sceneries included); cargo goes to
cargo aprons, wide-bodies to the big gates, and an A380 to the stands that fit it. Real liveries, aircraft types that
match the distance, and airlines that no longer fly are left out. Stands stay free for the next hour's arrivals.

</td>
</tr>
<tr>
<td valign="top">

### Your SimBrief plan
Briefing, SID, STAR and approach drawn like the FMS. When you load the plan, pick your departure runway among the ones
in use; ATC follows the chart: STAR restrictions, published speeds, "ILS Z … via transition", and vectors to final when
your route does not connect. You join the arrival sequence like any other flight.

</td>
<td valign="top">

### Radar and a live frequency
A radar with runways in use, routes, procedures, aircraft silhouettes and a card for every flight ("why this
aircraft" included). It can live in its own window, always on top. On frequency you hear controllers working the
other aircraft.

</td>
</tr>
<tr>
<td valign="top">

### Light on resources
The engine allocates no memory in its hot loop. Only nearby flights exist in the simulator (60 NM by default); the rest
keep flying virtually and **no aircraft vanishes in front of you**. Zero VRAM.

</td>
<td valign="top">

### Built to be tested
Interface in **English or Spanish**. LUAW tells you when a new version is out and what it brings, lists the traffic
models you are missing, and **Report a problem** packs your logs into a zip (without your Windows user name) and opens
the feedback form for you.

</td>
</tr>
<tr>
<td colspan="2" valign="top">

### On your phone, in the EFB and in the toolbar (experimental)
The radar, the radio, your plan and the pushback planner in your phone's browser (scan a QR code), in an app on the
simulator's tablet or in a window from the toolbar. These screens are **experimental**: they may fail or run slower than
LUAW on the desktop, which remains the recommended way to use it.

</td>
</tr>
</table>

<details>
<summary><b>Settings worth knowing</b></summary>

| Setting | What it does |
|---|---|
| Traffic level | **Average** (the airport as it is, recommended), **Low**, **Medium**, **High** or **Custom** (parked aircraft and % of the real schedule) |
| Loading radius | Flights within it are in the simulator (20 to 100 NM); the rest fly on virtually and come back as you approach |
| Key or button to talk | Press **Choose…** and then any key or controller button; it works with the simulator in front |
| Copilot | Reads back for you, makes the routine calls, or only steps in when you do not read back in time |
| Approach watch | Full (advisories and go-around), advisories only, or off: speed, path and stabilization on final |
| Simulator time (experimental) | Off by default: traffic follows your PC's real UTC time. On: it follows the simulator's clock and speeds up with the sim rate |

</details>

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="screenshots"></a>

## Screenshots

**In the simulator** (Newark, AI traffic with FSLTL and AIG models)

<p align="center">
  <img src="docs/readme/sim/night-overview.webp" alt="Newark at night with AI aircraft at every terminal" width="100%" />
  <br/><sub>Every terminal busy: parked aircraft by real airline, with stands kept free for arrivals.</sub>
</p>

<table>
<tr>
<td width="50%"><img src="docs/readme/sim/night-gates.webp" alt="AI aircraft at the gates at night" width="100%" /><br/><sub>Gates with real liveries.</sub></td>
<td width="50%"><img src="docs/readme/sim/day-apron.webp" alt="AI aircraft taxiing on the apron" width="100%" /><br/><sub>AI taxiing along the real taxiways.</sub></td>
</tr>
<tr>
<td><img src="docs/readme/sim/night-departure.webp" alt="AI aircraft at the holding point while another departure climbs out" width="100%" /><br/><sub>Waiting at the holding point while the previous departure climbs out.</sub></td>
<td><img src="docs/readme/sim/night-lineup.webp" alt="AI aircraft lined up on the runway at night" width="100%" /><br/><sub>Lined up and cleared: departures one after another, separated by Tower.</sub></td>
</tr>
<tr>
<td colspan="2"><img src="docs/readme/sim/cockpit-frequency.webp" alt="Cockpit with the LUAW radio panel showing an AI aircraft talking to Ground" width="100%" /><br/><sub>On frequency you hear the AI: here a United asks Newark Ground for pushback.</sub></td>
</tr>
</table>

**The app**

<p align="center">
  <img src="docs/readme/en/radar.png" alt="Radar with the ATC card and the radio panel" width="100%" />
  <br/><sub>Radar with the runways in use (green arrivals, blue departures), the "What to say now" card and the radio.</sub>
</p>

<p align="center">
  <img src="docs/readme/en/plan.png" alt="Flight plan: departure runway picker" width="100%" />
  <br/><sub>Flight plan: the departure runway, with a green dot on the runways in use, their role and the wind.</sub>
</p>

<p align="center">
  <img src="docs/readme/en/manual.png" alt="ATC manual with every phrase and its pronunciation" width="100%" />
  <br/><sub>ATC manual: what to say in each phase and what ATC answers, with how to say it and a button to hear it.</sub>
</p>

<sub>App screenshots generated without the simulator (test data).</sub>

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="a-full-flight"></a>

## A full flight

<p align="center">
  <picture><img src="docs/readme/en/flight.svg" alt="ATC units during the flight: Delivery, Ground, Tower, Departure, Center, Approach, Tower and Ground" width="100%" /></picture>
</p>

Every instruction waits for your readback, and ATC checks it: say a different number and it corrects you.

<p align="center">
  <picture><img src="docs/readme/en/comms.svg" alt="IFR clearance from Delivery and its readback" width="100%" /></picture>
</p>

<details>
<summary><b>What happens in each phase</b></summary>

| Phase | Who | What LUAW does |
|---|---|---|
| At the gate | Delivery | IFR clearance with runway, SID, initial level and squawk |
| Pushback and taxi | Ground | Pushback with ground crew, taxi along real taxiways, give way, holding point |
| Takeoff | Tower | Sequenced with the AI: "line up and wait", wake turbulence, takeoff clearance |
| Climb and cruise | Departure and Center | "Climb via SID", directs, handoffs by FIR |
| Descent | Center and Approach | Descent via the STAR and its restrictions, chart speeds, vectors when needed |
| Final | Tower | Watches speed, height and stabilization; otherwise go-around and re-sequencing |
| On the ground | Ground | Runway exit to your gate and taxi there; the flight is saved in "My flights" |

</details>

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="install"></a>

## Install

**You need**

- Windows 10/11 (64-bit) and **Microsoft Flight Simulator 2024**.
- For AI traffic: **FSLTL** and/or **AIG** aircraft models, with their own traffic injectors turned **off**.
- Optional: a **SimBrief** account. ATC voices and speech recognition download from Settings.

**Steps**

1. Download the latest `LUAW-…-win-x64.zip` from [Releases](https://github.com/ExOBrienX/LUAW/releases) or from
   [flightsim.to](https://flightsim.to/addon/119356/luaw-atc-and-ai-traffic-for-msfs-2024-beta).
2. Unzip it anywhere and run `LUAW\LUAW.exe` (.NET is included). The app is not code-signed, so Windows may ask:
   "More info" → "Run anyway".
3. In the simulator, once: turn off its AI air traffic, set its ATC volume to 0 and do not load an IFR plan there.
4. Start your flight at a gate, open LUAW, load your plan in **Flight plan → Load from SimBrief** and press
   **Start traffic**.

The `README.txt` in the download has the full guide. You can close LUAW and reopen it with the simulator running: it
removes its aircraft when it closes and offers to resume your flight. When a new version is out, LUAW tells you when it
starts (it checks the latest release on GitHub at most once a day); just unzip the new one: your settings are kept.

<details>
<summary><b>Build from source</b></summary>

Requires the **.NET 10 SDK** and the **MSFS 2024 SDK** (for SimConnect).

```bash
dotnet build
dotnet test
dotnet run --project src/SimATC.App
powershell -ExecutionPolicy Bypass -File tools/package.ps1   # release zip in artifacts/
```

| Folder | Contents |
|---|---|
| `src/SimATC.Core` | All traffic and ATC logic, without SimConnect or UI (fully testable without the simulator) |
| `src/SimATC.Sim` | SimConnect bridge |
| `src/SimATC.App` | User interface (Avalonia) |
| `src/SimATC.Voice`, `src/SimATC.KokoroHost` | Voices (Piper, Kokoro) and speech recognition (Whisper) |
| `tools/SimATC.Headless` | Traffic scenarios without MSFS (separation, deadlocks, performance) |
| `tests/` | xUnit tests and benchmarks |
| `data/` | Phraseology, world routes, airlines, translations |

</details>

<p align="center"><picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture></p>

<a name="status"></a>

## Status

**Beta (0.9.9).** Tested in long IFR flights in South America, Europe and the USA, and every change runs through traffic
scenarios without the simulator (separation, runway incursions, deadlocks). Known limits: pilots crossing runways are not
yet coordinated by Tower, there are no VFR or very short hops yet, and the simulator-time option is experimental.

<table>
<tr>
<td align="center"><h3>68 000</h3><sub>lines of C#</sub></td>
<td align="center"><h3>1000+</h3><sub>passing tests</sub></td>
<td align="center"><h3>626 000</h3><sub>real routes by callsign</sub></td>
<td align="center"><h3>&lt; 0.5 ms</h3><sub>per engine step (p50)</sub></td>
<td align="center"><h3>0 B</h3><sub>allocated in the hot loop</sub></td>
</tr>
</table>

Bug reports, ideas and comments are welcome in the **[feedback form](https://tally.so/r/9NQeXE)** (no account needed;
it asks for an email only to reply to you), or in [Issues](https://github.com/ExOBrienX/LUAW/issues). The easiest way is
from the app: **Settings → About LUAW → Report a problem** saves a zip with your logs on the Desktop (without your
Windows user name), opens its folder and opens the form with your version and airport filled in: drag the zip onto it.

## Support

LUAW is free and will stay free, with no paid features. If you enjoy it, you can support its development with an
optional donation on [Ko-fi](https://ko-fi.com/exo_brienx).

<a href="https://ko-fi.com/exo_brienx"><img alt="Support on Ko-fi" src="https://img.shields.io/badge/Ko--fi-Support%20LUAW-FF5E5B?style=for-the-badge&logo=kofi&logoColor=white&labelColor=0E1826" /></a>

## License and credits

LUAW is free software under the [GNU GPL v3.0](LICENSE). © 2026 ExOBrienX.

- Airports, runways, taxiways, gates, frequencies and procedures are read from the simulator itself.
- FIR boundaries: [VATSpy Data Project](https://github.com/vatsimnetwork/vatspy-data-project) (CC BY-SA 4.0).
  Routes by callsign: [vradarserver/standing-data](https://github.com/vradarserver/standing-data) (CC0). Airline
  telephony: Wikipedia (CC BY-SA 4.0) and OpenFlights (ODbL). Map: Natural Earth.
- Voices: Piper and Kokoro. Speech recognition: Whisper. UI: Avalonia.

Full list in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). No reverse engineering of other add-ons or of the
simulator: only official APIs and original code.

<p align="center">
  <picture><img src="docs/readme/divider.svg" alt="" width="100%" /></picture>
  <sub>Made in Chile · "Cleared for takeoff"</sub>
</p>
