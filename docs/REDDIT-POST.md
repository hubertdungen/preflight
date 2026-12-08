# [Open-source tool] Preflight: triple screens, HOTAS, head tracking and wheels, ready before every game

Hi everyone,

I play on three mixed-resolution monitors (a 1440p centre and two 1080p sides)
with a HOTAS, a wheel and OpenTrack. Every game needed its own ritual: switch
the side monitors to their DSR mode, edit a config file, start OpenTrack, drag
the window, unplug the stick that confuses the game, and put it all back
afterwards.

So I built **Preflight**, a free, open-source launcher for Windows that does
that ritual for you. Pick a game, press Play, and everything goes back the way
it was when you quit.

Download: https://github.com/hubertdungen/preflight/releases

Source and documentation: https://github.com/hubertdungen/preflight

## What it does

- one 7680×1440 window over three monitors without NVIDIA Surround, even with
  1080p sides (DSR/DLDSR); the sides only switch mode while you play;
- starts OpenTrack with the right profile for each game;
- detects wheels, pedals, shifters, HOTAS, FarmStick, button boxes and gamepads
  as soon as you plug them in, and tells you whether the game supports them,
  whether Preflight makes them work, or whether Steam Input is the better
  choice;
- per-brand wheel steps (MOZA, Logitech, Thrustmaster, Fanatec…) and a save /
  restore for wheel setups and bindings;
- a **known issues** list for every game, with links to the Steam and forum
  threads, and a clear verdict: Preflight fixes it, fixes part of it, a few
  steps fix it, or there's no fix yet;
- backs up every file it changes and restores it, even after a crash.

## Games

War Thunder, X4: Foundations, Star Citizen, Shadows of Doubt, SpaceBourne 2,
Elite Dangerous, SnowRunner, RoadCraft, Arma 3, Euro Truck Simulator 2,
American Truck Simulator, DCS World, and Microsoft Flight Simulator 2020 / 2024.
Other Steam games can be added by hand.

ETS2, ATS, DCS and MSFS are not tested in a real game yet (they're not
installed on my PC).
Reports from people who do are very welcome.

## What it deliberately does not do

No DLL injection into online games, no memory access, no anti-cheat bypass.
Preflight uses the games' normal config files and the standard Windows window
APIs. No independent tool can promise what an anti-cheat decides, so please
read the source before using it with online games.

Built with Claude Code as a development assistant. Feedback, logs (the ⋯ menu
opens today's log) and new known issues are welcome.

<!--
Attach preflight-tour.mp4 from the latest release as the post video.
Suggested subreddits: r/ultrawidemasterrace (triple screens), r/hotas,
r/simracing (wheels), r/trucksim (ETS2/ATS), r/snowrunner, r/hoggit (DCS),
r/flightsim (MSFS). Check each subreddit's self-promotion rules first.
-->
