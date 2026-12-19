using System.Linq;
using Assets.Scripts.Craft;
using Assets.Scripts.Craft.Parts.Modifiers.Weapons;
using Piston = Assets.Scripts.Craft.Parts.Modifiers.Powertrain.JEngineScript;
using Prop = Assets.Scripts.Craft.Parts.Modifiers.Propulsion.Propeller.PropellerAssemblyScript;
using Jet = Assets.Scripts.Craft.Parts.Modifiers.Propulsion.Jet.JetEngineScript;
using System.Reflection;
using UnityEngine;

namespace SimplePlanesRpc;

// The native firing event can precede separation, or the missile can stay on the rail.
public sealed class MissileTracker
{
    readonly System.Collections.Generic.Dictionary<MissileScript, System.Action> pending = new();
    readonly System.Collections.Generic.List<MissileScript> flying = new();

    public void Watch(MissileScript missile, System.Action onLaunch)
    {
        if (missile && !flying.Contains(missile)) pending[missile] = onLaunch;
    }

    public void Update()
    {
        flying.RemoveAll(m => !m || !m.isActiveAndEnabled || m.Detonated);
        if (pending.Count == 0) return;
        foreach (var m in pending.Keys.ToArray())
        {
            if (m && m.isActiveAndEnabled && !m.Detonated)
            {
                if (!m.Launched) continue;
                flying.Add(m);
                pending[m]();
            }
            pending.Remove(m);
        }
    }

    public bool Incoming(AircraftScript a) => flying.Any(m =>
        m.IsLocked && m.CurrentTarget?.Target?.Player?.Aircraft == a);

    public void Clear() { pending.Clear(); flying.Clear(); }
}

public static class FlightSensors
{
    static float[] V(Vector3 v) => new[] { v.x, v.y, v.z };
    public static object Read(AircraftScript a, int id, bool shooting = false, string launch = "", bool incomingMissile = false)
    {
        var t = a.OrientedCenterOfMassRigidBodies;
        var c = a.Controls;
        return new
        {
            id,
            dead = (string)null,
            position = V(a.GlobalPosition),
            forward = V(t.forward),
            up = V(t.up),
            velocity = V(a.Velocity),
            altitude = a.Altitude,
            speed = a.AirSpeed,
            angularVelocity = V(a.AngularVelocity),
            shooting, launch,
            pitch = Mathf.Asin(Mathf.Clamp(t.forward.y, -1, 1)) * Mathf.Rad2Deg,
            heading = Mathf.Repeat(Mathf.Atan2(t.forward.x, t.forward.z) * Mathf.Rad2Deg, 360f),
            bank = Mathf.Atan2(-t.right.y, t.up.y) * Mathf.Rad2Deg,
            grounded = a.WheelParts.Any(w => w.IsGrounded),
            damage = a.Parts.Count(p => (int)p.PartScript.PartDamageLevel > 0) / (float)Mathf.Max(1, a.Parts.Count),
            instruments = Instruments(a, t, incomingMissile),
            applied = new
            {
                pitch = c.Pitch,
                roll = c.Roll,
                yaw = c.Yaw,
                throttle = c.Throttle,
                podYaw = c.TargetingPodSlewLeftRight,
                podPitch = c.TargetingPodSlewUpDown,
                podZoom = c.TargetingPodZoom,
                fire = c.FireGuns,
                fireWeapon = c.FireWeapons,
                nextWeapon = c.NextWeapon,
                previousWeapon = c.PreviousWeapon,
                nextTarget = c.NextTarget,
                previousTarget = c.PreviousTarget,
                cycleTargetingMode = c.CycleTargetingMode,
                brake = c.Brake, parkingBrake = c.ParkingBrake,
                gear = c.LandingGearDown,
                trim = c.Trim,
                flaps = c.Flaps,
                vtol = c.Vtol,
                countermeasures = c.LaunchCountermeasures,
                groups = Enumerable.Range(1, 8).ToDictionary(i => "group" + i, i => c.GetActivationState(i))
            }
        };
    }

    // SP2 exposes ammo directly but keeps the two independent countdowns private.
    static System.Func<T, V> ReadField<T, V>(string name)
    {
        var field = typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            ?? throw new System.MissingFieldException(typeof(T).Name, name);
        return instance => (V)field.GetValue(instance);
    }

    static readonly System.Func<GunScript, float> RoundTimer = ReadField<GunScript, float>("_fireTimer");
    static readonly System.Func<GunScript, float> BurstTimer = ReadField<GunScript, float>("_burstTimer");
    static readonly System.Func<Jet, float> JetThrust = ReadField<Jet, float>("_thrustCurrent");

