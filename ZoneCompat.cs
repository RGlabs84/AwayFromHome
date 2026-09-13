using System.Collections.Generic;

namespace AwayFromHome
{
    // The sector API in the shape this mod has always used, bound to Valheim 1.0.7's. What changed
    // in 1.0 (verified against libs-Tools/1.0/DECOMPILED, build 25185596 / server 25185644):
    //
    //   * sectors are Vector2s (short x/y) - ZoneSystem.GetZone, IsZoneLoaded, PokeLocalZone,
    //     IsZoneGenerated, SpawnZone and the m_zones dictionary all key on it. Vector2i still exists
    //     and still types inventory grid positions; only sector variables were retyped.
    //   * ZDOMan.FindSectorObjects(Vector2s, SimulationDistance, List<ZDO>, List<ZDO> = null) - the
    //     old (int area, int distantArea) pair is now a struct, and the 2-arg FindObjects overload is
    //     gone (the survivor is private and takes a visited-set; ring 0 below is the same single sector).
    //   * ZoneSystem.m_activeArea / m_activeDistantArea no longer exist. The simulated area is the
    //     player-configurable SimulationDistance; the live value is ZNet.GetSyncedSimulationDistance().
    //
    // classic: true IS THE POINT. With IsClassic false, FindSectorObjects filters every ring through
    // ZoneSystem.ZonesWithinRadius (a disc: at ring 2 the four corner zones are dropped). Classic
    // reproduces the pre-1.0 full square ring, which is what every Ring count in this mod (census,
    // claim, livestock, supply, telemetry, catch-up, the sector subscription) has always meant.
    internal static class ZoneCompat
    {
        /// <summary>
        /// Every ZDO within <paramref name="ring"/> zones (square) of <paramref name="sector"/>, plus the
        /// Distant-flagged ones out to ring + distantRing. Appends to <paramref name="results"/>, never clears it.
        /// </summary>
        public static void FindSector(Vector2s sector, int ring, int distantRing, List<ZDO> results)
        {
            ZDOMan.instance.FindSectorObjects(sector, new SimulationDistance(ring, distantRing, classic: true), results);
        }

        /// <summary>
        /// The near simulation distance in zones - what ZoneSystem.m_activeArea used to be. Pre-1.0 that
        /// field was 1 in code (2 on the shipped ZoneSystem prefab); on 1.0 the default is 2
        /// (SimulationDistance.OriginalNear) and a player can raise it, so anything that adds this to a
        /// Ring to compute an overlap now grows with the live setting.
        /// </summary>
        public static int ActiveArea =>
            ZNet.instance != null ? ZNet.instance.GetSyncedSimulationDistance().NearSimulationDistance
                                  : SimulationDistance.OriginalNear;

        /// <summary>The far (Distant-object) band in zones beyond the near area - what ZoneSystem.m_activeDistantArea used to be.</summary>
        public static int ActiveDistantArea =>
            ZNet.instance != null ? ZNet.instance.GetSyncedSimulationDistance().FarSimulationDistance
                                  : SimulationDistance.OriginalFar;
    }
}
