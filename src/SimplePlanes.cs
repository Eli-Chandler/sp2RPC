using System;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;
using KRPC.Service.Attributes;
using Newtonsoft.Json.Linq;
using Vec = System.Tuple<double, double, double>;

namespace SimplePlanesRpc;

/// <summary>Single-player simulator interface. Called on the kRPC update thread.</summary>
public interface ISimulator
{
    double Height(double x, double z, bool bedrock);
    void Apply(JObject inputs);
    Task<byte[]> Screenshot();
    Task<byte[]> Capture(double yaw, double pitch, double distance);
    void Release();
}

/// <summary>SimplePlanes 2 aircraft, instruments and pilot controls.</summary>
[KRPCService]
public static partial class SimplePlanes
{
    [KRPCProperty] public static World World { get; } = new World();
    static string generation;
    static Task<byte[]> pending;
    static Aircraft[] aircraft = Array.Empty<Aircraft>();
    internal static JObject State { get; private set; } = new JObject();
    internal static ISimulator Simulator { get; private set; }
    static int activeIndex;

    /// <summary>Publish a flight snapshot. Only the selected aircraft exposes instruments and controls.</summary>
    internal static void Publish(ISimulator simulator, JObject state, int active = 0)
    {
        var id = (string)state["session"];
        if (active < 0) throw new ArgumentOutOfRangeException(nameof(active));
        if (id != generation || simulator != Simulator || active != activeIndex || aircraft.Length > state["planes"].Count())
        {
            activeIndex = active;
            generation = id;
            pending = null;
            aircraft = state["planes"].Select((_, i) => new Aircraft(i)).ToArray();
        }
        if (aircraft.Length < state["planes"].Count())
            aircraft = aircraft.Concat(Enumerable.Range(aircraft.Length,state["planes"].Count()-aircraft.Length).Select(i => new Aircraft(i))).ToArray();
        State = state;
        Simulator = simulator;
    }
    internal static JObject Read(Aircraft handle)
    {
        if (handle.Index >= aircraft.Length || aircraft[handle.Index] != handle)
            throw new InvalidOperationException("Aircraft expired. Acquire active_aircraft again.");
        return (JObject)State["planes"][handle.Index];
    }
    /// <summary>Elapsed simulation seconds in the current flight.</summary>
    [KRPCProperty] public static double UT => (double?)State["elapsed"] ?? 0;
    [KRPCProperty] public static string Phase => (string)State["phase"] ?? "disconnected";
    [KRPCProperty] public static string Version => "0.3.0";
    [KRPCProperty] public static IList<Aircraft> Aircraft => aircraft.ToList();
    /// <summary>The controlled aircraft. Reacquire after a respawn.</summary>
    [KRPCProperty(Nullable = true)] public static Aircraft ActiveAircraft => activeIndex < aircraft.Length ? aircraft[activeIndex] : null;
    static ISimulator Camera(double yaw, double pitch, double distance)
    {
        if (!(Math.Abs(yaw) <= 360 && Math.Abs(pitch) <= 90 && distance >= 1 && distance <= 200))
            throw new ArgumentException("Invalid camera pose");
        return Simulator ?? throw new InvalidOperationException("Simulator disconnected");
    }
    /// <summary>PNG from a camera relative to the active aircraft.</summary>
    [KRPCProcedure] public static byte[] ScreenshotFrom(double yaw, double pitch, double distance)
    {
        return Finish(Camera(yaw, pitch, distance).Capture(yaw, pitch, distance));
    }
    /// <summary>Start a private capture while the RPC server continues processing controls.</summary>
    [KRPCProcedure] public static void RequestScreenshot(double yaw, double pitch, double distance)
    {
        if (pending != null && !pending.IsCompleted) throw new InvalidOperationException("Capture in progress");
        pending = Camera(yaw, pitch, distance).Capture(yaw, pitch, distance);
    }
    [KRPCProperty] public static bool ScreenshotReady => pending?.IsCompleted == true;
    [KRPCProcedure] public static byte[] ReadScreenshot()
    {
        if (!ScreenshotReady) throw new InvalidOperationException("No completed capture");
        var result = pending;
        pending = null;
        return result.GetAwaiter().GetResult();
    }
    static byte[] Finish(Task<byte[]> capture)
    {
        if (!capture.IsCompleted)
            throw new KRPC.Service.YieldException<Func<byte[]>>(() => Finish(capture));
        return capture.GetAwaiter().GetResult();
    }
    [KRPCProcedure] public static byte[] Screenshot() => Finish((Simulator ?? throw new InvalidOperationException("Simulator disconnected")).Screenshot());
}

[KRPCEnum(Service = "SimplePlanes")]
public enum ReferenceFrame { World, Body, Horizon }

