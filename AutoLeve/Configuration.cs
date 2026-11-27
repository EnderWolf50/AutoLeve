using System;
using Dalamud.Configuration;
using ECommons.DalamudServices;

namespace AutoLeve;

/// <summary>An event NPC picked from the current target, stored so it survives a restart.</summary>
[Serializable]
public sealed class NpcRef
{
    public ulong GameObjectId;
    public uint BaseId;
    public string Name = string.Empty;
    public ushort Territory;
}

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public NpcRef? Levemete;
    public NpcRef? Client;
    public uint LeveId;

    /// <summary>Rounds to complete before stopping; 0 runs until allowances or items run out.</summary>
    public int MaxRuns;

    /// <summary>How long a dialog stays up before AutoLeve answers it, leaving the first go to other plugins.</summary>
    public int SettleMs = DefaultSettleMs;

    /// <summary>Minimum time between two attempts at the same click; the first attempt is immediate.</summary>
    public int RetryMs = DefaultRetryMs;

    /// <summary>Pause YesAlready and TextAdvance for the length of a run, so AutoLeve answers every dialog itself.</summary>
    public bool PauseOtherPlugins;

    public const int DefaultSettleMs = 300;
    public const int DefaultRetryMs = 500;
    public const int MinSettleMs = 0, MaxSettleMs = 2000;
    public const int MinRetryMs = 100, MaxRetryMs = 3000;

    /// <summary>Interacting with an NPC again too soon can restart its event, so retries wait at least this long.</summary>
    public const int MinInteractRetryMs = 1000;

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
