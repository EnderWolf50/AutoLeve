# AutoLeve Taiwan API 13 maintenance

## Lineage

AutoLeve has no upstream plugin. Its flow comes from the `AutoLeveQuests` module of Daily Routines (AtmoOmen), read from the AGPL-3.0 snapshot `hakyeong/DailyRoutines` at `a5e5231603252e74f73c9b483ba6a1474b1d8633` (2024-07-09), files `DailyRoutines/Modules/General/AutoLeveQuests.cs` and its preceding modules `DailyRoutines/Modules/UIOperation/AutoRequestItemSubmit.cs`, `AutoTalkSkip.cs` and `AutoQuestComplete.cs`. The official `Dalamud-DailyRoutines/DailyRoutines` repository now publishes no source, and the installed Daily Routines 1.9.3.3 ships the module with runtime-decrypted method bodies, so that snapshot is the only readable reference.

## Changes

Differences from the 2024 module, which ran inside Daily Routines on API 9/10:

- `AutoLeve/Plugin.cs`: a standalone plugin entry with the `/autoleve` command (`start`, `stop`, or no argument to toggle the window). It stops a run on a territory change.
- `AutoLeve/LeveRunner.cs`: the accept-and-deliver loop on ECommons' `NeoTaskManager`. The three preceding modules are folded in as `HandleDialogs`, active only during a run: Talk click, SelectYesno Yes, Request fill and hand-over (`ContextIconMenu` callback `0, 0, 1021003, 0, 0`, as in `AutoRequestItemSubmit`), JournalResult Complete, the SelectIconString leve choice, and the CraftLeveClient continue/end choice for leves with repeats.
- `AutoLeve/LeveRunner.cs`: leve allowances come from `QuestManager.NumLeveAllowances` instead of the signature `88 05 ?? ?? ?? ?? 0F B7 41 06`. Each round checks allowances, the 16-leve journal limit, and that the bags hold one full set of the hand-in item before going to the levemete. A leve already in the journal skips the levemete and goes straight to the client.
- `AutoLeve/LeveRunner.cs`: the `GameObjectRotate` hook (random player facing) and the `ExecuteCommand` 3 rewrite to `int.MinValue / 4` were dropped. Neither is needed for the accept-and-deliver flow.
- `AutoLeve/Configuration.cs`: the levemete, client and leve persist across restarts. NPCs are stored by `GameObjectId` with `BaseId` as the fallback lookup, instead of raw `GameObject*` pointers that the 2024 module cleared on every zone change.
- `AutoLeve/LeveRunner.cs`: coexists with plugins that answer the same dialogs. Each dialog handler waits until the dialog has been ready for 600 ms, so YesAlready or TextAdvance answer first and AutoLeve only fills in. The levemete steps also accept being moved past: the GuildLeve window or an accepted leve ends the talk and genre steps. If the GuildLeve window reopens more than 3 times while leaving, the run stops and names the menu auto-select rule as the likely cause.
- `AutoLeve/Configuration.cs`, `AutoLeve/MainWindow.cs`, `AutoLeve/LeveRunner.cs`: user settings for the run count (`MaxRuns`, 0 = until allowances or items run out) and the dialog settle time (`SettleMs`, default 300 ms). Retries are fixed: 500 ms for a click that did not take, 300 ms for an NPC interaction that started no event (1000 ms before 0.1.3.1). Each step keeps its own throttle and a new step goes at once: in 0.1.2.1 picking the hand-in item waited the full retry interval after opening the slot (`dalamud.log`, 20:19:49.366 open slot → 49.877 pick), and each Talk page waited it too; a Talk page is now told apart by its text. The levemete and client interactions also throttle separately: in 0.1.0.1 they shared one with fixed 2000/3000 ms intervals, which set the pace of each round (about 5 s per round).
- `AutoLeve/LeveRunner.cs`: the Talk window is clicked every frame while it is up, as TextAdvance's `Executors/ExecSkipTalk.cs` does. The first click on a page only finishes printing its text; on 2026-12-15 with the other plugins paused, waiting the 500 ms retry for the second click made a round 4.5 s (`dalamud.log` 21:04:41.077–45.583, four Talk pages at about 520 ms each).
- `AutoLeve/LeveRunner.cs`: from a 2026-12-15 run traced with the `[Run] State:` lines (`dalamud.log` 21:16:12–26; logged at Debug level from 0.1.3.1's release on). Accepting a leve no longer waits for it to reach the journal before closing the GuildLeve window, which took about 310 ms (25.101 accept → 25.413 accepted); a `ConfirmAccepted` step after leaving checks it arrived within 3 s. An NPC interaction is repeated after 300 ms instead of 1000 ms, since it only goes while no event runs: the first talk to the client right after the levemete's event ended started nothing (13.804 free → 13.826 interact) and held the round for the retry. Only an interaction that starts a talk counts toward the 3 client attempts.
- `AutoLeve/LeveRunner.cs`: picking 取消 on the levemete's menu after accepting skips the settle time, since no other plugin answers that step.
- `AutoLeve/LeveRunner.cs`: two guards from a 2026-11-27 run with the settle time at 0 ms. AutoLeve and TextAdvance then filled the Request window in the same frame, the window closed, and the client answered 「你怎麼了？做好的東西忘記拿了？我看你那沒有委託的物品啊……」 about 0.2 s after 「你拿來委託的物品了嗎？」; AutoLeve talked to the client again every second. Now the Request handler waits at least 1000 ms whatever the setting, and a round stops after 3 client talks that end without the hand-in.
- `AutoLeve/OtherPluginPause.cs`: a run always pauses the plugins that answer the same dialogs, and resumes them when it stops or the plugin unloads. YesAlready and TextAdvance get AutoLeve in their `StopRequests` shared sets; Daily Routines' `AutoTalkSkip`, `AutoRequestItemSubmit` and `AutoQuestComplete`, when enabled, are unloaded through its IPC `DailyRoutines.UnloadModule(moduleName, affectConfig: false, forceUnload: false)` and loaded back with `DailyRoutines.LoadModule(moduleName, affectConfig: false)`, so its saved settings stay unchanged (signatures and parameter names from the metadata of Daily Routines 1.9.3.3, type `DailyRoutines.IPC.DailyRoutinesIPC`). An opt-in pause of YesAlready and TextAdvance existed in 0.1.2.x and was removed in 0.1.3.0; it came back on 2026-12-15 because a 0.1.3.0 run with those plugins answering took 2.6–3.1 s a round (`dalamud.log` 20:49:48.985–54.675), the client's Request window to the hand-in alone 270–540 ms. When TextAdvance is not paused, the Request window's 1000 ms floor still applies only when TextAdvance reports through its IPC (`TextAdvance.IsEnabled`, `TextAdvance.GetEnableRequestFill`, `TextAdvance.GetEnableRequestHandin`, from `Services/IPCProvider.cs`) that it fills or hands over requests.
- `AutoLeve/MainWindow.cs`: the window opens at 560×520 the first time and can be resized down to 320×240. Settings are one row above Start (run count and the settle time, labelled 「動作等待」), and the leve list takes the height left after the measured bottom section instead of a fixed row count, which had left a blank band under the Start button.
- `AutoLeve/LeveRunner.cs`: hand-over waits 4 frames after the Request window is ready, as TextAdvance's `ExecRequestComplete` does, and with the other plugins paused only after AutoLeve filled every slot itself. On 2026-11-27, with YesAlready and TextAdvance paused and the settle time at 0 ms, every client talk ended in 「你怎麼了？做好的東西忘記拿了？」 about 0.5 s after 「你拿來委託的物品了嗎？」; the likely cause is a hand-over press on the window's first frame, not yet confirmed. Every action AutoLeve takes is now logged to `dalamud.log` as `[AutoLeve] [Run] ...`.
- `AutoLeve/LeveData.cs`: the leve list keeps the 2024 filter (issued in the current territory's `PlaceName`, `ClassJobCategory` 9–16 or 19) and adds the hand-in item, count and owned count from `CraftLeve`. The fieldcraft/tradecraft choice reads `Addon` 595/596, as in 2024.

Taiwan client data read from `D:\Games\FINAL FANTASY XIV TC\game\sqpack` (`ffxivgame.ver` 2026.11.05.0000.0000) with the Taiwan Dalamud `Lumina.dll`, language `TraditionalChinese`:

| Source | Row | Text |
|---|---|---|
| `Addon` | 581 | 取消 |
| `Addon` | 595 | 採集任務 |
| `Addon` | 596 | 製作任務 |
| `leve/CraftLeveClient` | 1 | 繼續交貨 |
| `leve/CraftLeveClient` | 2 | 結束任務 |
| `ClassJobCategory` | 9–16, 19 | 木工師…烹調師, 漁師 |

Every one of the 1240 named delivery leves has a `CraftLeve` row with a hand-in item; 294 have repeats. Territory 962 (舊薩雷安) lists 90 of them.

## Build and package

```bash
dotnet restore AutoLeve/AutoLeve.csproj "-p:DalamudLibPath=${DALAMUD_HOME}\\"
dotnet build AutoLeve/AutoLeve.csproj -c Release --no-restore "-p:DalamudLibPath=${DALAMUD_HOME}\\"
```

Last verified 2026-11-29 at `aa7ea8b26` through the home repo's `scripts/build_plugins.py`: `AutoLeve/bin/Release/AutoLeve/latest.zip` holds `DalamudApiLevel` 13, `AssemblyVersion` 0.1.3.0 (the DLL's). The published package, `.local/packages/AutoLeve/latest.zip` in the home repo, carries 0.1.3.1 in its manifest: the source version's last component times 100 plus `twPatch` 1 (the home repo's `AGENTS.md`, Registry). SHA-256 `91c74a898551f40a46e83345743322dd03543c9bb73e90d501301ef41105ac19`.

