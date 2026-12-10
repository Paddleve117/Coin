using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("CoinFlick.Map.Editor")]

namespace CoinFlick.Map
{
    // Scene metadata only. The editor owns authoring, validation and mesh generation.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CoinMapFloor))]
    [AddComponentMenu("")]
    public sealed class CoinFloorCollisionBake : MonoBehaviour
    {
        [Serializable]
        internal struct SourceState
        {
            [SerializeField] internal Collider Collider;
            [SerializeField] internal bool Enabled;
        }

        [SerializeField, HideInInspector] private MeshCollider _output;
        [SerializeField, HideInInspector] private Mesh _mesh;
        [SerializeField, HideInInspector] private string _sourceSignature;
        [SerializeField, HideInInspector] private SourceState[] _sources = Array.Empty<SourceState>();
        [SerializeField, HideInInspector] private bool _isStale;

        public MeshCollider Output => _output;
        public Mesh Mesh => _mesh;
        public string SourceSignature => _sourceSignature;
        public bool IsStale => _isStale;
        internal IReadOnlyList<SourceState> Sources => _sources;

        internal void SetBake(MeshCollider output, Mesh mesh, string signature, SourceState[] sources)
        {
            _output = output;
            _mesh = mesh;
            _sourceSignature = signature;
            _sources = sources;
            _isStale = false;
        }

        internal void MarkStale() => _isStale = true;
    }
}