    static readonly System.Func<GunScript, Transform> Muzzle = ReadField<GunScript, Transform>("_bulletStartPoint");
    static readonly System.Func<Prop, Vector3> PropForce = ReadField<Prop, Vector3>("_liftForce");

    static readonly float[] TerrainRanges = { 50, 100, 200, 400, 800, 1600, 3200 };

    static float[][] TerrainProfile(AircraftScript a, Transform t)
    {
        var track = Vector3.ProjectOnPlane(a.Velocity, Vector3.up);
        if (track.sqrMagnitude < 1f) track = Vector3.ProjectOnPlane(t.forward, Vector3.up);
        if (track.sqrMagnitude < .0001f) track = Vector3.forward;
        track.Normalize();
        var right = Vector3.Cross(Vector3.up, track);
        var origin = a.GlobalPosition;
        float[] Probe(Vector3 offset)
        {
            float x = origin.x + offset.x, z = origin.z + offset.z;
            float elevation = Surface.Height(x, z);
            return new[] { x, float.IsNaN(elevation) ? -1f : elevation, z };
        }
        var points = new float[1 + 3 * TerrainRanges.Length][];
        points[0] = Probe(Vector3.zero);
        int index = 1;
        foreach (float distance in TerrainRanges)
            for (int side = -1; side <= 1; side++)
                points[index++] = Probe(track * distance + right * (side * distance * .5f));
        return points;
    }