Published 2026-11-29 as release `api13-v0.1.3.1` on `EnderWolf50/AutoLeve` and listed in the home repo's `repo.json`; the earlier release `api13-v0.1.3.0` (2026-11-27) remains. A later release needs a higher version: raise `Version` in `AutoLeve/AutoLeve.csproj` (then set `twPatch` back to 1) or raise `twPatch` in the home repo's `plugins.json`.

## Runtime verification

Confirmed in game on 2026-11-27 with 0.1.0.0:

- The plugin loads on the Taiwan client (`dalamud.log`: `This is ECommons v3.0.0.18 (release build) and AutoLeve v0.1.0.0`).
- Interacting with the levemete works: the levemete's greeting appeared in chat right after the run started.
- With YesAlready's list rule "格里格 → 製作任務" enabled, the genre menu closed before AutoLeve saw it and the first step timed out after 30 s. 0.1.0.1 fixes this by accepting the GuildLeve window as progress. YesAlready's `Features/SelectString.cs` skips a rule that matched the same target last time, so returning to the menu after closing GuildLeve does not re-pick the genre.

- 0.1.0.1 completed rounds with YesAlready (menus, talk) and TextAdvance (request fill, hand-in, quest complete) installed. That confirms the leve accept event, the hand-over and the completion on the Taiwan client, with those plugins doing the dialog clicks.

- Confirmed in game on 2026-12-15 with 0.1.3.1 at `cf97a15`, settle time 0 ms: with YesAlready and TextAdvance paused by AutoLeve, its own Talk, Request fill, hand-over, SelectYesno and JournalResult handling completed 9 rounds in a row (`dalamud.log` 21:34:04–26), each leve reaching the journal after the levemete was left. A round took 2.35–2.40 s (median 2.40 s over 8 rounds), against 2.6–3.1 s with those plugins answering the dialogs on 0.1.3.0.

Pending:

- Daily Routines being paused and restored by AutoLeve: the profile that ran the checks below has no Daily Routines installed.
- `QuestManager.NumLeveAllowances` matches the in-game allowance count.
- The `AgentLeveQuest` event `(3, leveId)` accepts the selected leve from the GuildLeve window.
- The `ContextIconMenu` callback fills the Request slot, and the hand-over completes.
- The SelectIconString entry text contains the leve name when one client holds several leves.
- A leve with repeats shows the 繼續交貨 / 結束任務 menu and the choice follows the owned count.

## Rebase policy

There is no upstream to rebase onto. A later Daily Routines change can only be ported by hand, and only from source published under a compatible license.
