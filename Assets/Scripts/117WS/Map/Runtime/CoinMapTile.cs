using UnityEngine;

namespace CoinFlick.Map
{
    public enum TileZone { Safe = 0, Deployment = 1, Red = 2 }
    public enum TileShape { Square = 0, RightTriangleHalf = 1 }

    [DisallowMultipleComponent]
    public sealed class CoinMapTile : MonoBehaviour
    {
        [SerializeField] private Vector2Int _cell = Vector2Int.zero;
        [SerializeField, Range(0, 3)] private int _quarterTurns = 0;
        [SerializeField] private TileZone _zone = TileZone.Safe;
        [SerializeField] private int _deploymentGroupId = -1;

        // Reserved for authored tile definitions; the current editor still uses one 5 cm square cell.
        [SerializeField, HideInInspector] private TileShape _shape = TileShape.Square;
        [SerializeField, HideInInspector] private Vector2Int _sizeInCells = Vector2Int.one;

        public TileShape Shape => _shape;
        public Vector2Int SizeInCells => _sizeInCells;
        public Vector2Int Cell => _cell;
        public int QuarterTurns => _quarterTurns;
        public TileZone Zone => _zone;
        public int DeploymentGroupId => _deploymentGroupId;
        public CoinMapFloor Floor => transform.parent != null ? transform.parent.GetComponent<CoinMapFloor>() : null;
    }
}