    static object Instruments(AircraftScript a, Transform t, bool incomingMissile)
    {
        var profile = TerrainProfile(a, t);
        float floor = Surface.Bedrock(a.GlobalPosition.x, a.GlobalPosition.z);
        var air = t.InverseTransformDirection(a.Velocity - a.WindVelocity);
        var rates = t.InverseTransformDirection(a.AngularVelocity);
        var mass = 0f;
        var moment = Vector3.zero;
        foreach (var body in a.Bodies)
        {
            var rb = body.RigidBody;
            if (rb == null || !body.ConnectedToMainCockpit) continue;
            mass += rb.mass;
            moment += rb.worldCenterOfMass * rb.mass;
        }
        var right = t.right;
        var atmosphere = a.AtmosphereSample;
        var propellers = a.Parts.Select(p => p.PartScript.GetModifier<Prop>()).Where(p => p && p.isActiveAndEnabled)
            .Select(p => new { part = p.PartScript.Part.Id, rpm = p.Rpm, connected = p.IsConnectedToEngine,
                linkedEngine = p.Data.MagicEngineId, thrust = V(PropForce(p) * 100f), forwardThrust = Vector3.Dot(PropForce(p), t.forward) * 100f }).ToArray();
        var guns = a.Parts.Select(p => p.PartScript.GetModifier<GunScript>()).Where(g => g && g.isActiveAndEnabled)
            .Select(g => new
            {
                part = g.PartScript.Part.Id,
                ammo = g.TotalAmmo == int.MaxValue ? (int?)null : g.CurrentAmmo,
                shotsFired = g.TotalAmmo - g.CurrentAmmo,
                roundsPerSecond = g.Gun.RoundsPerSecond,
                burstSize = g.Gun.BurstCount,
                burstPause = g.Gun.TimeBetweenBursts,
                lifetime = g.Gun.Lifetime,
                muzzleSpeed = g.Gun.MuzzleVelocity,
                muzzlePosition = Muzzle(g) ? V(a.GlobalPosition + (Muzzle(g).position - a.MainCockpit.transform.position)) : null,
                bodyVelocity = V(g.PartScript.Body.Velocity),
                spread = g.Gun.Spread,
                spreadVelocity = 10f * g.Gun.Spread,
                armed = g.IsArmed,
                damaged = g.IsDamaged,
                cooldown = Mathf.Max(0f, Mathf.Max(RoundTimer(g), BurstTimer(g))),
                direction = V(g.PartScript.transform.forward)
            }).ToArray();
        return new
        {
            angularVelocity = V(a.AngularVelocity),
            bodyRates = V(rates),
            mass,
            centerOfMass = V(mass > 0 ? t.InverseTransformDirection(moment/mass - a.Position) : Vector3.zero),
            acceleration = V(a.Acceleration),
            altitudeAgl = profile[0][1] == -1 ? a.AltitudeAgl : a.Altitude - profile[0][1],
            elevation = float.IsNaN(floor) ? (float?)null : floor,
            terrainProfile = profile,
            aerodynamicsModel = a.Aircraft.AerodynamicsModelType.ToString(),
            useOldDragCalculation = a.Aircraft.UseOldDragCalculation,
            dragForce = a.TotalDragForceMagnitude,
            verticalSpeed = a.Velocity.y,
            pitch = Mathf.Asin(Mathf.Clamp(t.forward.y, -1, 1)) * Mathf.Rad2Deg,
            heading = Mathf.Repeat(Mathf.Atan2(t.forward.x, t.forward.z) * Mathf.Rad2Deg, 360f),
            bank = Mathf.Atan2(-right.y, t.up.y) * Mathf.Rad2Deg,
            angleOfAttack = Mathf.Atan2(-air.y, air.z) * Mathf.Rad2Deg,
            sideslip = Mathf.Atan2(air.x, air.z) * Mathf.Rad2Deg,
            airVelocity = V(air),
            airDensity = atmosphere.AirDensity,
            staticPressure = atmosphere.AirPressure,
            temperature = atmosphere.Temperature,
            speedOfSound = atmosphere.SpeedOfSound,
            dynamicPressure = .5f * atmosphere.AirDensity * air.sqrMagnitude,
            mach = atmosphere.SpeedOfSound > 0 ? air.magnitude / atmosphere.SpeedOfSound : 0,
            gForce = (a.Acceleration - Physics.gravity).magnitude / 9.80665f,
            fuel = a.Fuel,
            fuelCapacity = a.FuelCapacity,
            propellers,
            pistonEngines = a.Parts.Select(p => p.PartScript.GetModifier<Piston>()).Where(e => e && e.isActiveAndEnabled)
                .Select(e => new { part = e.PartScript.Part.Id, rpm = e.EngineRpm, throttle = e.EngineThrottle, active = e.IsActive, torque = e.OutputTorque }).ToArray(),
            // JetEngineMath scales newtons by 0.01 for Unity physics.
            thrust = propellers.Sum(p => p.forwardThrust) + a.Engines.OfType<Jet>().Where(j => j && j.isActiveAndEnabled).Sum(j => JetThrust(j)) * 100f
                + a.Engines.OfType<Assets.Scripts.Craft.Parts.Modifiers.BladedEngineScript>().Where(e => e && e.isActiveAndEnabled).Sum(e => e.Thrust)
                + a.Engines.OfType<Assets.Scripts.Craft.Parts.Modifiers.EngineScript>().Where(e => e && e.isActiveAndEnabled && !(e is Assets.Scripts.Craft.Parts.Modifiers.BladedEngineScript)).Sum(e => e.Thrust),
            incomingMissile,
            warning = a.TargetingSystem?.CurrentWarningState.ToString() ?? "None",
            partDamage = a.Parts.ToDictionary(p => p.Id.ToString(), p => (int)p.PartScript.PartDamageLevel),
            targetAngle = a.TargetingSystem?.CurrentTrackedTarget?.Angle ?? 0f,
            targetOccluded = a.TargetingSystem?.CurrentTrackedTarget?.Occluded ?? false,
            targetLockProgress = a.TargetingSystem?.CurrentTrackedTarget?.LockPercentage ?? 0f,
            weaponMinRange = a.TargetingSystem?.SelectedWeaponSystem?.MinRange ?? 0f,
            weaponAngle = a.TargetingSystem?.SelectedWeaponSystem?.TargetingAngle ?? 0f,
            missiles = a.Parts.Select(p => p.PartScript.GetModifier<MissileScript>())
                .Where(m => m && m.isActiveAndEnabled && !m.Launched)
                .Select(m => new {part=m.PartScript.Part.Id, minRange=m.MinRange, maxRange=m.MaxRange,
                    angle=m.MaxTargetingAngle, armed=m.IsArmed, fired=m.Fired, seeker=m.Seeker?.GetType().Name ?? ""}).ToArray(),
            selectedWeapon = a.TargetingSystem?.SelectedWeaponSystem?.WeaponPartName ?? "",
            weaponNames = a.TargetingSystem?.WeaponSystems.Select(w => w.WeaponPartName ?? "").ToArray() ?? new string[0],
            weaponAmmo = a.TargetingSystem?.WeaponSystems.Select(w => System.Math.Max(-1, w.Ammo)).ToArray() ?? new int[0],
            countermeasureAmmo = a.TargetingSystem?.CountermeasureAmmo ?? 0,
            targetingMode = a.TargetingSystem?.Mode.ToString() ?? "",
            targetSelected = a.TargetingSystem?.CurrentTarget != null,
            targetLocked = a.TargetingSystem?.CurrentTrackedTarget?.IsLocked ?? false,
            targetLocking = a.TargetingSystem?.CurrentTrackedTarget?.IsAcquiring ?? false,
            targetDistance = a.TargetingSystem?.CurrentTarget is { } target ? Vector3.Distance(a.Position, target.Position) : 0f,
            guns
        };
    }
}
