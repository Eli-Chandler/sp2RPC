using System;
using System.Collections.Generic;
using System.Linq;
using KRPC.Service.Attributes;
using Newtonsoft.Json.Linq;
using Vec = System.Tuple<double, double, double>;

namespace SimplePlanesRpc;

/// <summary>Flight instruments in SI units. Angles are degrees, rates radians per second.</summary>
[KRPCClass(Service = "SimplePlanes")]
public sealed class Flight
{
    readonly Aircraft aircraft;
    readonly Dictionary<int, Missile> missiles = new Dictionary<int, Missile>();
    readonly Dictionary<int, Gun> guns = new Dictionary<int, Gun>();
    internal Flight(Aircraft aircraft) { this.aircraft = aircraft; }
    JToken I => aircraft.Instruments;
    [KRPCProperty] public long CommandId => (long?)aircraft.Private["command"]?["commandId"] ?? -1;
    [KRPCProperty] public double SubmittedAt => (double?)aircraft.Private["command"]?["submittedAt"] ?? -1;
    [KRPCProperty] public double AppliedAt => (double?)aircraft.Private["command"]?["appliedAt"] ?? -1;
    [KRPCProperty] public double FixedStep => (double?)aircraft.Private["command"]?["fixedStep"] ?? -1;
    [KRPCProperty] public IDictionary<int,double> EngineRpm => I["pistonEngines"].ToDictionary(e => (int)e["part"], e => (double)e["rpm"]);
    [KRPCProperty] public IDictionary<int,bool> EngineActive => I["pistonEngines"].ToDictionary(e => (int)e["part"], e => (bool)e["active"]);
    [KRPCProperty] public IDictionary<int,double> EngineTorque => I["pistonEngines"].ToDictionary(e => (int)e["part"], e => (double)e["torque"]);
    [KRPCProperty] public IDictionary<int,bool> PropellerConnected => I["propellers"].ToDictionary(e => (int)e["part"], e => (bool)e["connected"]);
    [KRPCProperty] public IDictionary<int,double> PropellerRpm => I["propellers"].ToDictionary(e => (int)e["part"], e => (double)e["rpm"]);
    [KRPCProperty] public IDictionary<int,double> PropellerThrust => I["propellers"].ToDictionary(e => (int)e["part"], e => (double)e["forwardThrust"]);
    [KRPCProperty] public double MeanAltitude => (double)aircraft.Private["altitude"];
    [KRPCProperty] public double SurfaceAltitude => (double)I["altitudeAgl"];
    [KRPCProperty] public double Speed => aircraft.Speed;
    [KRPCProperty] public double VerticalSpeed => (double)I["verticalSpeed"];
    [KRPCProperty] public double HorizontalSpeed => Math.Sqrt(Velocity.Item1 * Velocity.Item1 + Velocity.Item3 * Velocity.Item3);
    [KRPCProperty] public Vec Velocity => aircraft.Velocity;
    [KRPCProperty] public Vec Acceleration => Aircraft.Vector(I["acceleration"]);
    [KRPCProperty] public Vec AirVelocity => Aircraft.Vector(I["airVelocity"]);
    [KRPCProperty] public double TrueAirSpeed => Math.Sqrt(I["airVelocity"].Sum(x => (double)x * (double)x));
    [KRPCProperty] public double Pitch => (double)I["pitch"];
    [KRPCProperty] public double Heading => (double)I["heading"];
    [KRPCProperty] public double Roll => (double)I["bank"];
    [KRPCProperty] public double AngleOfAttack => (double)I["angleOfAttack"];
    [KRPCProperty] public double SideslipAngle => (double)I["sideslip"];
    [KRPCProperty] public double AtmosphereDensity => (double)I["airDensity"];
    [KRPCProperty] public double StaticPressure => (double)I["staticPressure"];
    [KRPCProperty] public double DynamicPressure => (double)I["dynamicPressure"];
    [KRPCProperty] public double StaticAirTemperature => (double)I["temperature"];
    [KRPCProperty] public double SpeedOfSound => (double)I["speedOfSound"];
    [KRPCProperty] public IList<Vec> TerrainProfile => I["terrainProfile"].Select(p => Aircraft.Vector(p)).ToList();
    [KRPCProperty] public string AerodynamicsModel => (string)I["aerodynamicsModel"];
    [KRPCProperty] public bool UseOldDragCalculation => (bool)I["useOldDragCalculation"];
    [KRPCProperty] public double DragForce => (double)I["dragForce"];
    [KRPCProperty] public double Mach => (double)I["mach"];
    [KRPCProperty] public double GForce => (double)I["gForce"];
    /// <summary>Stream this property to read the instruments at a common simulation time.</summary>
    [KRPCProperty]
    public Telemetry Sample => new Telemetry
    {
        Time = SimplePlanes.UT,
        Position = aircraft.Position,
        Velocity = Velocity,
        Direction = aircraft.Direction,
        Up = aircraft.Up,
        BodyRates = aircraft.AngularVelocity(ReferenceFrame.Body),
        Acceleration = Acceleration,
        Pitch = Pitch,
        Heading = Heading,
        Roll = Roll,
        AngleOfAttack = AngleOfAttack,
        SideslipAngle = SideslipAngle,
        TrueAirSpeed = TrueAirSpeed,
        SurfaceAltitude = SurfaceAltitude,
        MeanAltitude = MeanAltitude,
        TerrainProfile = TerrainProfile,
        VerticalSpeed = VerticalSpeed,
        GForce = GForce,
        Thrust = aircraft.Thrust,
        Fuel = aircraft.Fuel,
        Damage = aircraft.Damage
    };
    [KRPCProperty] public string Warning => (string)I["warning"] ?? "None";
    [KRPCProperty] public bool IncomingMissile => (bool)I["incomingMissile"];
    [KRPCProperty] public IDictionary<int,int> PartDamage => I["partDamage"].ToObject<Dictionary<int,int>>();
    [KRPCProperty] public double TargetAngle => (double)I["targetAngle"];
    [KRPCProperty] public bool TargetOccluded => (bool)I["targetOccluded"];
    [KRPCProperty] public double TargetLockProgress => (double)I["targetLockProgress"];
    [KRPCProperty] public double WeaponMinRange => (double)I["weaponMinRange"];
    [KRPCProperty] public double WeaponAngle => (double)I["weaponAngle"];
    [KRPCProperty] public string SelectedWeapon => (string)I["selectedWeapon"];
    [KRPCProperty] public int CountermeasureAmmo => (int)I["countermeasureAmmo"];
    [KRPCProperty] public string TargetingMode => (string)I["targetingMode"];
    [KRPCProperty] public bool TargetSelected => (bool)I["targetSelected"];
    [KRPCProperty] public bool TargetLocked => (bool)I["targetLocked"];
    [KRPCProperty] public bool TargetLocking => (bool)I["targetLocking"];
    [KRPCProperty] public double TargetDistance => (double)I["targetDistance"];
    [KRPCProperty] public IList<string> WeaponNames => I["weaponNames"].Values<string>().ToList();
    [KRPCProperty] public IList<int> WeaponAmmo => I["weaponAmmo"].Values<int>().ToList();
    [KRPCProperty] public IList<Missile> Missiles => I["missiles"].Select(m =>
    {
        int id = (int)m["part"];
        if (!missiles.TryGetValue(id, out var missile)) missiles[id] = missile = new Missile(aircraft, id);
        return missile;
    }).ToList();
    [KRPCProperty] public IList<Gun> Guns => I["guns"].Select(g =>
    {
        int id = (int)g["part"];
        if (!guns.TryGetValue(id, out var gun)) guns[id] = gun = new Gun(aircraft, id);
        return gun;
    }).ToList();
}

