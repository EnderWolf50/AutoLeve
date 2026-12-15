using System;
using System.Collections.Generic;
using Dalamud.Plugin.Ipc.Exceptions;
using ECommons.DalamudServices;

namespace AutoLeve;

/// <summary>
/// Pauses the plugins that answer the same dialogs for the length of a run, so AutoLeve answers each one itself as soon
/// as it is ready instead of racing them.
/// <list type="bullet">
/// <item>YesAlready and TextAdvance skip their automation while their shared stop-request set holds any name
/// (YesAlready <c>IPC/BlockListHandler.cs</c>, TextAdvance <c>TextAdvance.cs</c> <c>BlockListNamespace</c>).</item>
/// <item>Daily Routines unloads a module through its IPC <c>DailyRoutines.UnloadModule(moduleName, affectConfig,
/// forceUnload)</c> and loads it back with <c>DailyRoutines.LoadModule(moduleName, affectConfig)</c>; with
/// <c>affectConfig</c> false its saved settings stay as they were (parameter names from the metadata of
/// DailyRoutines 1.9.3.3, <c>DailyRoutines.IPC.DailyRoutinesIPC</c>).</item>
/// </list>
/// </summary>
internal sealed class OtherPluginPause : IDisposable
{
    private const string Requester = "AutoLeve";
    private static readonly string[] StopRequestTags = ["YesAlready.StopRequests", "TextAdvance.StopRequests"];

    // The Daily Routines modules that click Talk, fill and hand over the Request window, and complete the quest:
    // the modules the 2024 AutoLeveQuests itself relied on.
    private static readonly string[] DailyRoutinesModules = ["AutoTalkSkip", "AutoRequestItemSubmit", "AutoQuestComplete"];

    private readonly List<(string Tag, HashSet<string> Set)> held = [];
    private readonly List<string> unloadedModules = [];

    public bool IsPaused { get; private set; }

    public void Pause()
    {
        if (IsPaused) return;
        IsPaused = true;

        foreach (var tag in StopRequestTags)
        {
            var set = Svc.PluginInterface.GetOrCreateData(tag, () => new HashSet<string>());
            set.Add(Requester);
            held.Add((tag, set));
        }

        foreach (var module in DailyRoutinesModules)
        {
            try
            {
                if (Svc.PluginInterface.GetIpcSubscriber<string, bool?>("DailyRoutines.IsModuleEnabled").InvokeFunc(module) != true)
                    continue;
                var unloaded = Svc.PluginInterface.GetIpcSubscriber<string, bool, bool, bool>("DailyRoutines.UnloadModule")
                                  .InvokeFunc(module, false, false);
                Svc.Log.Information($"[Run] Daily Routines: unload {module}: {unloaded}");
                if (unloaded) unloadedModules.Add(module);
            }
            catch (IpcNotReadyError)
            {
                return; // Daily Routines is not loaded.
            }
            catch (Exception e)
            {
                Svc.Log.Warning(e, $"[Run] Daily Routines: could not unload {module}");
            }
        }
    }

    public void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;

        foreach (var (tag, set) in held)
        {
            set.Remove(Requester);
            Svc.PluginInterface.RelinquishData(tag);
        }
        held.Clear();

        foreach (var module in unloadedModules)
        {
            try
            {
                var loaded = Svc.PluginInterface.GetIpcSubscriber<string, bool, bool>("DailyRoutines.LoadModule").InvokeFunc(module, false);
                Svc.Log.Information($"[Run] Daily Routines: load {module}: {loaded}");
            }
            catch (Exception e)
            {
                Svc.Log.Warning(e, $"[Run] Daily Routines: could not load {module} back");
            }
        }
        unloadedModules.Clear();
    }

    public void Dispose() => Resume();
}
