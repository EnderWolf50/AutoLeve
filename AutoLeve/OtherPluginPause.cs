using System;
using System.Collections.Generic;
using ECommons.DalamudServices;

namespace AutoLeve;

/// <summary>
/// Pauses YesAlready and TextAdvance through their shared stop-request sets: each skips its automation while its set
/// holds any name (YesAlready <c>YesAlready.cs</c> <c>Active</c>, TextAdvance <c>TextAdvance.cs</c> <c>Locked</c>).
/// </summary>
internal sealed class OtherPluginPause : IDisposable
{
    private const string Requester = "AutoLeve";
    private static readonly string[] Tags = ["YesAlready.StopRequests", "TextAdvance.StopRequests"];

    private readonly List<(string Tag, HashSet<string> Set)> held = [];

    public bool IsPaused => held.Count > 0;

    public void Pause()
    {
        if (IsPaused) return;
        foreach (var tag in Tags)
        {
            var set = Svc.PluginInterface.GetOrCreateData(tag, () => new HashSet<string>());
            set.Add(Requester);
            held.Add((tag, set));
        }
    }

    public void Resume()
    {
        foreach (var (tag, set) in held)
        {
            set.Remove(Requester);
            Svc.PluginInterface.RelinquishData(tag);
        }
        held.Clear();
    }

    public void Dispose() => Resume();
}
