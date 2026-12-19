using System;
using System.Linq;
using System.Net;
using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Craft;
using Assets.Scripts.Craft.Parts.Modifiers.Weapons;
using Assets.Scripts.Flight;
using Assets.Scripts.Flight.UI;
using Assets.Scripts.Input;
using BepInEx;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace SimplePlanesRpc;

[BepInPlugin("sp2rpc.flight", "sp2RPC", "0.2.0")]
public sealed class Plugin : BaseUnityPlugin, ISimulator
{
    Host host;
    AircraftScript player;
    readonly HashSet<IGameInput> bound = new HashSet<IGameInput>();
    Guid? owner;
    int session;
    float start, nextScan;
    readonly List<AircraftScript> contacts = new List<AircraftScript>();
    readonly MissileTracker missiles = new();
    readonly Dictionary<AircraftScript, Activity> activity = new Dictionary<AircraftScript, Activity>();

    // Returning from the designer can reuse the same aircraft. Subscribe once per
    // aircraft, but look up the activity for the current flight on each event.
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<AircraftScript, object> watched = new();

    sealed class Activity
    {
        public float fired = float.NegativeInfinity, launched = float.NegativeInfinity;
        public string kind;
        int? previous;
        public void Observe(AircraftScript a)
        {
            int total = a.Parts.Select(p => p.PartScript.GetModifier<GunScript>())
                .Where(g => g && g.isActiveAndEnabled).Sum(g => g.TotalAmmo - g.CurrentAmmo);
            if (previous.HasValue && total > previous) fired = Time.time;
            previous = total;
        }
        public void Launch(string weapon) { kind = weapon; launched = Time.time; }
    }
    void Scan(AircraftScript own)
    {
        foreach (var a in FindObjectsByType<AircraftScript>(FindObjectsSortMode.InstanceID))
        {
            if (!a || !a.OrientedCenterOfMassRigidBodies || !a.MainCockpit) continue;
            if (!activity.ContainsKey(a))
            {
                activity.Add(a, new Activity());
                if (a != own) contacts.Add(a);
            }
            if (a.TargetingSystem == null || watched.TryGetValue(a, out _)) continue;
            watched.Add(a, new object());
            a.TargetingSystem.MissileFired += (_, args) =>
            {
                if (activity.TryGetValue(a, out var current))
                    missiles.Watch(args.Missile, () => current.Launch("missile"));
            };
            a.TargetingSystem.BombFired += (_, _) =>
            {
                if (activity.TryGetValue(a, out var current)) current.Launch("bomb");
            };
            a.TargetingSystem.RocketFired += (_, _) =>
            {
                if (activity.TryGetValue(a, out var current)) current.Launch("rocket");
            };
        }
        nextScan = Time.time + .25f;
    }
    static float[] Vector(Vector3 v) => new[] { v.x,v.y,v.z };
    JObject Contact(AircraftScript a, int id)
    {
        if (!a || !a.OrientedCenterOfMassRigidBodies || a.CriticallyDamaged)
            return new JObject { ["id"] = id, ["dead"] = true };
        var t = a.OrientedCenterOfMassRigidBodies;
        var signals = activity[a];
        signals.Observe(a);
        return JObject.FromObject(new { id,dead=false,position=Vector(a.GlobalPosition),velocity=Vector(a.Velocity),
            pitch=Mathf.Asin(Mathf.Clamp(t.forward.y,-1,1))*Mathf.Rad2Deg,
            heading=Mathf.Repeat(Mathf.Atan2(t.forward.x,t.forward.z)*Mathf.Rad2Deg,360f),
            bank=Mathf.Atan2(-t.right.y,t.up.y)*Mathf.Rad2Deg,
            forward=Vector(t.forward),up=Vector(t.up),speed=a.AirSpeed,angularVelocity=Vector(a.AngularVelocity),
            shooting=Time.time-signals.fired<.2f,launch=Time.time-signals.launched<.3f?signals.kind:"" });
    }

    void Awake()
    {
        if (Environment.GetEnvironmentVariable("SP2_RPC") != "1") return;
        host = new Host(IPAddress.Loopback, 50000);
        StartCoroutine(Pump());
        Logger.LogInfo("sp2RPC listening on localhost:50000");
    }

    IEnumerator Pump()
    {
        var end = new WaitForEndOfFrame();
        while (host != null)
        {
            yield return end;
            try { Tick(); }
            catch (Exception e) { ResetInputs(); Logger.LogError(e); }
        }
    }

