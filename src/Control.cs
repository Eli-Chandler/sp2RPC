using System;
using KRPC.Service.Attributes;
using Newtonsoft.Json.Linq;

namespace SimplePlanesRpc;

/// <summary>Persistent pilot commands. Applied values are reported by the simulator.</summary>
[KRPCClass(Service = "SimplePlanes")]
public sealed class Control
{
    readonly Aircraft aircraft;
    internal Control(Aircraft aircraft) { this.aircraft = aircraft; }
    JToken Applied => aircraft.Private["applied"] ?? throw new InvalidOperationException("Controls not yet applied");
    void Send(JObject changes)
    {
        _ = aircraft.Private;
        if (!aircraft.Alive) throw new InvalidOperationException("Aircraft is no longer alive");
        SimplePlanes.Simulator.Apply(changes);
    }
    static double Axis(double value, double min = -1)
    {
        if (!(value >= min && value <= 1)) throw new ArgumentOutOfRangeException(nameof(value));
        return value;
    }
    void Set(string key, JToken value) => Send(new JObject { [key] = value });
    [KRPCProperty] public double Pitch { get => (double)Applied["pitch"]; set => Set("pitch", Axis(value)); }
    [KRPCProperty] public double Roll { get => (double)Applied["roll"]; set => Set("roll", Axis(value)); }
    [KRPCProperty] public double Yaw { get => (double)Applied["yaw"]; set => Set("yaw", Axis(value)); }
    [KRPCProperty] public double Throttle { get => (double)Applied["throttle"]; set => Set("throttle", Axis(value, 0)); }
    [KRPCProperty] public double Trim { get => (double)Applied["trim"]; set => Set("trim", Axis(value)); }
    [KRPCProperty] public double Flaps { get => (double)Applied["flaps"]; set => Set("flaps", Axis(value)); }
    [KRPCProperty] public double Vtol { get => (double)Applied["vtol"]; set => Set("vtol", Axis(value)); }
    [KRPCProperty] public double Brake { get => (double)Applied["brake"]; set => Set("brake", Axis(value, 0)); }
    [KRPCProperty] public bool Brakes { get => Brake > 0; set => Brake = value ? 1 : 0; }
    [KRPCProperty] public bool ParkingBrake { get => (bool)Applied["parkingBrake"]; set => Set("parkingBrake",value); }
    [KRPCProperty] public bool Gear { get => (bool)Applied["gear"]; set => Set("gear", value); }
    [KRPCProperty] public bool Fire { get => (bool)Applied["fire"]; set => Set("fire", value); }
    [KRPCProperty] public bool Countermeasures { get => (bool)Applied["countermeasures"]; set => Set("countermeasures", value); }
    [KRPCProperty] public bool FireWeapon { get => (bool)Applied["fireWeapon"]; set => Set("fireWeapon", value); }
    [KRPCProperty] public bool NextWeapon { get => (bool)Applied["nextWeapon"]; set => Set("nextWeapon", value); }
    [KRPCProperty] public bool PreviousWeapon { get => (bool)Applied["previousWeapon"]; set => Set("previousWeapon", value); }
    [KRPCProperty] public bool NextTarget { get => (bool)Applied["nextTarget"]; set => Set("nextTarget", value); }
    [KRPCProperty] public bool PreviousTarget { get => (bool)Applied["previousTarget"]; set => Set("previousTarget", value); }
    [KRPCProperty] public bool CycleTargetingMode { get => (bool)Applied["cycleTargetingMode"]; set => Set("cycleTargetingMode", value); }
    [KRPCProperty] public double PodYaw { get => (double)Applied["podYaw"]; set => Set("podYaw", Axis(value)); }
    [KRPCProperty] public double PodPitch { get => (double)Applied["podPitch"]; set => Set("podPitch", Axis(value)); }
    [KRPCProperty] public double PodZoom { get => (double)Applied["podZoom"]; set => Set("podZoom", Axis(value)); }
    static string Group(int group) => group >= 1 && group <= 8 ? "group" + group : throw new ArgumentOutOfRangeException(nameof(group));
    [KRPCMethod] public bool GetActionGroup(int group) => (bool)Applied["groups"][Group(group)];
    [KRPCMethod] public void SetActionGroup(int group, bool state) => Set(Group(group), state);
    [KRPCMethod] public void ToggleActionGroup(int group) => SetActionGroup(group, !GetActionGroup(group));
    /// <summary>Apply all primary axes and the trigger together in one command.</summary>
    [KRPCMethod]
    public void SetInputs(double pitch, double roll, double yaw, double throttle, bool fire)
        => Send(new JObject { ["pitch"] = Axis(pitch), ["roll"] = Axis(roll), ["yaw"] = Axis(yaw), ["throttle"] = Axis(throttle, 0), ["fire"] = fire });
    [KRPCMethod] public void Release() { _ = aircraft.Private; SimplePlanes.Simulator.Release(); }
}
