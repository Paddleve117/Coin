using System.Collections.Generic;
using UnityEngine;

namespace CoinFlick.Map
{
    [DisallowMultipleComponent]
    public sealed class CoinMapRoot : MonoBehaviour
    {
        [SerializeField] private string _mapId = "";
        public string MapId => _mapId;

        public bool TryGetFloor(int floorIndex, out CoinMapFloor floor)
        {
            floor = null;
            if (floorIndex < 0) return false;
            foreach (var candidate in EnumerateFloors())
            {
                if (candidate.FloorIndex != floorIndex) continue;
                if (floor != null)
                {
                    floor = null;
                    return false;
                }
                floor = candidate;
            }
            return floor != null;
        }

        public IEnumerable<CoinMapFloor> EnumerateFloors()
        {
            for (int i = 0; i < transform.childCount; i++)
                if (transform.GetChild(i).TryGetComponent(out CoinMapFloor floor))
                    yield return floor;
        }
    }
}
