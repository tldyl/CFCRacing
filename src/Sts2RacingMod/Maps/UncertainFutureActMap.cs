using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Random;

namespace Sts2RacingMod.Sts2RacingMod.Maps;

public class UncertainFutureActMap : ActMap {
    public override MapPoint BossMapPoint { get; }
    public override MapPoint StartingMapPoint { get; }
    protected override MapPoint?[,] Grid { get; }

    private List<MapPointType> _defaultPointTypes = [
        MapPointType.Monster,
        MapPointType.Unknown,
        MapPointType.Monster,
        MapPointType.RestSite,
        MapPointType.Monster,
        MapPointType.RestSite,
        MapPointType.Unknown,
        MapPointType.RestSite,
        MapPointType.Monster,
        MapPointType.Unknown,
        MapPointType.Unknown,
        MapPointType.Shop,
        MapPointType.Elite,
        MapPointType.RestSite,
        MapPointType.Elite,
        MapPointType.Monster,
        MapPointType.Shop,
        MapPointType.Elite
    ];
    
    public UncertainFutureActMap(Rng mapRng) {
        Grid = new MapPoint[7, 17];
        BossMapPoint = new MapPoint(GetColumnCount() / 2, GetRowCount()) {
            PointType = MapPointType.Boss
        };
        StartingMapPoint = new MapPoint(GetColumnCount() / 2, 0) {
            PointType = MapPointType.Ancient
        };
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
                child.PointType = RollPointType(mapRng, index);
            }
            if (index > 0) {
                Grid[3, index].AddChildPoint(child);
            }
        }
        startMapPoints.Add(Grid[3, 1]);
        Grid[3, GetRowCount() - 1].AddChildPoint(BossMapPoint);
        StartingMapPoint.AddChildPoint(Grid[3, 1]);
    }

    private bool IsRoomTypeValid(MapPointType mapPointType, MapPoint parent, int currentIndex) {
        if (mapPointType is MapPointType.Monster or MapPointType.Unknown) {
            return true;
        }
        if (mapPointType == MapPointType.Shop) {
            return currentIndex >= 2 && parent.PointType != mapPointType;
        }
        if (mapPointType is MapPointType.Elite) {
            return currentIndex >= 4 && parent.PointType != mapPointType;
        }
        if (mapPointType is MapPointType.RestSite) {
            return currentIndex is >= 4 and < 14 && parent.PointType != mapPointType;
        }
        return parent.PointType != mapPointType;
    }

    private MapPointType RollPointType(Rng mapRng, int currentIndex) {
        int roll = mapRng.NextInt(_defaultPointTypes.Count);
        while (!IsRoomTypeValid(_defaultPointTypes[roll], Grid[3, currentIndex], currentIndex)) {
            roll = mapRng.NextInt(_defaultPointTypes.Count);
        }
        MapPointType ret = _defaultPointTypes[roll];
        _defaultPointTypes.RemoveAt(roll);
        return ret;
    }
}
