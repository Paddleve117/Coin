using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CoinFlick.Map.Editor
{
    internal sealed class CoinMapToolWindow : EditorWindow
    {
        private const string SamplePrefab = "Assets/Scripts/117WS/Map/Tiles/CoinTile_Sandbox.prefab";
        private CoinMapRoot map;
        private CoinMapFloor floor;
        private GameObject prefab;
        private int turns;
        private bool editProps;
        private GameObject propPrefab;
        private Vector3 propEuler;
        private float propHeight;
        private MapToolMode mode;
        private CoinMapSceneTool tool;
        private string status;
        private bool error;

        [MenuItem("Tools/Coin Map Tool")]
        private static void Open() => GetWindow<CoinMapToolWindow>("Coin Map Tool");

        private void OnEnable()
        {
            tool = new CoinMapSceneTool(Report, SyncDroppedPrefab, SyncRotation);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SamplePrefab);
            PickFromHierarchy();
            if (map == null)
            {
                var maps = Object.FindObjectsByType<CoinMapRoot>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (maps.Length == 1) SetMap(maps[0]);
            }
            EditorSceneManager.activeSceneChangedInEditMode += HandleSceneChange;
            EditorApplication.playModeStateChanged += HandlePlayChange;
        }

        private void OnDisable()
        {
            EditorSceneManager.activeSceneChangedInEditMode -= HandleSceneChange;
            EditorApplication.playModeStateChanged -= HandlePlayChange;
            tool?.Dispose();
            tool = null;
        }

        private void HandleSceneChange(Scene _, Scene next)
        {
            if (map != null && map.gameObject.scene != next) SetMap(null);
            UpdateTool(false);
        }

        private void HandlePlayChange(PlayModeStateChange _) => UpdateTool(false);

        private void OnGUI()
        {
            if (tool == null) return;
            EditorGUILayout.LabelField("Map Editing", EditorStyles.boldLabel);
            CoinMapSceneTool.DrawPlacementBadge(EditorGUILayout.GetControlRect(false, 26f), tool.Badge);
            var nextMap = (CoinMapRoot)EditorGUILayout.ObjectField("Map", map, typeof(CoinMapRoot), true);
            if (nextMap != map) SetMap(nextMap);
            if (GUILayout.Button("Use Hierarchy Selection")) PickFromHierarchy();

            var floors = map == null ? System.Array.Empty<CoinMapFloor>() : map.EnumerateFloors()
                .Where(f => f != null && f.isActiveAndEnabled && map.TryGetFloor(f.FloorIndex, out var unique) && unique == f)
                .OrderBy(f => f.FloorIndex).ToArray();
            int index = System.Array.IndexOf(floors, floor);
            if (floor != null && index < 0) { floor = null; UpdateTool(false); }
            var options = new[] { "— Select a floor —" }.Concat(floors.Select(f => $"{f.FloorIndex}: {f.name}")).ToArray();
            var picked = EditorGUILayout.Popup("Floor", index + 1, options) - 1;
            if (picked != index) { floor = picked < 0 ? null : floors[picked]; UpdateTool(tool.Armed); }

            bool nextCategory = GUILayout.Toolbar(editProps ? 1 : 0, new[] { "Tiles", "Props" }) == 1;
            if (nextCategory != editProps) { editProps = nextCategory; UpdateTool(tool.Armed); }
            int nextMode = GUILayout.Toolbar((int)mode, new[] { "Place", "Select / Move" });
            if (nextMode != (int)mode) { mode = (MapToolMode)nextMode; UpdateTool(tool.Armed); }
            if (editProps)
            {
                var asset = (GameObject)EditorGUILayout.ObjectField("Prop Prefab", propPrefab, typeof(GameObject), false);
                float height = EditorGUILayout.FloatField("Height Above Floor", propHeight);
                var euler = EditorGUILayout.Vector3Field("Local Rotation (°)", propEuler);
                if (asset != propPrefab || height != propHeight || euler != propEuler)
                { propPrefab = asset; propHeight = height; propEuler = euler; UpdateTool(tool.Armed); }
            }
            else
            {
                var nextPrefab = (GameObject)EditorGUILayout.ObjectField("Tile Prefab", prefab, typeof(GameObject), false);
                if (nextPrefab != prefab) { prefab = nextPrefab; UpdateTool(tool.Armed); }
                int nextTurns = EditorGUILayout.Popup("Rotation", turns, new[] { "0°", "90°", "180°", "270°" });
                if (nextTurns != turns) { turns = nextTurns; UpdateTool(tool.Armed); }
            }

            using (new EditorGUI.DisabledScope(floor == null))
                if (GUILayout.Button("Frame Floor")) SceneView.lastActiveSceneView?.LookAt(
                    floor.transform.position, Quaternion.Euler(55f, 35f, 0f), .28f, false);

            using (new EditorGUI.DisabledScope(!CanArm()))
                if (GUILayout.Button(tool.Armed ? "Pause Placement" : "Start Placement"))
                {
                    UpdateTool(!tool.Armed);
                    Report(tool.Armed ? "Map editing active. Move over the Scene view." : "Placement paused.", false);
                }

            EditorGUILayout.HelpBox(editProps
                ? "Choose a Prop Prefab, then click in Scene to place. Mouse wheel: yaw 15°. Select / Move (or Shift) to move props. Esc pauses."
                : mode == MapToolMode.Place
                    ? "Click or drag in Scene to place one tile. Mouse wheel: turn 90°. Hold Shift to select / move. Esc pauses."
                    : "Drag from an empty cell to box-select. Drag any selected tile to move the group. Esc pauses.", MessageType.Info);
            EditorGUILayout.LabelField("When active, drop a tile or prop Prefab from Project in either tab.", EditorStyles.wordWrappedMiniLabel);
            DrawBakeControls(floors);
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, error ? MessageType.Warning : MessageType.None);
        }

        private bool CanArm() => floor != null && !EditorApplication.isPlayingOrWillChangePlaymode;
        private void UpdateTool(bool armed)
        {
            if (editProps) tool?.ConfigureProps(floor, propPrefab, propHeight, propEuler, mode, armed && CanArm());
            else tool?.Configure(floor, prefab, turns, mode, armed && CanArm());
        }

        private void DrawBakeControls(CoinMapFloor[] floors)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Floor Collision", EditorStyles.boldLabel);
            if (floor != null)
            {
                var bakeState = CoinFloorCollisionBakeService.GetStatus(floor, out var detail);
                EditorGUILayout.LabelField(new GUIContent("Status"), new GUIContent(bakeState.ToString(), detail));
            }
            using (new EditorGUI.DisabledScope(floor == null || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button("Bake Floor Collision"))
                {
                    bool ok = CoinFloorCollisionBakeService.Bake(floor, out var message);
                    Report(message, !ok);
                }
                if (GUILayout.Button("Clear Floor Bake"))
                {
                    bool ok = CoinFloorCollisionBakeService.Clear(floor, out var message);
                    Report(message, !ok);
                }
            }
            using (new EditorGUI.DisabledScope(floors.Length == 0 || EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("Bake Map Collision"))
                {
                    bool failed = false;
                    var statuses = new System.Collections.Generic.List<string>();
                    foreach (var target in floors)
                    {
                        failed |= !CoinFloorCollisionBakeService.Bake(target, out var message);
                        statuses.Add($"Floor {target.FloorIndex}: {message}");
                    }
                    Report(string.Join("\n", statuses), failed);
                }
        }

        private void SetMap(CoinMapRoot candidate)
        {
            map = candidate != null && !EditorUtility.IsPersistent(candidate) ? candidate : null;
            var floors = map?.EnumerateFloors().Where(f => f.isActiveAndEnabled && f.FloorIndex >= 0).Take(2).ToArray();
            floor = floors?.Length == 1 ? floors[0] : null;
            UpdateTool(false);
        }

        private void PickFromHierarchy()
        {
            var selected = Selection.activeGameObject;
            if (selected == null || EditorUtility.IsPersistent(selected)) return;
            var selectedMap = selected.GetComponentInParent<CoinMapRoot>();
            var selectedFloor = selected.GetComponentInParent<CoinMapFloor>();
            SetMap(selectedMap);
            if (selectedFloor != null && selectedFloor.Root == map && map != null)
            {
                floor = selectedFloor;
                UpdateTool(false);
            }
        }

        private void SyncRotation(int nextTurns, Vector3 nextPropEuler)
        {
            turns = nextTurns;
            propEuler = nextPropEuler;
            Repaint();
        }

        private void SyncDroppedPrefab(GameObject placedPrefab)
        {
            editProps = CoinMapSceneTool.GetPrefabKind(placedPrefab) == MapPrefabKind.Prop;
            if (editProps) propPrefab = placedPrefab; else prefab = placedPrefab;
            mode = MapToolMode.Place;
            Repaint();
        }

        private void Report(string message, bool isError)
        {
            status = message;
            error = isError;
            Repaint();
        }
    }
}
