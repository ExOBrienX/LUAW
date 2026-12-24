LUAW {VERSION} - Air traffic control and AI traffic for Microsoft Flight Simulator 2024
=======================================================================================

LUAW is a free, independent add-on that replaces the simulator's ATC with its own
rule-based controllers (Delivery, Ground, Tower, Departure, Center, Approach) and brings
airports to life with AI traffic built from the FSLTL and AIG models you already have.

This is a BETA. Please report bugs and ideas (see "Feedback" below).


REQUIREMENTS
------------
- Windows 10 or 11, 64-bit.
- Microsoft Flight Simulator 2024.
- For AI traffic: FSLTL and/or AIG aircraft models installed. LUAW only uses their
  models and liveries; their own traffic injectors must be turned OFF.
- Optional: a SimBrief account (to load your flight plan).
- Nothing else: .NET is included in the download.


INSTALL
-------
1. Unzip the whole folder anywhere (for example Documents\LUAW).
2. Open the "LUAW" folder and run LUAW.exe.
3. Windows may show "Windows protected your PC" because the app is not code-signed.
   Click "More info" and then "Run anyway".

LUAW does not modify the simulator. It only writes to the Community folder if you press
"Install" in Settings > LUAW inside the simulator (experimental): that adds "luaw-efb"
and/or "luaw-toolbar", and "Remove" takes them out.


SIMULATOR SETUP (once)
----------------------
- Turn off the simulator's own AI air traffic (airliners and general aviation), so it
  does not compete with LUAW's traffic.
- Turn off the FSLTL injector and any other traffic injector (for example AIG Traffic
  Controller).
- Set the simulator's ATC volume to 0, and do not let the simulator's copilot handle
  communications.
- Do not load an IFR flight plan in the simulator: the plan lives in LUAW.


FIRST FLIGHT
------------
1. Start the simulator and load your flight at a gate or parking spot.
2. Start LUAW. It connects by itself and loads the airport where you are.
3. Flight plan -> enter your SimBrief Pilot ID or username -> Load from SimBrief.
   (You can also enter a plan manually.)
4. Press "Start traffic" when you are ready.
5. Talk to ATC from the Communications panel or the radar card "What to say now":
   - Text: TAB, arrow keys and Enter.
   - Voice: local speech recognition (download it in Settings). To talk, hold a key or
     any controller button (joystick, HOTAS or gamepad): Settings -> Microphone ->
     "Key or button to talk" -> Choose...
   - Copilot: reads back and tunes for you.
6. The "ATC manual" page explains every phase with the phrases to use.

You can close LUAW and open it again with the simulator running: it removes its
aircraft when it closes and offers to resume your flight.

"Stop traffic" removes LUAW's aircraft without closing the app; your flight and ATC go on.


PHONE, EFB AND TOOLBAR (EXPERIMENTAL)
-------------------------------------
These screens are a companion to the LUAW window. They are experimental: they may fail,
look different or run slower than LUAW on the desktop, and are not tested in VR yet.
LUAW must be open on your PC.
- Phone or tablet: Settings -> Second screen -> enable it and scan the QR code. Both devices
  must be on the same network; if Windows asks, allow private networks. The link contains a
  key: do not share it.
- EFB app and toolbar window: Settings -> LUAW inside the simulator -> Install. They appear
  the next time the simulator starts. "Remove" takes them out.


OPTIONAL DOWNLOADS (Settings)
-----------------------------
- ATC voices (Piper, about 500 MB) and the Kokoro voice.
- Speech recognition for the microphone (Whisper, about 150 MB).
Everything runs on your CPU, without internet once installed.


YOUR DATA
---------
Settings, logs, flights and caches are stored in %LOCALAPPDATA%\LUAW.
Logs are in %LOCALAPPDATA%\LUAW\logs (Diagnostics -> Open data folder).


UNINSTALL
---------
Delete the LUAW folder you unzipped, and optionally %LOCALAPPDATA%\LUAW.


FEEDBACK
--------
Bugs, ideas and comments: https://tally.so/r/9NQeXE (no account needed; it asks for an
email only to reply to you).
Easiest from the app: Settings -> About LUAW -> Report a problem. It saves a zip with your
logs on the Desktop (without your Windows user name), opens its folder and opens the form
with your version and airport filled in: drag the zip onto the form.
Updates are published on flightsim.to (search "LUAW"). When a new version is out, LUAW tells
you when it starts (it checks the latest version on GitHub at most once a day; nothing is
downloaded or sent besides that request).
Source code (GPL-3.0): https://github.com/ExOBrienX/LUAW


SUPPORT
-------
LUAW is free and will stay free. If you enjoy it, you can support its development
with an optional donation: https://ko-fi.com/exo_brienx


LICENSE
-------
LUAW is free software under the GNU General Public License v3.0 (LICENSE.txt).
Copyright (c) 2026 ExOBrienX. Third-party components and data are listed in
THIRD-PARTY-NOTICES.txt; their license texts are in the "licenses" folder.

LUAW is not affiliated with or endorsed by Microsoft, Asobo Studio, VATSIM,
Navigraph (SimBrief), FSLTL or AIG. Microsoft Flight Simulator is a trademark of
Microsoft Corporation. Not for real-world aviation use.
