# HostGuard

Host-only lobby moderation for Among Us (BepInEx 6 IL2CPP). Only the host installs it; players without the mod can join as normal.

HostGuard only runs in lobbies you create. If you join someone else's lobby it stays inactive until you leave.

## What it does
- **Blocks the 0/0 task-win exploit**: reports/meetings sent while the game is still loading are dropped and the sender is kicked, and a crewmate task win can't be declared unless real tasks exist and are all done.
- **Host-only RPC detection**: a client sending RPCs only the host may send (SetName, SetColor, SetRole, StartMeeting, meeting results, ...) is kicked. Ability results that official servers relay (kills, shapeshifts, ...) are checked against the sender's role instead.
- **Malformed, unknown and flooding RPCs** are dropped and the sender kicked.
- **Gameplay validation**: kills/vents/shapeshifts by roles that can't do them, fake task completions, forged reports, kill cooldown and distance (strikes only).
- **Bot detection**: instant chat after joining, advertising links, chat floods, bad names.
- **Moderation**: persistent ban list and whitelist (by friend code and PUID), lobby lock, auto-lock during the start countdown, detection log.
- **Lobby extras** (off by default): post a HostGuard message in chat when the lobby is nearly full, and auto-start the game (10-second warning, restarts the countdown when someone joins or leaves, `/cancel` to stop).

## Install
**Easy way:** download `install.bat` from the [latest release](https://github.com/aidmet/HostGuard/releases/latest) and run it. It:
1. finds your Steam Among Us folder (or asks you for it),
2. shows exactly what it will do and asks before changing anything,
3. installs BepInEx 6.0.0-be.793 if you don't have it, and
4. downloads `HostGuard.dll` into `BepInEx/plugins`, and offers to remove `Reactor.dll` left by older versions.

The first launch after installing BepInEx takes a few minutes while it sets itself up.

**Manual:** install [BepInEx 6 IL2CPP](https://builds.bepinex.dev/projects/bepinex_be) (be.793 tested) into the Among Us folder, then copy `HostGuard.dll` from the latest release into `BepInEx/plugins`.

**Building from source:** `dotnet build -c Release` builds and copies the DLLs into `D:\SteamLibrary\steamapps\common\Among Us`; pass `-p:AmongUs="<path>"` for another install. Run the game with BepInEx once first so it generates the interop assemblies the project references.

**Uninstall:** delete `HostGuard.dll` from `BepInEx/plugins`. To turn off all mods, rename or delete `winhttp.dll` in the Among Us folder.

Tested against Among Us 2026.9.29 and 2026.12.1 (Steam).

**Upgrading from 0.1.0:** delete `Reactor.dll` from `BepInEx/plugins` (or run the new `install.bat`, which offers to). HostGuard no longer uses Reactor: Reactor adds its own data to the join message, which gets you kicked or banned for "Hacking" when you join other people's lobbies.

## Use
- **F3** opens the menu: players (kick/ban/whitelist), detections, bans, whitelist and per-check settings.
- **Chat commands** (host only, never sent to others): `/hg`, `/status`, `/kick <player>`, `/ban <player> [reason]`, `/unban <code or name>`, `/bans`, `/wl <player>`, `/unwl <player>`, `/lock`, `/unlock`, `/cancel`. Names with spaces work; `#5` means player id 5.
- **Config**: `BepInEx/config/com.hostguard.amongus.cfg`. Every check can be set to `Off`, `LogOnly`, `Strike`, `Kick` or `Ban`. Automatic bans only last for the current lobby; only bans you issue yourself (`/ban` or the menu) are saved to `bans.json`.
- **Data**: `BepInEx/config/HostGuard/` holds `bans.json`, `whitelist.json` and `detections.log`.

## Limits
Among Us doesn't tell the host who sent an RPC, so HostGuard attributes each RPC to the owner of the player object it targets. A cheater could aim an RPC at someone else's player to frame them, which is why automatic punishments default to kicks and automatic bans are never saved. RPCs aimed at the host's own player or at host-owned objects are blocked but nobody is punished. The host can also only stop *itself* from acting on a bad RPC; other players still receive it, which is why fast kicking matters.

## Disclaimer
This mod is not affiliated with Among Us or Innersloth LLC, and the content contained therein is not endorsed or otherwise sponsored by Innersloth LLC. Portions of the materials contained herein are property of Innersloth LLC. © Innersloth LLC.
