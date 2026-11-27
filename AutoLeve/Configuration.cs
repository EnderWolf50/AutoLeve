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

    public void Save() => Svc.PluginInterface.SavePluginConfig(this);
}
