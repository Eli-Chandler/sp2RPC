using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace SimplePlanesRpc;

public sealed class NativeEntry : Assets.Scripts.Mods.GameMod
{
    public override void OnModLoaded()
    {
        if (Environment.GetEnvironmentVariable("SP2_RPC") != "1") return;
        var dir = Path.Combine(Path.GetDirectoryName(ModInfo.Path), "sp2RPC");
        Assembly.LoadFrom(Path.Combine(dir, "Google.Protobuf.dll"));
        Assembly.LoadFrom(Path.Combine(dir, "KRPC.Core.dll"));
        var service = Assembly.LoadFrom(Path.Combine(dir, "SimplePlanesRpc.dll"));
        var root = new GameObject("sp2RPC");
        UnityEngine.Object.DontDestroyOnLoad(root);
        root.AddComponent(service.GetType("SimplePlanesRpc.Plugin", true));
    }
}
