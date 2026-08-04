using HarmonyLib;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using Sts2RacingMod.Sts2RacingMod.Saves;
using System.Runtime.CompilerServices;

namespace Sts2RacingMod.Sts2RacingMod.Patches;

public class SpoilsActMapPatch {
    private static List<MapPointType> _defaultPointTypes = [];
    
    [HarmonyPatch(typeof(SpoilsActMap), MethodType.Constructor, [typeof(IRunState), typeof(MapPointTypeCounts)])]
    public static class PatchConstructor {
        public static bool Prefix(SpoilsActMap __instance, IRunState runState, MapPointTypeCounts? mapPointTypeCountsOverride) {
            if (!CFCRacingMod.ConfigSave.Get<RaceConfigSave>(CFCRacingMod.ConfigSaveKey).MassAuditionMode) {
                return true;
            }
            _defaultPointTypes = [
                MapPointType.Monster,
                MapPointType.Unknown,
                MapPointType.Monster,
                MapPointType.RestSite,
                MapPointType.Monster,
                MapPointType.RestSite,
                MapPointType.Unknown,
                MapPointType.RestSite,
                MapPointType.Unknown,
                MapPointType.Unknown,
                MapPointType.Unknown,
                MapPointType.Shop,
                MapPointType.Elite,
                MapPointType.RestSite,
                MapPointType.Elite,
                MapPointType.Unknown,
                MapPointType.Shop,
                MapPointType.Elite
            ];
            int seed = (int) runState.Rng.Seed;
            DefaultInterpolatedStringHandler interpolatedStringHandler = new DefaultInterpolatedStringHandler(8, 1);
            interpolatedStringHandler.AppendLiteral("act_");
            interpolatedStringHandler.AppendFormatted(runState.CurrentActIndex + 1);
            interpolatedStringHandler.AppendLiteral("_map");
            string stringAndClear = interpolatedStringHandler.ToStringAndClear();
            Rng mapRng = new Rng((uint)seed, stringAndClear);
            
            MapPoint?[,] Grid = new MapPoint[7, 17];
            AccessTools.Field(typeof(SpoilsActMap), "<Grid>k__BackingField").SetValue(__instance, Grid);
            MapPoint BossMapPoint = new MapPoint(__instance.GetColumnCount() / 2, __instance.GetRowCount()) {
                PointType = MapPointType.Boss
            };
            MapPoint StartingMapPoint = new MapPoint(__instance.GetColumnCount() / 2, 0) {
                PointType = MapPointType.Ancient
            };
            AccessTools.Field(typeof(SpoilsActMap), "<BossMapPoint>k__BackingField").SetValue(__instance, BossMapPoint);
            AccessTools.Field(typeof(SpoilsActMap), "<StartingMapPoint>k__BackingField").SetValue(__instance, StartingMapPoint);
            for (int index = 0; index < 16; ++index) {
                MapPoint child = new MapPoint(3, index + 1);
                Grid[3, index + 1] = child;
                if (index == 0) {
                    child.PointType = MapPointType.Monster;
                } else if (index == 8) {
                    child.PointType = MapPointType.Treasure;
                } else if (index == 15) {
                    child.PointType = MapPointType.RestSite;
                } else {
                    child.PointType = RollPointType(__instance, mapRng, index);
                }
                if (index > 0) {
                    Grid[3, index].AddChildPoint(child);
                }
            }
            AccessTools.Field(typeof(ActMap), "startMapPoints").SetValue(__instance, new HashSet<MapPoint>());
            __instance.startMapPoints.Add(Grid[3, 1]);
            Grid[3, __instance.GetRowCount() - 1].AddChildPoint(__instance.BossMapPoint);
            __instance.StartingMapPoint.AddChildPoint(Grid[3, 1]);
            return false;
        }
        
        private static bool IsRoomTypeValid(MapPointType mapPointType, MapPoint parent, int currentIndex) {
            if (mapPointType is MapPointType.Monster or MapPointType.Unknown) {
                return true;
            }
            if (mapPointType == MapPointType.Shop) {
                return currentIndex >= 2 && parent.PointType != mapPointType;
            }
            if (mapPointType is MapPointType.Elite) {
                return currentIndex >= 5 && parent.PointType != mapPointType;
            }
            if (mapPointType is MapPointType.RestSite) {
                return currentIndex is >= 4 and < 14 && parent.PointType != mapPointType;
            }
            return parent.PointType != mapPointType;
        }

        private static MapPointType RollPointType(ActMap map, Rng mapRng, int currentIndex) {
            int roll = mapRng.NextInt(_defaultPointTypes.Count);
            MapPoint?[,] Grid = (MapPoint?[,]) AccessTools.Field(typeof(SpoilsActMap), "<Grid>k__BackingField").GetValue(map);
            while (!IsRoomTypeValid(_defaultPointTypes[roll], Grid[3, currentIndex], currentIndex)) {
                roll = mapRng.NextInt(_defaultPointTypes.Count);
            }
            MapPointType ret = _defaultPointTypes[roll];
            _defaultPointTypes.RemoveAt(roll);
            return ret;
        }
    }
}