[KRPCClass(Service = "SimplePlanes")]
public sealed class Gun
{
    readonly Aircraft aircraft;
    internal Gun(Aircraft aircraft, int part) { this.aircraft = aircraft; PartId = part; }
    JToken Data => aircraft.Instruments["guns"].FirstOrDefault(g => (int)g["part"] == PartId)
        ?? throw new InvalidOperationException("Gun no longer attached");
    [KRPCProperty] public int PartId { get; }
    [KRPCProperty] public bool Armed => (bool)Data["armed"];
    [KRPCProperty] public bool Damaged => (bool)Data["damaged"];
    [KRPCProperty] public int ShotsFired => (int)Data["shotsFired"];
    /// <summary>Rounds left, or -1 for unlimited ammunition.</summary>
    [KRPCProperty] public int Ammo => (int?)Data["ammo"] ?? -1;
    [KRPCProperty] public double Cooldown => (double)Data["cooldown"];
    [KRPCProperty] public Vec MuzzlePosition => Aircraft.Vector(Data["muzzlePosition"]);
    [KRPCProperty] public Vec BodyVelocity => Aircraft.Vector(Data["bodyVelocity"]);
    [KRPCProperty] public double Spread => (double)Data["spread"];
    [KRPCProperty] public double SpreadVelocity => (double)Data["spreadVelocity"];
    [KRPCProperty] public double MuzzleSpeed => (double)Data["muzzleSpeed"];
    [KRPCProperty] public double RoundsPerSecond => (double)Data["roundsPerSecond"];
    [KRPCProperty] public int BurstSize => (int)Data["burstSize"];
    [KRPCProperty] public double BurstPause => (double)Data["burstPause"];
    [KRPCProperty] public double Lifetime => (double)Data["lifetime"];
    [KRPCProperty] public Vec Direction => Aircraft.Vector(Data["direction"]);
}

[KRPCClass(Service = "SimplePlanes")]
public sealed class Missile
{
    readonly Aircraft aircraft;
    internal Missile(Aircraft aircraft, int part) { this.aircraft = aircraft; PartId = part; }
    JToken Data => aircraft.Instruments["missiles"].FirstOrDefault(m => (int)m["part"] == PartId)
        ?? throw new InvalidOperationException("Missile no longer attached");
    [KRPCProperty] public int PartId { get; }
    [KRPCProperty] public bool Armed => (bool)Data["armed"];
    [KRPCProperty] public double MinRange => (double)Data["minRange"];
    [KRPCProperty] public double MaxRange => (double)Data["maxRange"];
    [KRPCProperty] public double Angle => (double)Data["angle"];
    [KRPCProperty] public bool Fired => (bool)Data["fired"];
    [KRPCProperty] public string Seeker => (string)Data["seeker"];
}