    void Tick()
    {
        var scene = FlightSceneScript.Instance;
        var a = scene && scene.FlightUI && scene.FlightUI.MultiplayerState == FlightUIScript.MultiplayerStateType.SinglePlayer &&
            scene.LocalPlayer != null && !scene.Designer.Active ? scene.LocalPlayer.Aircraft : null;
        if (!a || !a.OrientedCenterOfMassRigidBodies || !a.MainCockpit || a.CriticallyDamaged) a = null;
        bool changed = !ReferenceEquals(a, player);
        if (changed)
        {
            ResetInputs();
            player = a;
            contacts.Clear(); activity.Clear(); missiles.Clear(); nextScan = 0;
            session++;
            start = Time.time;
        }
        if (changed || host.HasClients || owner.HasValue)
        {
            var planes = new JArray();
            if (a)
            {
                if (Time.time >= nextScan || !activity.ContainsKey(a)) Scan(a);
                if (!activity.TryGetValue(a,out var signals)) return;
                signals.Observe(a);
                missiles.Update();
                planes.Add(JObject.FromObject(FlightSensors.Read(a, 0, shooting:Time.time-signals.fired<.2f,
                    launch:Time.time-signals.launched<.3f?signals.kind:"",
                    incomingMissile:missiles.Incoming(a))));
                for (int i=0;i<contacts.Count;i++) planes.Add(Contact(contacts[i],i+1));
            }
            SimplePlanes.Publish(this, new JObject
            {
                ["session"] = session.ToString(),
                ["phase"] = a ? "flight" : "idle",
                ["elapsed"] = a ? Time.time - start : 0,
                ["planes"] = planes
            });
        }
        host.Update();
        if (owner.HasValue && !host.Connected(owner.Value)) ResetInputs();
    }

    public double Height(double x, double z, bool bedrock)
        => bedrock ? Surface.Bedrock((float)x, (float)z) : Surface.Height((float)x, (float)z);

    public void Apply(JObject inputs)
    {
        if (!player) throw new InvalidOperationException("No local aircraft");
        var writer = KRPC.Service.CallContext.Client.Guid;
        if (owner.HasValue && owner != writer)
            throw new InvalidOperationException("Another client holds the flight controls");
        owner = writer;
        var c = player.Controls;
        var g = GameInputs.Instance;
        foreach (var pair in inputs)
        {
            if (pair.Key == "parkingBrake") { c.ParkingBrake = (bool)pair.Value; continue; }
            if (pair.Key.StartsWith("group", StringComparison.Ordinal))
            {
                int group = int.Parse(pair.Key.Substring(5));
                if (c.GetActivationState(group) != (bool)pair.Value) c.ActivateGroup(group - 1);
                continue;
            }
            var axis = pair.Key switch
            {
                "pitch" => g.Pitch,
                "roll" => g.Roll,
                "yaw" => g.Yaw,
                "throttle" => g.Throttle,
                "trim" => g.Trim,
                "flaps" => g.Flaps,
                "brake" => g.Brake,
                "gear" => g.LandingGear,
                "vtol" => g.Vtol,
                "podYaw" => g.TargetingPodSlewLeftRight,
                "podPitch" => g.TargetingPodSlewUpDown,
                "podZoom" => g.TargetingPodZoom,
                "fire" => g.FireGuns,
                "fireWeapon" => g.FireWeapons,
                "nextWeapon" => g.NextWeapon,
                "previousWeapon" => g.PreviousWeapon,
                "nextTarget" => g.NextTarget,
                "previousTarget" => g.PreviousTarget,
                "cycleTargetingMode" => g.CycleTargetingMode,
                "countermeasures" => g.LaunchCountermeasures,
                _ => throw new ArgumentException("Unsupported input")
            };
            float value = pair.Value.Type == JTokenType.Boolean ? ((bool)pair.Value ? 1 : 0) : (float)pair.Value;
            c.SetInputOverride(axis, () => value);
            bound.Add(axis);
        }
    }

    public void Release()
    {
        if (owner.HasValue && owner != KRPC.Service.CallContext.Client.Guid)
            throw new InvalidOperationException("Another client holds the flight controls");
        ResetInputs();
    }

    void ResetInputs()
    {
        if (player) foreach (var input in bound) player.Controls.SetInputOverride(input, null);
        bound.Clear();
        owner = null;
    }

    public System.Threading.Tasks.Task<byte[]> Capture(double yaw, double pitch, double distance)
    {
        if (!player || !Camera.main) throw new InvalidOperationException("No local aircraft");
        var camera = new GameObject("RPC snapshot").AddComponent<Camera>();
        var previous = RenderTexture.active;
        var buffer = RenderTexture.GetTemporary(Screen.width,Screen.height,24);
        try
        {
            camera.CopyFrom(Camera.main);
            camera.enabled = false;
            var t = player.OrientedCenterOfMassRigidBodies;
            var direction = t.rotation * Quaternion.Euler((float)pitch, (float)yaw, 0);
            camera.transform.SetPositionAndRotation(player.Position - direction * Vector3.forward * (float)distance + t.up * 1.5f, direction);
            camera.targetTexture = buffer;
            camera.Render();
            RenderTexture.active = buffer;
            return Screenshot();
        }
        finally
        {
            RenderTexture.active = previous;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(buffer);
            Destroy(camera.gameObject);
        }
    }

    public System.Threading.Tasks.Task<byte[]> Screenshot()
    {
        if (!player) throw new InvalidOperationException("No local aircraft");
        var frame = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        try
        {
            frame.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
            frame.Apply();
            return System.Threading.Tasks.Task.FromResult(frame.EncodeToPNG());
        }
        finally { Destroy(frame); }
    }

    void OnDestroy()
    {
        ResetInputs();
        host?.Dispose();
        host = null;
    }
}
