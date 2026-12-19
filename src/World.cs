using System;
using System.Collections.Generic;
using KRPC.Service.Attributes;
using Vec = System.Tuple<double, double, double>;

namespace SimplePlanesRpc;

/// <summary>Optional bulk queries for simulators that sample terrain remotely.</summary>
public interface ITerrainBatch
{
    double[] Heights((double X, double Z)[] points, bool bedrock);
}

/// <summary>Terrain heights relative to sea level, sampled at absolute X and Z coordinates in metres.</summary>
[KRPCClass(Service = "SimplePlanes")]
public sealed class World
{
    internal World() { }

    static void Validate(double x, double z)
    {
        if (!(Math.Abs(x) <= 1000000 && Math.Abs(z) <= 1000000))
            throw new ArgumentOutOfRangeException("Coordinates must be finite and within 1000 km of the origin");
        if (SimplePlanes.ActiveAircraft == null) throw new InvalidOperationException("No active flight");
    }

    static double[] Sample((double X, double Z)[] points, bool rock)
    {
        foreach (var point in points) Validate(point.X, point.Z);
        var simulator = SimplePlanes.Simulator;
        if (simulator is ITerrainBatch batch) return batch.Heights(points, rock);
        return Array.ConvertAll(points, point => simulator.Height(point.X, point.Z, rock));
    }

    static double Height(double x, double z, bool rock)
    {
        Validate(x, z);
        return SimplePlanes.Simulator.Height(x, z, rock);
    }

    /// <summary>Surface elevation including water and structures. NaN if unknown.</summary>
    [KRPCMethod] public double SurfaceHeight(double x, double z) => Height(x, z, false);
    /// <summary>Terrain elevation including underwater terrain. NaN if no terrain tile covers this point.</summary>
    [KRPCMethod] public double BedrockHeight(double x, double z) => Height(x, z, true);

    static Vec Normal(double x, double z, bool rock)
    {
        const double step = 4;
        var h = Sample(new[] { (x - step, z), (x + step, z), (x, z - step), (x, z + step) }, rock);
        double dx = h[0] - h[1];
        double dz = h[2] - h[3];
        double length = Math.Sqrt(dx * dx + dz * dz + 4 * step * step);
        return Tuple.Create(dx / length, 2 * step / length, dz / length);
    }
    [KRPCMethod] public Vec SurfaceNormal(double x, double z) => Normal(x, z, false);
    [KRPCMethod] public Vec BedrockNormal(double x, double z) => Normal(x, z, true);

    /// <summary>Square surface grid centred at X,Z. Rows advance along +Z, columns along +X.</summary>
    [KRPCMethod]
    public IList<Vec> TerrainGrid(double x, double z, double width, int resolution)
    {
        if (resolution < 2 || resolution > 33 || !(width > 0 && width <= 100000))
            throw new ArgumentException("Expected 2 to 33 points per side and width in (0, 100000] metres");
        var points = new (double X, double Z)[resolution * resolution];
        double spacing = width / (resolution - 1);
        for (int row = 0; row < resolution; row++)
            for (int col = 0; col < resolution; col++)
            {
                double px = x - width / 2 + col * spacing;
                double pz = z - width / 2 + row * spacing;
                points[row * resolution + col] = (px, pz);
            }
        var heights = Sample(points, false);
        var grid = new Vec[points.Length];
        for (int i = 0; i < points.Length; i++)
            grid[i] = Tuple.Create(points[i].X, heights[i], points[i].Z);
        return grid;
    }
}
