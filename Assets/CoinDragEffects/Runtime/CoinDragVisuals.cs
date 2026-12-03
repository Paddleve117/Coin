using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Coin.DragEffects
{
    /// <summary>
    /// Mountable runtime visual cue controller for desktop 3D coin drag-slingshot interactions.
    /// Renders all six game-view cues (selection ring, click point P, back-edge marker E_back,
    /// red segmented pullback line, dynamic red dashed deadzone ring, and blue 1/3 curved
    /// prediction ribbon with tip arrowhead) without using Scene Gizmos.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoinDragVisuals : MonoBehaviour
    {
        private static readonly int WorldRadiusId = Shader.PropertyToID("_WorldRadius");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int FillAlphaId = Shader.PropertyToID("_FillAlpha");
        private static readonly int LineLengthId = Shader.PropertyToID("_LineLength");
        private static readonly int BodyLengthId = Shader.PropertyToID("_BodyLength");

        [Header("Style & Target")]
        [SerializeField] private CoinDragVisualStyle style;
        [Tooltip("Optional target coin transform. Defaults to this GameObject's transform.")]
        [SerializeField] private Transform targetCoin;
        [Tooltip("Auto-estimate coin radius and half-height from local Collider/Renderer when not provided in state.")]
        [SerializeField] private bool autoMeasureCoinGeometry = true;

        private GameObject rigRoot;
        private Mesh unitQuadMesh;

        private MeshFilter selectionFilter;
        private MeshRenderer selectionRenderer;
        private Material selectionMaterialInstance;

        private MeshFilter clickPointFilter;
        private MeshRenderer clickPointRenderer;
        private Material clickPointMaterialInstance;

        private MeshFilter backEdgeFilter;
        private MeshRenderer backEdgeRenderer;
        private Material backEdgeMaterialInstance;

        private MeshFilter pullbackFilter;
        private MeshRenderer pullbackRenderer;
        private Material pullbackMaterialInstance;
        private Mesh pullbackMesh;

        private MeshFilter deadzoneFilter;
        private MeshRenderer deadzoneRenderer;
        private Material deadzoneMaterialInstance;

        private MeshFilter predictionFilter;
        private MeshRenderer predictionRenderer;
        private Material predictionMaterialInstance;
        private Mesh predictionMesh;

        private readonly List<Vector3> cleanedPoints = new List<Vector3>(64);
        private readonly List<float> cumulativeDistances = new List<float>(64);
        private readonly List<Vector3> meshVertices = new List<Vector3>(140);
        private readonly List<Vector2> meshUv0 = new List<Vector2>(140);
        private readonly List<Vector2> meshUv1 = new List<Vector2>(140);
        private readonly List<int> meshTriangles = new List<int>(400);

        private CoinDragCueState currentState;
        private bool hasAppliedState;
        private float cachedRadius;
        private float cachedHalfHeight;
        private bool hasCachedGeometry;

        /// <summary>Current visual style asset assigned to this controller.</summary>
        public CoinDragVisualStyle Style
        {
            get => style;
            set
            {
                if (style == value)
                    return;
                style = value;
                RebuildMaterialInstances();
                if (hasAppliedState)
                    RefreshVisuals();
            }
        }

        /// <summary>Assigns the target coin transform used for fallback center and geometry estimation.</summary>
        public void SetTargetCoin(Transform coinTransform)
        {
            targetCoin = coinTransform;
            hasCachedGeometry = false;
            if (hasAppliedState)
                RefreshVisuals();
        }

        /// <summary>Applies the latest visual cue payload and updates all runtime meshes immediately.</summary>
        public void ApplyState(in CoinDragCueState state)
        {
            currentState = state;
            hasAppliedState = true;
            RefreshVisuals();
        }

        /// <summary>Hides all visual cues and clears active state.</summary>
        public void Clear()
        {
            currentState = default;
            hasAppliedState = false;
            HideAllRenderers();
        }

        private void Awake()
        {
            if (!targetCoin)
                targetCoin = transform;
            EnsureRigInitialized();
            HideAllRenderers();
        }

        private void OnEnable()
        {
            if (!targetCoin)
                targetCoin = transform;
            EnsureRigInitialized();
            if (rigRoot)
                rigRoot.SetActive(true);
            if (hasAppliedState)
                RefreshVisuals();
            else
                HideAllRenderers();
        }

        private void OnDisable()
        {
            HideAllRenderers();
            if (rigRoot)
                rigRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            DestroySafe(selectionMaterialInstance);
            DestroySafe(clickPointMaterialInstance);
            DestroySafe(backEdgeMaterialInstance);
            DestroySafe(pullbackMaterialInstance);
            DestroySafe(deadzoneMaterialInstance);
            DestroySafe(predictionMaterialInstance);

            DestroySafe(unitQuadMesh);
            DestroySafe(pullbackMesh);
            DestroySafe(predictionMesh);
            DestroySafe(rigRoot);
        }

        private void RefreshVisuals()
        {
            if (!style)
            {
                HideAllRenderers();
                return;
            }

            EnsureRigInitialized();
            if (!rigRoot)
                return;

            if (!currentState.IsSelected && !currentState.IsDragging)
            {
                HideAllRenderers();
                return;
            }

            Vector3 normal = currentState.SurfaceNormalWS.sqrMagnitude > 1e-6f
                ? currentState.SurfaceNormalWS.normalized
                : Vector3.up;

            Transform coinTransform = targetCoin ? targetCoin : transform;
            Vector3 coinCenter = currentState.CoinCenterWS.sqrMagnitude > 1e-8f || !coinTransform
                ? currentState.CoinCenterWS
                : coinTransform.position;

            ResolveCoinGeometry(coinTransform, out float autoRadius, out float autoHalfHeight);
            float coinRadius = currentState.CoinRadius > 1e-4f ? currentState.CoinRadius : autoRadius;

            BuildPlaneBasis(normal, out Vector3 tangent, out Vector3 bitangent);
            Quaternion planeRotation = Quaternion.LookRotation(normal, bitangent);

            // 1. Coin outer-rim pale-blue glow selection ring
            bool showSelection = (currentState.IsSelected || currentState.IsDragging) && selectionMaterialInstance;
            if (showSelection)
            {
                Vector3 tableCenter = currentState.HasTablePlanePoint
                    ? ProjectPointOntoPlane(coinCenter, currentState.TablePlanePointWS, normal)
                    : coinCenter - normal * autoHalfHeight;
                Vector3 ringPos = tableCenter + normal * style.selectionHeightOffset;
                float ringDiameter = 2f * coinRadius / Mathf.Max(style.selectionInnerNormalizedRadius, 0.25f);

                selectionRenderer.enabled = true;
                selectionRenderer.transform.SetPositionAndRotation(ringPos, planeRotation);
                selectionRenderer.transform.localScale = new Vector3(ringDiameter, ringDiameter, 1f);
            }
            else if (selectionRenderer)
            {
                selectionRenderer.enabled = false;
            }

            if (!currentState.IsDragging)
            {
                SetNonSelectionRenderersEnabled(false);
                return;
            }

            // 2. Click point P red-white glowing dot
            if (clickPointMaterialInstance)
            {
                clickPointRenderer.enabled = true;
                Vector3 pPos = currentState.ClickPointWS + normal * style.pointHeightOffset;
                float pDiameter = style.clickPointWorldRadius * 2f;
                clickPointRenderer.transform.SetPositionAndRotation(pPos, planeRotation);
                clickPointRenderer.transform.localScale = new Vector3(pDiameter, pDiameter, 1f);
            }
            else if (clickPointRenderer)
            {
                clickPointRenderer.enabled = false;
            }

            // 3. Trailing-edge force application marker E_back
            if (currentState.HasBackEdgePoint && backEdgeMaterialInstance)
            {
                backEdgeRenderer.enabled = true;
                Vector3 ePos = currentState.BackEdgePointWS + normal * style.backEdgeHeightOffset;
                float eDiameter = style.backEdgeWorldRadius * 2f;
                backEdgeRenderer.transform.SetPositionAndRotation(ePos, planeRotation);
                backEdgeRenderer.transform.localScale = new Vector3(eDiameter, eDiameter, 1f);
            }
            else if (backEdgeRenderer)
            {
                backEdgeRenderer.enabled = false;
            }

            // 4. Red segmented pullback charge line + tail dot
            UpdatePullbackLine(normal);

            // 5. Dynamic red dashed deadzone ring
            UpdateDeadzoneRing(normal, planeRotation);

            // 6. Blue segmented 1/3 prediction polyline with leading arrowhead
            UpdatePredictionRibbon(normal);
        }

        private void UpdatePullbackLine(Vector3 normal)
        {
            if (!pullbackRenderer || !pullbackMaterialInstance)
                return;

            Vector3 pullDir = Vector3.ProjectOnPlane(currentState.PullDirectionWS, normal);
            float charge = Mathf.Clamp01(currentState.ChargeRatio);
            if (charge <= 0.001f || pullDir.sqrMagnitude <= 1e-6f)
            {
                pullbackRenderer.enabled = false;
                return;
            }

            pullDir.Normalize();
            Vector3 side = Vector3.Cross(normal, pullDir).normalized;
            float lineLength = Mathf.Lerp(style.pullbackMinLength, style.pullbackMaxLength, charge);
            float halfWidth = style.pullbackRibbonHalfWidth;
            float totalQuadLength = lineLength + halfWidth * 1.4f;

            Vector3 start = currentState.ClickPointWS + normal * style.pullbackHeightOffset;

            meshVertices.Clear();
            meshUv0.Clear();
            meshTriangles.Clear();

            meshVertices.Add(start - side * halfWidth);
            meshVertices.Add(start + side * halfWidth);
            meshVertices.Add(start + pullDir * totalQuadLength - side * halfWidth);
            meshVertices.Add(start + pullDir * totalQuadLength + side * halfWidth);

            meshUv0.Add(new Vector2(0f, -halfWidth));
            meshUv0.Add(new Vector2(0f, halfWidth));
            meshUv0.Add(new Vector2(totalQuadLength, -halfWidth));
            meshUv0.Add(new Vector2(totalQuadLength, halfWidth));

            meshTriangles.Add(0);
            meshTriangles.Add(1);
            meshTriangles.Add(2);
            meshTriangles.Add(2);
            meshTriangles.Add(1);
            meshTriangles.Add(3);

            pullbackMesh.Clear();
            pullbackMesh.SetVertices(meshVertices);
            pullbackMesh.SetUVs(0, meshUv0);
            pullbackMesh.SetTriangles(meshTriangles, 0, true);

            pullbackMaterialInstance.SetFloat(LineLengthId, lineLength);
            pullbackRenderer.enabled = true;
        }

        private void UpdateDeadzoneRing(Vector3 normal, Quaternion planeRotation)
        {
            if (!deadzoneRenderer || !deadzoneMaterialInstance)
                return;

            float dzRadius = currentState.DeadzoneRadius;
            float revealLimit = dzRadius * style.deadzoneRevealFactor;
            if (dzRadius <= 1e-4f || currentState.DeadzoneDistance >= revealLimit)
            {
                deadzoneRenderer.enabled = false;
                return;
            }

            bool insideDeadzone = currentState.DeadzoneDistance <= dzRadius;
            float approachT = insideDeadzone
                ? 1f
                : 1f - Mathf.InverseLerp(dzRadius, revealLimit, currentState.DeadzoneDistance);

            float currentRingRadius = Mathf.Lerp(dzRadius * style.deadzoneMinRadiusRatio, dzRadius, approachT);
            float alpha = insideDeadzone ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(approachT * 1.35f));
            float fillAlpha = insideDeadzone ? 1f : 0f;

            Vector3 center = (currentState.HasCustomDeadzoneCenter
                ? currentState.DeadzoneCenterWS
                : currentState.ClickPointWS) + normal * style.deadzoneHeightOffset;
            float quadSize = 2f * currentRingRadius / Mathf.Max(style.deadzoneNormalizedRingRadius, 0.2f);

            deadzoneMaterialInstance.SetFloat(WorldRadiusId, currentRingRadius);
            deadzoneMaterialInstance.SetFloat(AlphaId, alpha);
            deadzoneMaterialInstance.SetFloat(FillAlphaId, fillAlpha);

            deadzoneRenderer.enabled = true;
            deadzoneRenderer.transform.SetPositionAndRotation(center, planeRotation);
            deadzoneRenderer.transform.localScale = new Vector3(quadSize, quadSize, 1f);
        }

        private void UpdatePredictionRibbon(Vector3 normal)
        {
            if (!predictionRenderer || !predictionMaterialInstance)
                return;

            IReadOnlyList<Vector3> source = currentState.PredictionPointsWS;
            if (source == null || source.Count < 2)
            {
                predictionRenderer.enabled = false;
                return;
            }

            cleanedPoints.Clear();
            cumulativeDistances.Clear();

            Vector3 heightLift = normal * style.predictionHeightOffset;
            Vector3 first = source[0] + heightLift;
            cleanedPoints.Add(first);
            cumulativeDistances.Add(0f);

            float totalLength = 0f;
            for (int i = 1; i < source.Count; i++)
            {
                Vector3 candidate = source[i] + heightLift;
                Vector3 delta = candidate - cleanedPoints[cleanedPoints.Count - 1];
                float segLen = Vector3.ProjectOnPlane(delta, normal).magnitude;
                if (segLen < 1e-4f)
                    continue;

                totalLength += delta.magnitude;
                cleanedPoints.Add(candidate);
                cumulativeDistances.Add(totalLength);
            }

            if (cleanedPoints.Count < 2 || totalLength < style.predictionMinLengthToShow)
            {
                predictionRenderer.enabled = false;
                return;
            }

            int pointCount = cleanedPoints.Count;
            float halfW = style.predictionRibbonHalfWidth;
            float arrowLen = Mathf.Min(style.predictionArrowLength, Mathf.Max(totalLength * 0.65f, 0.06f));
            float arrowHalfW = style.predictionArrowHalfWidth * (arrowLen / Mathf.Max(style.predictionArrowLength, 1e-4f));
            float bodyLength = Mathf.Max(0f, totalLength - arrowLen * (1f - style.predictionArrowOverlapRatio));

            meshVertices.Clear();
            meshUv0.Clear();
            meshUv1.Clear();
            meshTriangles.Clear();

            Vector3 lastValidDir = Vector3.forward;
            for (int i = 0; i < pointCount; i++)
            {
                Vector3 dirIn = i > 0
                    ? Vector3.ProjectOnPlane(cleanedPoints[i] - cleanedPoints[i - 1], normal)
                    : Vector3.zero;
                Vector3 dirOut = i < pointCount - 1
                    ? Vector3.ProjectOnPlane(cleanedPoints[i + 1] - cleanedPoints[i], normal)
                    : Vector3.zero;

                if (dirIn.sqrMagnitude > 1e-8f)
                    dirIn.Normalize();
                if (dirOut.sqrMagnitude > 1e-8f)
                    dirOut.Normalize();

                Vector3 tangent = (dirIn + dirOut);
                if (tangent.sqrMagnitude <= 1e-8f)
                    tangent = dirIn.sqrMagnitude > 1e-8f ? dirIn : dirOut;
                tangent.Normalize();
                lastValidDir = tangent;

                Vector3 side = Vector3.Cross(normal, tangent).normalized;
                float miterScale = 1f;
                if (i > 0 && i < pointCount - 1)
                {
                    Vector3 sideIn = Vector3.Cross(normal, dirIn).normalized;
                    float cosHalf = Mathf.Max(Vector3.Dot(side, sideIn), 0.55f);
                    miterScale = Mathf.Min(1f / cosHalf, 1.8f);
                }

                Vector3 p = cleanedPoints[i];
                float s = cumulativeDistances[i];

                meshVertices.Add(p - side * (halfW * miterScale));
                meshVertices.Add(p + side * (halfW * miterScale));
                meshUv0.Add(new Vector2(s, -halfW));
                meshUv0.Add(new Vector2(s, halfW));
                meshUv1.Add(Vector2.zero);
                meshUv1.Add(Vector2.zero);

                if (i > 0)
                {
                    int prevBase = (i - 1) * 2;
                    int currBase = i * 2;
                    meshTriangles.Add(prevBase);
                    meshTriangles.Add(prevBase + 1);
                    meshTriangles.Add(currBase);
                    meshTriangles.Add(currBase);
                    meshTriangles.Add(prevBase + 1);
                    meshTriangles.Add(currBase + 1);
                }
            }

            // Append tip arrowhead quad aligned to final trajectory tangent.
            Vector3 endPos = cleanedPoints[pointCount - 1];
            Vector3 endDir = Vector3.ProjectOnPlane(cleanedPoints[pointCount - 1] - cleanedPoints[pointCount - 2], normal);
            endDir = endDir.sqrMagnitude > 1e-8f ? endDir.normalized : lastValidDir;
            Vector3 endSide = Vector3.Cross(normal, endDir).normalized;

            // Tip inside shader sits at uv0.y = +0.72, which is +0.36 * arrowLen ahead of quad center.
            Vector3 arrowCenter = endPos - endDir * (arrowLen * 0.36f);
            float arrowHalfLen = arrowLen * 0.5f;
            int arrowBase = meshVertices.Count;

            meshVertices.Add(arrowCenter - endDir * arrowHalfLen - endSide * arrowHalfW);
            meshVertices.Add(arrowCenter - endDir * arrowHalfLen + endSide * arrowHalfW);
            meshVertices.Add(arrowCenter + endDir * arrowHalfLen - endSide * arrowHalfW);
            meshVertices.Add(arrowCenter + endDir * arrowHalfLen + endSide * arrowHalfW);

            meshUv0.Add(new Vector2(-1f, -1f));
            meshUv0.Add(new Vector2(1f, -1f));
            meshUv0.Add(new Vector2(-1f, 1f));
            meshUv0.Add(new Vector2(1f, 1f));

            var arrowTag = new Vector2(1f, 0f);
            meshUv1.Add(arrowTag);
            meshUv1.Add(arrowTag);
            meshUv1.Add(arrowTag);
            meshUv1.Add(arrowTag);

            meshTriangles.Add(arrowBase);
            meshTriangles.Add(arrowBase + 1);
            meshTriangles.Add(arrowBase + 2);
            meshTriangles.Add(arrowBase + 2);
            meshTriangles.Add(arrowBase + 1);
            meshTriangles.Add(arrowBase + 3);

            predictionMesh.Clear();
            predictionMesh.SetVertices(meshVertices);
            predictionMesh.SetUVs(0, meshUv0);
            predictionMesh.SetUVs(1, meshUv1);
            predictionMesh.SetTriangles(meshTriangles, 0, true);

            predictionMaterialInstance.SetFloat(BodyLengthId, bodyLength);
            predictionRenderer.enabled = true;
        }

        private void EnsureRigInitialized()
        {
            if (!rigRoot)
            {
                rigRoot = new GameObject($"_CoinDragVisualRig ({name})")
                {
                    hideFlags = HideFlags.DontSave
                };
                Scene targetScene = gameObject.scene;
                if (targetScene.IsValid())
                    SceneManager.MoveGameObjectToScene(rigRoot, targetScene);
                rigRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                rigRoot.transform.localScale = Vector3.one;
            }

            if (!unitQuadMesh)
                unitQuadMesh = BuildUnitQuadMesh();

            if (!pullbackMesh)
            {
                pullbackMesh = new Mesh { name = "CoinDragPullbackMesh" };
                pullbackMesh.MarkDynamic();
            }

            if (!predictionMesh)
            {
                predictionMesh = new Mesh { name = "CoinDragPredictionMesh" };
                predictionMesh.MarkDynamic();
            }

            if (!selectionRenderer)
                CreateRendererNode("01_SelectionRing", unitQuadMesh, 10, out selectionFilter, out selectionRenderer);
            if (!deadzoneRenderer)
                CreateRendererNode("05_DeadzoneRing", unitQuadMesh, 12, out deadzoneFilter, out deadzoneRenderer);
            if (!predictionRenderer)
                CreateRendererNode("06_PredictionRibbon", predictionMesh, 14, out predictionFilter, out predictionRenderer);
            if (!pullbackRenderer)
                CreateRendererNode("04_PullbackLine", pullbackMesh, 20, out pullbackFilter, out pullbackRenderer);
            if (!backEdgeRenderer)
                CreateRendererNode("03_BackEdgeMarker", unitQuadMesh, 28, out backEdgeFilter, out backEdgeRenderer);
            if (!clickPointRenderer)
                CreateRendererNode("02_ClickPointP", unitQuadMesh, 30, out clickPointFilter, out clickPointRenderer);

            if (!selectionMaterialInstance && style)
                RebuildMaterialInstances();
        }

        private void CreateRendererNode(string nodeName, Mesh mesh, int sortingOrder, out MeshFilter filter, out MeshRenderer renderer)
        {
            var go = new GameObject(nodeName)
            {
                hideFlags = HideFlags.DontSave,
                layer = (targetCoin ? targetCoin.gameObject : gameObject).layer
            };
            go.transform.SetParent(rigRoot.transform, false);

            filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderer.sortingOrder = sortingOrder;
        }

        private void RebuildMaterialInstances()
        {
            DestroySafe(selectionMaterialInstance);
            DestroySafe(clickPointMaterialInstance);
            DestroySafe(backEdgeMaterialInstance);
            DestroySafe(pullbackMaterialInstance);
            DestroySafe(deadzoneMaterialInstance);
            DestroySafe(predictionMaterialInstance);

            selectionMaterialInstance = CloneMaterial(style ? style.selectionRingMaterial : null);
            clickPointMaterialInstance = CloneMaterial(style ? style.clickPointMaterial : null);
            backEdgeMaterialInstance = CloneMaterial(style ? style.backEdgeMarkerMaterial : null);
            pullbackMaterialInstance = CloneMaterial(style ? style.pullbackLineMaterial : null);
            deadzoneMaterialInstance = CloneMaterial(style ? style.deadzoneRingMaterial : null);
            predictionMaterialInstance = CloneMaterial(style ? style.predictionRibbonMaterial : null);

            if (selectionRenderer) selectionRenderer.sharedMaterial = selectionMaterialInstance;
            if (clickPointRenderer) clickPointRenderer.sharedMaterial = clickPointMaterialInstance;
            if (backEdgeRenderer) backEdgeRenderer.sharedMaterial = backEdgeMaterialInstance;
            if (pullbackRenderer) pullbackRenderer.sharedMaterial = pullbackMaterialInstance;
            if (deadzoneRenderer) deadzoneRenderer.sharedMaterial = deadzoneMaterialInstance;
            if (predictionRenderer) predictionRenderer.sharedMaterial = predictionMaterialInstance;
        }

        private void HideAllRenderers()
        {
            if (selectionRenderer) selectionRenderer.enabled = false;
            SetNonSelectionRenderersEnabled(false);
        }

        private void SetNonSelectionRenderersEnabled(bool enabledState)
        {
            if (clickPointRenderer) clickPointRenderer.enabled = enabledState;
            if (backEdgeRenderer) backEdgeRenderer.enabled = enabledState;
            if (pullbackRenderer) pullbackRenderer.enabled = enabledState;
            if (deadzoneRenderer) deadzoneRenderer.enabled = enabledState;
            if (predictionRenderer) predictionRenderer.enabled = enabledState;
        }

        private void ResolveCoinGeometry(Transform coinTransform, out float radius, out float halfHeight)
        {
            if (hasCachedGeometry)
            {
                radius = cachedRadius;
                halfHeight = cachedHalfHeight;
                return;
            }

            radius = style.defaultCoinRadius;
            halfHeight = style.defaultCoinHalfHeight;

            if (autoMeasureCoinGeometry && coinTransform)
            {
                if (coinTransform.TryGetComponent<Collider>(out Collider col) && col.bounds.size.sqrMagnitude > 1e-6f)
                {
                    Vector3 ext = col.bounds.extents;
                    radius = Mathf.Max(ext.x, ext.z);
                    halfHeight = Mathf.Max(ext.y, 0.005f);
                }
                else
                {
                    Renderer[] renderers = coinTransform.GetComponentsInChildren<Renderer>(false);
                    if (renderers.Length > 0)
                    {
                        Bounds combined = renderers[0].bounds;
                        for (int i = 1; i < renderers.Length; i++)
                            combined.Encapsulate(renderers[i].bounds);

                        if (combined.size.sqrMagnitude > 1e-6f)
                        {
                            radius = Mathf.Max(combined.extents.x, combined.extents.z);
                            halfHeight = Mathf.Max(combined.extents.y, 0.005f);
                        }
                    }
                }
            }

            cachedRadius = Mathf.Max(radius, 0.05f);
            cachedHalfHeight = Mathf.Max(halfHeight, 0.005f);
            hasCachedGeometry = true;
            radius = cachedRadius;
            halfHeight = cachedHalfHeight;
        }

        private static Material CloneMaterial(Material source)
        {
            if (!source)
                return null;
            return new Material(source)
            {
                name = source.name + " (Instance)",
                hideFlags = HideFlags.DontSave
            };
        }

        private static Vector3 ProjectPointOntoPlane(Vector3 point, Vector3 planePoint, Vector3 planeNormal)
        {
            float distance = Vector3.Dot(point - planePoint, planeNormal);
            return point - planeNormal * distance;
        }

        private static void BuildPlaneBasis(Vector3 normal, out Vector3 tangent, out Vector3 bitangent)
        {
            Vector3 reference = Mathf.Abs(Vector3.Dot(normal, Vector3.forward)) < 0.95f
                ? Vector3.forward
                : Vector3.right;
            tangent = Vector3.Cross(reference, normal).normalized;
            bitangent = Vector3.Cross(normal, tangent).normalized;
        }

        private static Mesh BuildUnitQuadMesh()
        {
            var mesh = new Mesh { name = "CoinDragUnitQuad" };
            mesh.SetVertices(new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f)
            });
            mesh.SetUVs(0, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            });
            mesh.SetTriangles(new[] { 0, 2, 1, 2, 3, 1 }, 0, true);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static void DestroySafe(Object obj)
        {
            if (!obj)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
