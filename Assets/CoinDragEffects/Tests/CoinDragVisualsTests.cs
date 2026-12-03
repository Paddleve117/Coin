using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Coin.DragEffects.Tests
{
    public sealed class CoinDragVisualsTests
    {
        private GameObject coinGo;
        private CoinDragVisuals visuals;
        private CoinDragVisualStyle style;

        [SetUp]
        public void SetUp()
        {
            style = AssetDatabase.LoadAssetAtPath<CoinDragVisualStyle>(
                "Assets/CoinDragEffects/Settings/DefaultCoinDragVisualStyle.asset");
            Assert.IsNotNull(style, "DefaultCoinDragVisualStyle.asset must exist.");

            coinGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coinGo.transform.position = new Vector3(0f, 0.09f, 0f);
            coinGo.transform.localScale = new Vector3(0.92f, 0.09f, 0.92f);

            visuals = coinGo.AddComponent<CoinDragVisuals>();
            visuals.Style = style;
        }

        [TearDown]
        public void TearDown()
        {
            if (coinGo)
                Object.DestroyImmediate(coinGo);
        }

        [Test]
        public void ShadersAndPackageAssetsAreValid()
        {
            Assert.IsNotNull(style.selectionRingMaterial);
            Assert.IsNotNull(style.clickPointMaterial);
            Assert.IsNotNull(style.backEdgeMarkerMaterial);
            Assert.IsNotNull(style.pullbackLineMaterial);
            Assert.IsNotNull(style.deadzoneRingMaterial);
            Assert.IsNotNull(style.predictionRibbonMaterial);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CoinDragEffects/Prefabs/CoinDragVisuals.prefab");
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(prefab.GetComponent<CoinDragVisuals>());
        }

        [Test]
        public void SelectionOnlyShowsSelectionRing()
        {
            visuals.ApplyState(new CoinDragCueState
            {
                IsSelected = true,
                IsDragging = false,
                CoinCenterWS = coinGo.transform.position,
                CoinRadius = 0.46f
            });

            Assert.IsTrue(GetRenderer("selectionRenderer").enabled);
            Assert.IsFalse(GetRenderer("clickPointRenderer").enabled);
            Assert.IsFalse(GetRenderer("backEdgeRenderer").enabled);
            Assert.IsFalse(GetRenderer("pullbackRenderer").enabled);
            Assert.IsFalse(GetRenderer("deadzoneRenderer").enabled);
            Assert.IsFalse(GetRenderer("predictionRenderer").enabled);
        }

        [Test]
        public void DeadzoneRingGrowsTowardMaxRadiusAsCursorApproachesCenter()
        {
            Vector3 clickP = new Vector3(-0.15f, 0.18f, -0.05f);
            float dzRadius = 0.34f;

            visuals.ApplyState(new CoinDragCueState
            {
                IsSelected = true,
                IsDragging = true,
                CoinCenterWS = coinGo.transform.position,
                ClickPointWS = clickP,
                DeadzoneRadius = dzRadius,
                DeadzoneDistance = 0.72f
            });
            float farScale = GetRenderer("deadzoneRenderer").transform.localScale.x;
            Assert.IsTrue(GetRenderer("deadzoneRenderer").enabled);

            visuals.ApplyState(new CoinDragCueState
            {
                IsSelected = true,
                IsDragging = true,
                CoinCenterWS = coinGo.transform.position,
                ClickPointWS = clickP,
                DeadzoneRadius = dzRadius,
                DeadzoneDistance = 0.45f
            });
            float nearScale = GetRenderer("deadzoneRenderer").transform.localScale.x;
            Assert.Greater(nearScale, farScale);

            visuals.ApplyState(new CoinDragCueState
            {
                IsSelected = true,
                IsDragging = true,
                CoinCenterWS = coinGo.transform.position,
                ClickPointWS = clickP,
                DeadzoneRadius = dzRadius,
                DeadzoneDistance = 0.10f
            });
            float insideScale = GetRenderer("deadzoneRenderer").transform.localScale.x;
            Assert.GreaterOrEqual(insideScale, nearScale);
            float expectedMaxDiameter = 2f * dzRadius / style.deadzoneNormalizedRingRadius;
            Assert.AreEqual(expectedMaxDiameter, insideScale, 1e-4f);
            Assert.IsFalse(GetRenderer("pullbackRenderer").enabled);
            Assert.IsFalse(GetRenderer("predictionRenderer").enabled);
        }

        [Test]
        public void OutsideDeadzoneRendersAllSixCuesAndClearsCleanly()
        {
            var arc = new List<Vector3>
            {
                new Vector3(0f, 0.01f, 0.48f),
                new Vector3(0.05f, 0.01f, 1.0f),
                new Vector3(0.18f, 0.01f, 1.6f)
            };

            visuals.ApplyState(new CoinDragCueState
            {
                IsSelected = true,
                IsDragging = true,
                CoinCenterWS = coinGo.transform.position,
                CoinRadius = 0.46f,
                ClickPointWS = new Vector3(-0.18f, 0.18f, -0.05f),
                BackEdgePointWS = new Vector3(-0.28f, 0.18f, -0.36f),
                HasBackEdgePoint = true,
                PullDirectionWS = new Vector3(-0.25f, 0f, -0.97f).normalized,
                ChargeRatio = 0.65f,
                DeadzoneRadius = 0.34f,
                DeadzoneDistance = 0.56f,
                PredictionPointsWS = arc
            });

            Assert.IsTrue(GetRenderer("selectionRenderer").enabled);
            Assert.IsTrue(GetRenderer("clickPointRenderer").enabled);
            Assert.IsTrue(GetRenderer("backEdgeRenderer").enabled);
            Assert.IsTrue(GetRenderer("pullbackRenderer").enabled);
            Assert.IsTrue(GetRenderer("deadzoneRenderer").enabled);
            Assert.IsTrue(GetRenderer("predictionRenderer").enabled);

            var predMesh = GetField<MeshFilter>("predictionFilter").sharedMesh;
            Assert.Greater(predMesh.vertexCount, 6);

            visuals.Clear();
            Assert.IsFalse(GetRenderer("selectionRenderer").enabled);
            Assert.IsFalse(GetRenderer("predictionRenderer").enabled);
        }

        private MeshRenderer GetRenderer(string fieldName) => GetField<MeshRenderer>(fieldName);

        private T GetField<T>(string fieldName) where T : class
        {
            var field = typeof(CoinDragVisuals).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Missing private field {fieldName}");
            return field.GetValue(visuals) as T;
        }
    }
}
