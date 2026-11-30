# HostGuard

Host-only lobby moderation for Among Us (BepInEx 6 IL2CPP + Reactor). Only the host installs it; players without the mod can join as normal.

HostGuard only runs in lobbies you create. If you join someone else's lobby it stays inactive until you leave.

## What it does
- **Blocks the 0/0 task-win exploit**: reports/meetings sent while the game is still loading are dropped and the sender is kicked, and a crewmate task win can't be declared unless real tasks exist and are all done.
- **Host-only RPC detection**: a client sending RPCs only the host may send (SetName, SetColor, MurderPlayer, StartMeeting, SetRole, ...) is kicked.
- **Malformed, unknown and flooding RPCs** are dropped and the sender kicked.
- **Gameplay validation**: kills/vents/shapeshifts by roles that can't do them, fake task completions, forged reports, kill cooldown and distance (strikes only).
- **Bot detection**: instant chat after joining, advertising links, chat floods, bad names.
- **Moderation**: persistent ban list and whitelist (by friend code and PUID), lobby lock, auto-lock during the start countdown, detection log.

## Install
1. BepInEx 6 IL2CPP (be.793 tested) in the Among Us folder.
2. Copy `HostGuard.dll` and `Reactor.dll` into `BepInEx/plugins`.

Building with `dotnet build -c Release` does this automatically for `D:\SteamLibrary\steamapps\common\Among Us`; pass `-p:AmongUs="<path>"` for another install.

Tested against Among Us 2026.9.29 (Steam).

## Use
- **F3** opens the menu: players (kick/ban/whitelist), detections, bans, whitelist and per-check settings.
- **Chat commands** (host only, never sent to others): `/hg`, `/status`, `/kick <player>`, `/ban <player> [reason]`, `/unban <code or name>`, `/bans`, `/wl <player>`, `/unwl <player>`, `/lock`, `/unlock`.
- **Config**: `BepInEx/config/com.hostguard.amongus.cfg`. Every check can be set to `Off`, `LogOnly`, `Strike`, `Kick` or `Ban`. Automatic bans only last for the current lobby; only bans you issue yourself (`/ban` or the menu) are saved to `bans.json`.
- **Data**: `BepInEx/config/HostGuard/` holds `bans.json`, `whitelist.json` and `detections.log`.

## Limits
Among Us doesn't tell the host who sent an RPC, so HostGuard attributes each RPC to the owner of the player object it targets. A cheater could aim an RPC at someone else's player to frame them, which is why automatic punishments default to kicks and automatic bans are never saved. RPCs aimed at the host's own player or at host-owned objects are blocked but nobody is punished. The host can also only stop *itself* from acting on a bad RPC; other players still receive it, which is why fast kicking matters.

## Disclaimer
This mod is not affiliated with Among Us or Innersloth LLC, and the content contained therein is not endorsed or otherwise sponsored by Innersloth LLC. Portions of the materials contained herein are property of Innersloth LLC. © Innersloth LLC.

Reactor (`lib/Reactor.dll`) is by NuclearPowered, licensed LGPL-3.0-or-later.
