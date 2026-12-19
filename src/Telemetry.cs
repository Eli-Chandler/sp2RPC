using KRPC.Service.Attributes;
using Vec = System.Tuple<double, double, double>;

namespace SimplePlanesRpc;

/// <summary>One immutable-on-the-wire sample from a single simulator update.</summary>
[KRPCStruct(Service = "SimplePlanes")]
public struct Telemetry
{
    [KRPCProperty] public double Time { get; set; }
    [KRPCProperty] public Vec Position { get; set; }
    [KRPCProperty] public Vec Velocity { get; set; }
    [KRPCProperty] public Vec Direction { get; set; }
    [KRPCProperty] public Vec Up { get; set; }
    [KRPCProperty] public Vec BodyRates { get; set; }
    [KRPCProperty] public Vec Acceleration { get; set; }
    [KRPCProperty] public double Pitch { get; set; }
    [KRPCProperty] public double Heading { get; set; }
    [KRPCProperty] public double Roll { get; set; }
    [KRPCProperty] public double AngleOfAttack { get; set; }
    [KRPCProperty] public double SideslipAngle { get; set; }
    [KRPCProperty] public double TrueAirSpeed { get; set; }
    [KRPCProperty] public double SurfaceAltitude { get; set; }
    [KRPCProperty] public double MeanAltitude { get; set; }
    [KRPCProperty] public System.Collections.Generic.IList<Vec> TerrainProfile { get; set; }
    [KRPCProperty] public double VerticalSpeed { get; set; }
    [KRPCProperty] public double GForce { get; set; }
    [KRPCProperty] public double Thrust { get; set; }
    [KRPCProperty] public double Fuel { get; set; }
    [KRPCProperty] public double Damage { get; set; }
}