/// <summary>World axes are X, up, Z. Body axes are right, up, forward.</summary>
[KRPCClass(Service = "SimplePlanes")]
public sealed class Aircraft
{
    internal readonly int Index;
    readonly Control control;
    readonly Flight flight;
    internal Aircraft(int index)
    {
        Index = index;
        control = new Control(this);
        flight = new Flight(this);
    }
    internal JObject Data => SimplePlanes.Read(this);
    internal JObject Private
    {
        get
        {
            var data = Data;
            if (this != SimplePlanes.ActiveAircraft) throw new InvalidOperationException("Private to the controlling pilot");
            return data;
        }
    }
    internal JToken Instruments => Private["instruments"] ?? throw new InvalidOperationException("No live instruments");
    [KRPCProperty] public int Id => Index;
    [KRPCProperty] public bool Alive => !(Data["dead"]?.Type == JTokenType.Boolean ? (bool)Data["dead"] : !string.IsNullOrEmpty((string)Data["dead"]));
    [KRPCProperty] public double Speed => (double)Data["speed"];
    [KRPCProperty] public double Pitch => (double)Data["pitch"];
    [KRPCProperty] public double Heading => (double)Data["heading"];
    [KRPCProperty] public double Bank => (double)Data["bank"];
    [KRPCProperty] public Vec Position => Vector(Data["position"]);
    [KRPCProperty] public Vec Velocity => Vector(Data["velocity"]);
    [KRPCProperty] public Vec Direction => Vector(Data["forward"]);
    [KRPCProperty] public Vec Up => Vector(Data["up"]);
    [KRPCProperty] public double Thrust => (double)Instruments["thrust"];
    [KRPCProperty] public double Fuel => (double)Instruments["fuel"];
    [KRPCProperty] public double FuelCapacity => (double)Instruments["fuelCapacity"];
    [KRPCProperty] public bool Shooting => (bool?)Data["shooting"] ?? false;
    [KRPCProperty] public string Launch => (string)Data["launch"] ?? "";
    [KRPCProperty] public bool Grounded => (bool)Private["grounded"];
    [KRPCProperty] public double Mass => (double)Instruments["mass"];
    [KRPCProperty] public Vec CenterOfMass => Vector(Instruments["centerOfMass"]);
    [KRPCProperty] public double Damage => (double)Private["damage"];
    [KRPCProperty] public Control Control { get { _ = Private; return control; } }
    [KRPCMethod] public Flight Flight() { _ = Private; return flight; }
    [KRPCMethod]
    public Vec AngularVelocity(ReferenceFrame frame) =>
        TransformDirection(Vector(Data["angularVelocity"] ?? Instruments["angularVelocity"]), ReferenceFrame.World, frame);
    internal static Vec Vector(JToken v) => v == null ? throw new InvalidOperationException("No live vector") :
        Tuple.Create((double)v[0], (double)v[1], (double)v[2]);
    static double Dot(Vec a, Vec b) => a.Item1 * b.Item1 + a.Item2 * b.Item2 + a.Item3 * b.Item3;
    static Vec Cross(Vec a, Vec b) => Tuple.Create(a.Item2 * b.Item3 - a.Item3 * b.Item2, a.Item3 * b.Item1 - a.Item1 * b.Item3, a.Item1 * b.Item2 - a.Item2 * b.Item1);
    /// <summary>Rotate a free vector without translating it.</summary>
    [KRPCMethod]
    public Vec TransformDirection(Vec value, ReferenceFrame from, ReferenceFrame to)
    {
        if (from == to) return value;
        if (from != ReferenceFrame.World && to != ReferenceFrame.World)
            return TransformDirection(TransformDirection(value,from,ReferenceFrame.World),ReferenceFrame.World,to);
        var up = Up; var forward = Direction;
        if (from == ReferenceFrame.Horizon || to == ReferenceFrame.Horizon)
        {
            var length = Math.Sqrt(forward.Item1 * forward.Item1 + forward.Item3 * forward.Item3);
            if (length < 1e-8) throw new InvalidOperationException("Heading undefined for vertical aircraft");
            forward = Tuple.Create(forward.Item1/length, 0d, forward.Item3/length);
            up = Tuple.Create(0d,1d,0d);
        }
        var right = Cross(up, forward);
        if (to != ReferenceFrame.World) return Tuple.Create(Dot(value, right), Dot(value, up), Dot(value, forward));
        return Tuple.Create(
            value.Item1 * right.Item1 + value.Item2 * up.Item1 + value.Item3 * forward.Item1,
            value.Item1 * right.Item2 + value.Item2 * up.Item2 + value.Item3 * forward.Item2,
            value.Item1 * right.Item3 + value.Item2 * up.Item3 + value.Item3 * forward.Item3);
    }
    /// <summary>Translate and rotate a point between world and aircraft coordinates.</summary>
    [KRPCMethod]
    public Vec TransformPosition(Vec value, ReferenceFrame from, ReferenceFrame to)
    {
        if (from == to) return value;
        var p = Position;
        if (from != ReferenceFrame.World && to != ReferenceFrame.World) return TransformDirection(value,from,to);
        if (to != ReferenceFrame.World)
            return TransformDirection(Tuple.Create(value.Item1 - p.Item1, value.Item2 - p.Item2, value.Item3 - p.Item3), from, to);
        var v = TransformDirection(value, from, to);
        return Tuple.Create(v.Item1 + p.Item1, v.Item2 + p.Item2, v.Item3 + p.Item3);
    }
}
