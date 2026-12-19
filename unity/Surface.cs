using Assets.Scripts;
using Assets.Scripts.Environment.Wind;
using Assets.Scripts.Flight.Proximity;
using UnityEngine;

namespace SimplePlanesRpc;

/// <summary>Queries use absolute map coordinates, even after Unity shifts the local origin.</summary>
public static class Surface
{
    public static float Bedrock(float x, float z)
    {
        var loader = ProximityLoader.Instance;
        if (!loader || loader.Terrains == null) return float.NaN;
        var world = GameWorld.Instance;
        var offset = world.FloatingOriginOffset;
        float sea = world.SeaLevel.GetValueOrDefault();
        foreach (var tile in loader.Terrains)
        {
            if (!tile || !tile.terrainData) continue;
            var origin = tile.transform.position + offset;
            var data = tile.terrainData;
            var size = data.size;
            float u = (x - origin.x) / size.x;
            float v = (z - origin.z) / size.z;
            if (u >= 0 && u <= 1 && v >= 0 && v <= 1)
                return origin.y + data.GetInterpolatedHeight(u, v) - sea;
        }
        return float.NaN;
    }

    public static float Height(float x, float z)
    {
        var world = GameWorld.Instance;
        float floor = Bedrock(x, z);
        var sea = world.SeaLevel;
        // Keep bridges, runways and decks above the underlying height field.
        var start = new Vector3(x, 10000f + sea.GetValueOrDefault(), z) - world.FloatingOriginOffset;
        const int structures = (1 << Layers.DefaultLayer) | (1 << Layers.RoadLayer) | (1 << Layers.CarrierDeck);
        if (Physics.Raycast(start, Vector3.down, out var hit, Mathf.Infinity, structures, QueryTriggerInteraction.Ignore))
        {
            float elevation = 10000f - hit.distance;
            floor = float.IsNaN(floor) ? elevation : Mathf.Max(floor, elevation);
        }
        if (!float.IsNaN(floor)) return sea.HasValue ? Mathf.Max(0, floor) : floor;

        // Only classify open ocean outside the initialized map bounds. A hole
        // inside them may be a tile still loading.
        var map = WindHeightmapSource.Instance;
        if (map && map.HeightmapData.IsCreated && map.HeightmapData.Length > 0)
        {
            var p = new Vector2(x, z) - map.WorldOrigin;
            if (sea.HasValue && (p.x < 0 || p.y < 0 || p.x > map.WorldSize.x || p.y > map.WorldSize.y))
                return 0;
        }
        const int ground = (1 << Layers.TerrainLayer) | (1 << Layers.WaterLayer);
        if (!Physics.Raycast(start, Vector3.down, out hit, Mathf.Infinity, ground, QueryTriggerInteraction.Ignore))
            return float.NaN;
        return Mathf.Max(0, 10000f - hit.distance);
    }
}
