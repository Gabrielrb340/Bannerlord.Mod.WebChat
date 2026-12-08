using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using Statecraft.Infrastructure;

namespace Statecraft.Engine
{
    /// <summary>
    /// Terrain around a village, for projects with requiresTerrain (e.g. the fishing port needs the sea).
    ///
    /// Bannerlord specifics: Settlement.HasPort only exists for settlements with port_posX in settlements.xml, and the
    /// base map (without the naval expansion) has NONE, so it cannot be used. Instead we sample the campaign navmesh with
    /// IMapScene.GetEnvironmentTerrainTypes (the same call vanilla uses to pick battle scenes): the terrain under the
    /// settlement plus 8 directions around it. The map never changes during a campaign, so the result is cached per village.
    /// </summary>
    public static class VillageTerrain
    {
        private static readonly Dictionary<string, HashSet<TerrainType>> Cache = new Dictionary<string, HashSet<TerrainType>>();

        /// <summary>Terrain types found around the village (empty if the map is not available).</summary>
        public static IReadOnlyCollection<TerrainType> Around(Village village)
        {
            var settlement = village?.Settlement;
            if (settlement == null) return Array.Empty<TerrainType>();
            if (Cache.TryGetValue(settlement.StringId, out var cached)) return cached;

            var found = new HashSet<TerrainType>();
            try
            {
                var map = Campaign.Current?.MapSceneWrapper;
                if (map == null) return found; // not cached: try again once the map exists
                var position = settlement.Position;
                foreach (var t in map.GetEnvironmentTerrainTypes(in position)) found.Add(t);
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Terrain: could not sample around {village.Name}: {ex.Message}");
            }
            Cache[settlement.StringId] = found;
            return found;
        }

        /// <summary>True when any of the names (TerrainType enum names, case-insensitive) is around the village. Empty list = no requirement.</summary>
        public static bool HasAny(Village village, IReadOnlyList<string> terrainNames)
        {
            if (terrainNames == null || terrainNames.Count == 0) return true;
            var around = Around(village);
            return terrainNames.Any(n => Enum.TryParse<TerrainType>(n, true, out var t) && around.Contains(t));
        }

        public static bool IsKnown(string terrainName) => Enum.TryParse<TerrainType>(terrainName, true, out _);

        public static void Reset() => Cache.Clear();
    }
}
