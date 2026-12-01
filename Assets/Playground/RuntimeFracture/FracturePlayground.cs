using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Coin.Playground.Fracture
{
    [DefaultExecutionOrder(200)]
    public sealed class FracturePlayground : MonoBehaviour
    {
        public const float LaneSpacing = 1.56f;
        internal const float Step = 0.01f;
        internal const float StrongSpeed = 11.4f;

        [SerializeField] private FractureWorld world;
        [SerializeField] private BreakableBody glassTemplate;
        [SerializeField] private BreakableBody ceramicTemplate;
        [Tooltip("Leave empty to use the scene's active MainCamera.")]
        [SerializeField] private Camera benchCamera;
        [Tooltip("Use the host scene's physics clock for keyboard-driven playback.")]
        [SerializeField] private bool useScenePhysics;
        [SerializeField] private Material ramMaterial;
        [SerializeField] private PhysicsMaterial contactMaterial;

        private readonly Vector3[] impactPoints = new Vector3[12];
        private readonly float[] impactTimes = new float[12];
        private int impactCursor;
        private Transform trial;
        private long frameTick;
        private float accumulatedTime;
        private double physicsMs;
        private int physicsSteps;
        private int totalBroken;
        private int totalShards;
        private SimulationMode priorSimulation;
        private bool drivesPhysics;
        private Action launch;
        private int waitingFrames;
        private bool automatic;
        private GUIStyle titleStyle;
        private GUIStyle detailStyle;
        private GUIStyle markerStyle;

        internal string CaseName { get; private set; } = "Idle";
        internal FractureEvidence Evidence { get; private set; }
        internal FractureWorld World => world;
        internal FractureMaterial GlassSettings => glassTemplate.Response;
        internal Camera SceneCamera => benchCamera && benchCamera.isActiveAndEnabled ? benchCamera : Camera.main;
        private bool BenchVisible => !benchCamera || benchCamera.isActiveAndEnabled;

        private void Start()
        {
            string[] args = Environment.GetCommandLineArgs();
            int benchmark = Array.IndexOf(args, "-fracture-verify");
            automatic = benchmark >= 0 || Array.IndexOf(args, "-fracture-film") >= 0;
            drivesPhysics = !useScenePhysics || benchmark >= 0;
            if (drivesPhysics)
            {
                priorSimulation = Physics.simulationMode;
                Physics.simulationMode = SimulationMode.Script;
            }

            world.ImpactThresholdReached += OnImpact;
            world.Completed += OnBreak;
            if (benchmark >= 0)
            {
                if (benchmark + 1 >= args.Length)
                    throw new ArgumentException("-fracture-verify needs an output directory.");
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                Evidence = new FractureEvidence(this, args[benchmark + 1]);
                StartCoroutine(Evidence.Run());
            }
            else if (automatic)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 60;
                StartCoroutine(Film());
            }
            else
            {
                PrepareWall("01   SINGLE COIN", 1, StrongSpeed, 0, false);
                launch = null;
            }
        }

        private void OnDestroy()
        {
            if (drivesPhysics && Physics.simulationMode == SimulationMode.Script)
                Physics.simulationMode = priorSimulation;
            if (world)
            {
                world.ImpactThresholdReached -= OnImpact;
                world.Completed -= OnBreak;
            }
        }

        private void OnImpact(FractureImpact hit)
        {
            int slot = impactCursor++ % impactPoints.Length;
            impactPoints[slot] = hit.Point + 0.03f * hit.Normal;
            impactTimes[slot] = Time.unscaledTime + 0.23f;
            Evidence?.NoteImpact(hit);
        }

        private void OnBreak(FractureResult result)
        {
            totalBroken++;
            totalShards += result.Shards.Length;
            Evidence?.NoteResult(result);
        }

        private void Update()
        {
            long now = Stopwatch.GetTimestamp();
            if (frameTick != 0)
                Evidence?.FinishFrame((now - frameTick) * 1000.0 / Stopwatch.Frequency);
            frameTick = now;

            if (!automatic && BenchVisible)
                HandleInput();

            if (launch != null && waitingFrames-- <= 0)
            {
                Action action = launch;
                launch = null;
                action();
            }

            if (!drivesPhysics)
                return;

            accumulatedTime = Mathf.Min(accumulatedTime + Time.deltaTime, 0.05f);
            physicsSteps = 0;
            long physicsTick = Stopwatch.GetTimestamp();
            world.PreparePhysicsStep();
            while (accumulatedTime >= Step)
            {
                if (physicsSteps > 0)
                    world.PreparePhysicsStep();
                Physics.Simulate(Step);
                accumulatedTime -= Step;
                physicsSteps++;
            }
            physicsMs = physicsSteps > 0 ? FractureWorld.MillisecondsSince(physicsTick) : 0;
        }

        private void LateUpdate()
        {
            Evidence?.SampleFrame(physicsMs, physicsSteps);
        }

        private void HandleInput()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;
            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)
                PrepareWall("01   SINGLE COIN", 1, StrongSpeed, 0, false);
            if (keyboard.digit2Key.wasPressedThisFrame)
                PrepareWall("02   FIVE COINS", 5, StrongSpeed, 0, false);
            if (keyboard.digit3Key.wasPressedThisFrame)
                PreparePassive("03   CERAMIC BILLET", true, 0.15f, 13f);
            if (keyboard.digit4Key.wasPressedThisFrame)
                StartCoroutine(DemoDamage());
            if (!useScenePhysics && keyboard.escapeKey.wasPressedThisFrame)
                Application.Quit();
        }

        internal void ResetTrial(string label)
        {
            StopTrackedVisual();
            if (trial)
            {
                trial.gameObject.SetActive(false);
                Destroy(trial.gameObject);
            }
            trial = new GameObject("Current trial").transform;
            trial.SetParent(transform, false);
            CaseName = label;
            launch = null;
            totalBroken = totalShards = 0;
        }

        private void StopTrackedVisual()
        {
            Array.Clear(impactTimes, 0, impactTimes.Length);
        }

        internal BreakableBody[] PrepareWall(string label, int count, float speed, float offset, bool ceramic)
        {
            ResetTrial(label);
            var bodies = new BreakableBody[count];
            for (int i = 0; i < count; i++)
                bodies[i] = Spawn(ceramic, new Vector3((i - (count - 1) * 0.5f) * LaneSpacing + offset, 0.55f, speed < 5f ? -0.28f : -1.50f));

            waitingFrames = 2;
            launch = () =>
            {
                foreach (BreakableBody item in bodies)
                {
                    Rigidbody rigid = item.GetComponent<Rigidbody>();
                    rigid.useGravity = true;
                    rigid.linearVelocity = transform.forward * speed;
                }
            };
            return bodies;
        }

        internal BreakableBody PreparePassive(string label, bool ceramic, float offset, float speed)
        {
            ResetTrial(label);
            BreakableBody target = Spawn(ceramic, new Vector3(0, 0.55f, -0.20f));
            waitingFrames = 2;
            launch = () => Ram(target, offset, speed);
            return target;
        }

        internal Rigidbody Ram(BreakableBody target, float offset, float speed)
        {
            Rigidbody targetBody = target.GetComponent<Rigidbody>();
            Vector3 point = targetBody.worldCenterOfMass + transform.TransformDirection(new Vector3(offset, 0, -1.15f));
            var ram = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ram.name = "Striker";
            ram.transform.SetParent(trial, false);
            ram.transform.SetPositionAndRotation(point, Quaternion.identity);
            ram.transform.localScale = Vector3.one * 0.23f;
            ram.GetComponent<MeshRenderer>().sharedMaterial = ramMaterial;
            var collider = ram.GetComponent<Collider>();
            collider.contactOffset = 0.002f;
            collider.sharedMaterial = contactMaterial;
            Rigidbody rigid = ram.AddComponent<Rigidbody>();
            rigid.useGravity = false;
            rigid.mass = 1.35f;
            rigid.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rigid.linearVelocity = transform.forward * speed;
            return rigid;
        }

        private BreakableBody Spawn(bool ceramic, Vector3 point)
        {
            BreakableBody template = ceramic ? ceramicTemplate : glassTemplate;
            BreakableBody result = Instantiate(template, transform.TransformPoint(point), transform.rotation, trial);
            result.name = template.name;
            return result;
        }

        internal BreakableBody PrepareDamage()
        {
            ResetTrial("04   LOCAL DAMAGE");
            return Spawn(false, new Vector3(0, 0.53f, 0.27f));
        }

        internal IEnumerator TapWall(BreakableBody item, float x, float speed, float yaw = 0)
        {
            if (!item)
                yield break;

            Rigidbody rigid = item.GetComponent<Rigidbody>();
            rigid.position = transform.TransformPoint(new Vector3(x, 0.53f, 0.12f));
            rigid.rotation = transform.rotation * Quaternion.Euler(0, yaw, 0);
            rigid.angularVelocity = Vector3.zero;
            rigid.linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.035f);
            if (!rigid || !rigid.gameObject.activeInHierarchy)
                yield break;
            rigid.linearVelocity = transform.forward * speed;
            yield return new WaitForSeconds(0.45f);
        }

        private IEnumerator DemoDamage()
        {
            BreakableBody item = PrepareDamage();
            for (int tap = 0; tap < 4 && item && item.gameObject.activeInHierarchy; tap++)
                yield return TapWall(item, 0, 2.10f);
        }

        private IEnumerator Film()
        {
            PrepareWall("01   SINGLE GLASS COIN", 1, StrongSpeed, 0, false);
            launch = null;
            yield return new WaitForSecondsRealtime(2.4f);
            PrepareWall("01   SINGLE GLASS COIN", 1, StrongSpeed, 0, false);
            yield return new WaitForSecondsRealtime(2.7f);
            PrepareWall("02   FIVE COINS / SAME PHYSICS STEP", 5, StrongSpeed, 0, false);
            waitingFrames = 47;
            yield return new WaitForSecondsRealtime(3.7f);
            PreparePassive("03   CERAMIC BILLET / STRIKER", true, 0.15f, 13f);
            waitingFrames = 43;
            yield return new WaitForSecondsRealtime(3.2f);
            yield return DemoDamage();
            yield return new WaitForSecondsRealtime(3.5f);
            Application.Quit();
        }

        private void OnGUI()
        {
            if (!BenchVisible)
                return;

            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 33, fontStyle = FontStyle.Bold };
                detailStyle = new GUIStyle(GUI.skin.label) { fontSize = 19 };
                markerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 29, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold
                };
            }

            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * (Screen.height / 1080f));
            GUI.color = new Color(0.62f, 0.90f, 0.84f);
            GUI.Label(new Rect(75, 47, 850, 30), "COIN   /   PHYSICS PLAYGROUND", detailStyle);
            GUI.color = Color.white;
            GUI.Label(new Rect(74, 76, 1150, 53), CaseName, titleStyle);
            GUI.color = new Color(0.72f, 0.81f, 0.85f);
            GUI.Label(new Rect(76, 129, 1000, 33), $"Fractures  {totalBroken}      Generated  {totalShards}      Active  {world.ActiveFragments}", detailStyle);
            GUI.Label(new Rect(76, 1006, 1600, 35), "1  Single coin     2  Five coins     3  Ceramic impact     4  Repeated local hits", detailStyle);
            DrawImpactMarkers();
            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
        }

        private void DrawImpactMarkers()
        {
            Camera camera = SceneCamera;
            if (!camera)
                return;

            GUI.color = new Color(1f, 0.63f, 0.24f);
            for (int i = 0; i < impactPoints.Length; i++)
            {
                if (impactTimes[i] <= Time.unscaledTime)
                    continue;
                Vector3 point = camera.WorldToScreenPoint(impactPoints[i]) * (1080f / Screen.height);
                if (point.z > 0)
                    GUI.Label(new Rect(point.x - 20, 1080 - point.y - 25, 40, 50), "+", markerStyle);
            }
        }
    }
}
