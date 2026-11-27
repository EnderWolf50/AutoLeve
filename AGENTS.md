# AutoLeve Taiwan API 13 branch

`api13` holds AutoLeve, a standalone rewrite of the `AutoLeveQuests` module of Daily Routines for the Taiwan client (game 7.3) on Dalamud API 13, recorded in `docs/TW_API13_CHANGES.md`. Read that record before changing this branch.

## Invariants

- Match dialog options against text read from the client's own sheets (`Addon` 581/595/596, `leve/CraftLeveClient` 1/2) through `LeveData`, never against hard-coded strings, so the matcher follows whatever language the client runs.
- The dialog handlers in `LeveRunner.HandleDialogs` answer every `SelectYesno` with Yes; they run only while a run is active. Keep any new handler behind the same `running` gate.
- The project builds with the official `Dalamud.NET.Sdk` against `DALAMUD_HOME`; ECommons stays on an `-api13` package.
