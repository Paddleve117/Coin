using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Coin.Playground.Fracture
{
    internal sealed class FractureEvidence
    {
        private readonly FracturePlayground demo;
        private readonly string directory;
        private readonly List<FrameSample> frames = new List<FrameSample>(8192);
        private readonly List<string> checks = new List<string>();
        private readonly List<string> impactRows = new List<string>();
        private readonly List<string> resultRows = new List<string>();
        private readonly List<FractureImpact> hits = new List<FractureImpact>();
        private readonly List<FractureResult> results = new List<FractureResult>();
        private bool collect;
        private bool pending;
        private bool pass = true;
        private int checkedResults;
        private int maxActive;
        private float maxMassError;
        private float maxLinearError;
        private float maxAngularError;
        private int latestReadyDelay;

        private struct FrameSample
        {
            internal string Case;
            internal int Frame;
            internal int Steps;
            internal double PhysicsMs;
            internal int Active;
            internal FractureWorld.FrameWork Work;
        }

        internal FractureEvidence(FracturePlayground demo, string directory)
        {
            this.demo = demo;
            this.directory = directory;
        }

        internal void SampleFrame(double physicsMs, int steps)
        {
            if (!collect)
                return;

            frames.Add(new FrameSample
            {
                Case = demo.CaseName,
                Frame = Time.frameCount,
                PhysicsMs = physicsMs,
                Steps = steps,
                Active = demo.World.ActiveFragments,
                Work = demo.World.Work
            });
            pending = true;
        }

        private readonly List<double> frameDurations = new List<double>(8192);

        internal void FinishFrame(double milliseconds)
        {
            if (!pending)
                return;
            frameDurations.Add(milliseconds);
            pending = false;
        }

        internal void NoteImpact(FractureImpact hit)
        {
            hits.Add(hit);
            string name = hit.Source.name;
            Vector3 local = hit.LocalPoint;
            impactRows.Add(FormattableString.Invariant(
                $"{demo.CaseName},{name},{hit.Frame},{hit.Severity:F6},{hit.NormalImpulse:F6},{local.x:F6},{local.y:F6},{local.z:F6},{hit.Normal.x:F6},{hit.Normal.y:F6},{hit.Normal.z:F6},{hit.Impulse.x:F6},{hit.Impulse.y:F6},{hit.Impulse.z:F6}"));
        }

        internal void NoteResult(FractureResult result)
        {
            results.Add(result);
            FractureMomentum.Error error = result.Error;
            int delay = result.ReadyFrame - result.Impact.Frame;
            resultRows.Add(FormattableString.Invariant(
                $"{demo.CaseName},{result.Name},{result.Impact.Frame},{result.ReadyFrame},{delay},{result.Depth},{result.Shards.Length},{result.Distribution},{error.Mass:G9},{error.Linear:G9},{error.Angular:G9},{error.SourceLinear:G9},{error.SourceAngular:G9}"));
            checkedResults++;
            maxActive = Mathf.Max(maxActive, demo.World.ActiveFragments);
            maxMassError = Mathf.Max(maxMassError, error.Mass);
            maxLinearError = Mathf.Max(maxLinearError, error.Linear);
            maxAngularError = Mathf.Max(maxAngularError, error.Angular);
            latestReadyDelay = Mathf.Max(latestReadyDelay, delay);
            pass &= error.Mass <= 0.00001f && error.Linear <= 0.00005f && error.Angular <= 0.00005f;
            pass &= demo.World.ActiveFragments <= demo.World.MaxActiveFragments && delay <= 2;
            foreach (Rigidbody shard in result.Shards)
            {
                var collider = shard.GetComponent<MeshCollider>();
                Mesh mesh = shard.GetComponent<MeshFilter>().sharedMesh;
                pass &= collider.enabled && collider.convex && collider.sharedMesh == mesh &&
                    mesh.GetIndexCount(mesh.subMeshCount - 1) > 0 && collider.bounds.size.sqrMagnitude > 0;
            }
        }

        internal IEnumerator Run()
        {
            Directory.CreateDirectory(directory);
            Check("runtime", Application.isPlaying,
                $"{Application.unityVersion}, {SystemInfo.operatingSystem}, {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}");
            yield return new WaitForSecondsRealtime(0.7f);
            Check("1080p Player", !Application.isEditor && Screen.width == 1920 && Screen.height == 1080,
                $"{Screen.width}x{Screen.height}, Vulkan={SystemInfo.graphicsDeviceType == GraphicsDeviceType.Vulkan}");

            yield return Wall("weak", 1, 3.35f);
            int weakCount = results.Count == 1 ? results[0].Shards.Length : 0;
            yield return Wall("strong", 1, FracturePlayground.StrongSpeed);
            int strongCount = results.Count == 1 ? results[0].Shards.Length : 0;
            Check("impulse changes shard count", weakCount >= 2 && strongCount > weakCount,
                $"weak={weakCount} strong={strongCount}");

            yield return Passive("passive-centered", false, 0.02f, 13f);
            string centered = results.Count >= 1 ? results[0].Distribution : "";
            Vector3 centeredPoint = hits.Count >= 1 ? hits[0].LocalPoint : Vector3.zero;
            yield return Passive("passive-off-center", false, 0.30f, 13f);
            string offCenter = results.Count >= 1 ? results[0].Distribution : "";
            float contactShift = hits.Count >= 1 ? Vector3.Distance(hits[0].LocalPoint, centeredPoint) : 0;
            Check("strike position changes distribution", centered.Length > 0 && offCenter.Length > 0 &&
                centered != offCenter && contactShift >= 0.10f,
                FormattableString.Invariant($"shift_m={contactShift:F4} centered={centered} offset={offCenter}"));

            yield return Passive("ceramic", true, 0.15f, 13f);
            Check("thick three-dimensional solid", results.Count >= 1 && results[0].Shards.Length >= 2,
                $"replacements={results.Count}");

            yield return RepeatedDamage();
            yield return SecondaryFracture();
            yield return Budget();

            for (int repeat = 1; repeat <= 3; repeat++)
            {
                yield return Wall("single-" + repeat, 1, FracturePlayground.StrongSpeed, true);
                yield return Wall("five-" + repeat, 5, FracturePlayground.StrongSpeed, true);
            }

            yield return BudgetLifecycle();

            Check("all replacement invariants", pass && checkedResults > 0,
                FormattableString.Invariant($"replacements={checkedResults} mass_kg={maxMassError:G9} linear_kgm_s={maxLinearError:G9} angular_kgm2_s={maxAngularError:G9} max_active={maxActive} max_ready_delay={latestReadyDelay}"));
            yield return null;
            WriteFiles();
            foreach (string check in checks)
                Debug.Log(check);
            Application.Quit(pass ? 0 : 1);
        }

        private IEnumerator Wall(string label, int count, float speed, bool profile = false)
        {
            Clear();
            demo.PrepareWall(label, count, speed, 0, false);
            collect = profile;
            yield return new WaitForSecondsRealtime(0.52f);
            collect = false;
            bool sameFrame = hits.Count == count;
            foreach (FractureImpact hit in hits)
                sameFrame &= hit.Frame == hits[0].Frame;

            Check(label, sameFrame && results.Count == count,
                $"simultaneous={sameFrame} impacts={hits.Count} replacements={results.Count}");
        }

        private IEnumerator Passive(string label, bool ceramic, float offset, float speed)
        {
            Clear();
            demo.PreparePassive(label, ceramic, offset, speed);
            yield return new WaitForSecondsRealtime(0.62f);
            Check(label, hits.Count >= 1 && results.Count >= 1 && results[0].Depth == 1,
                $"impacts={hits.Count} replacements={results.Count}");
        }

        private IEnumerator RepeatedDamage()
        {
            Clear();
            BreakableBody item = demo.PrepareDamage();
            float[] impulses = new float[4];
            float[] stored = new float[4];
            float[] yaw = { 0, 180, 0, 0 };
            int firstBreak = 0;
            bool sampledEachTap = true;
            for (int i = 0; i < yaw.Length && item; i++)
            {
                int sampleCount = item.SampledImpacts;
                yield return demo.TapWall(item, 0, 2.10f, yaw[i]);
                if (results.Count > 0)
                {
                    firstBreak = i + 1;
                }
                else
                {
                    impulses[i] = item.LastNormalImpulse;
                    stored[i] = item.LastDamage;
                    sampledEachTap &= item.SampledImpacts == sampleCount + 1;
                }
            }
            Check("local accumulating damage", sampledEachTap && firstBreak >= 3 && impulses[0] >= itemMinimum() &&
                impulses[0] < demo.GlassSettings.impulseToBreak && impulses[1] >= itemMinimum() &&
                Mathf.Abs(stored[0] - stored[1]) < 0.15f,
                FormattableString.Invariant($"break_at={firstBreak} isolated_impulse={impulses[0]:F3} opposite_impulse={impulses[1]:F3} stores={stored[0]:F3}|{stored[1]:F3}"));

            float itemMinimum() => demo.GlassSettings.minimumDamageImpulse;
        }

        private IEnumerator SecondaryFracture()
        {
            Clear();
            demo.PrepareWall("secondary", 1, 3.38f, 0, false);
            yield return new WaitForSecondsRealtime(0.44f);
            if (results.Count != 1)
            {
                Check("descendant fracture", false, $"initial replacements={results.Count}");
                yield break;
            }

            Rigidbody[] shards = results[0].Shards;
            Rigidbody largest = shards[0];
            foreach (Rigidbody shard in shards)
                if (shard.mass > largest.mass)
                    largest = shard;

            foreach (Rigidbody shard in shards)
                if (shard != largest)
                    shard.gameObject.SetActive(false);

            largest.useGravity = false;
            largest.linearVelocity = largest.angularVelocity = Vector3.zero;
            largest.rotation = demo.transform.rotation;
            largest.position = demo.transform.TransformPoint(new Vector3(0, 1.30f, -0.20f));
            Physics.SyncTransforms();
            demo.Ram(largest.GetComponent<BreakableBody>(), 0, 37f);
            yield return new WaitForSecondsRealtime(0.45f);
            Check("descendant fracture", results.Count >= 2 && results[1].Depth == 2,
                $"replacements={results.Count} last_depth={results[results.Count - 1].Depth}");
        }

        private IEnumerator Budget()
        {
            Clear();
            int prior = demo.World.TestSetActiveLimit(7);
            demo.PrepareWall("limited-budget", 5, FracturePlayground.StrongSpeed, 0, false);
            yield return new WaitForSecondsRealtime(0.48f);
            Check("full-scene fragment budget", hits.Count == 5 && demo.World.ActiveFragments <= 7 &&
                demo.World.ActiveFragments >= 2 && results.Count < 5,
                $"impacts={hits.Count} replacements={results.Count} active={demo.World.ActiveFragments}");
            demo.World.TestSetActiveLimit(prior);
        }

        private IEnumerator BudgetLifecycle()
        {
            Clear();
            FractureWorld world = demo.World;
            int prior = world.TestSetActiveLimit(7);
            Rigidbody[] first = null;
            world.Completed += DisableFirstBreakables;
            demo.PrepareWall("budget-fragment-lifecycle", 5, FracturePlayground.StrongSpeed, 0, false);
            yield return new WaitForSecondsRealtime(0.48f);
            world.Completed -= DisableFirstBreakables;

            CheckCount("budget with fracture behaviours disabled", 6,
                hits.Count == 5 && first?.Length == 6 && results.Count == 1);
            if (first?.Length != 6)
            {
                world.TestSetActiveLimit(prior);
                yield break;
            }

            foreach (Rigidbody shard in first)
                shard.GetComponent<BreakableBody>().enabled = true;
            CheckCount("budget after restoring fracture behaviours", 6);

            Rigidbody sample = first[0];
            var collider = sample.GetComponent<MeshCollider>();
            collider.enabled = false;
            CheckCount("budget after collider exits physics", 5);
            collider.enabled = true;
            CheckCount("budget after collider re-enters physics", 6);

            sample.detectCollisions = false;
            CheckCount("budget after rigidbody collision detection disabled", 5);
            sample.detectCollisions = true;
            CheckCount("budget after rigidbody collision detection restored", 6);

            sample.GetComponent<BreakableBody>().enabled = false;
            sample.gameObject.SetActive(false);
            CheckCount("budget after shard object deactivated", 5);
            sample.gameObject.SetActive(true);
            CheckCount("budget after shard object reactivated with fracture disabled", 6);

            UnityEngine.Object.Destroy(sample.gameObject);
            yield return null;
            CheckCount("budget after shard object destroyed", 5);
            world.TestSetActiveLimit(prior);

            void DisableFirstBreakables(FractureResult result)
            {
                if (first != null)
                    return;
                first = result.Shards;
                foreach (Rigidbody shard in first)
                    shard.GetComponent<BreakableBody>().enabled = false;
            }

            void CheckCount(string label, int expected, bool condition = true)
            {
                int physical = 0;
                foreach (FractureResult result in results)
                foreach (Rigidbody shard in result.Shards)
                {
                    if (shard && shard.gameObject.activeInHierarchy && !shard.isKinematic && shard.detectCollisions &&
                        shard.GetComponent<MeshCollider>().enabled)
                        physical++;
                }

                int reported = world.ActiveFragments;
                Check(label, condition && physical == expected && reported == physical,
                    $"expected={expected} reported={reported} physical={physical} replacements={results.Count}");
            }
        }

        private void Clear()
        {
            results.Clear();
            hits.Clear();
        }

        private void Check(string name, bool condition, string detail)
        {
            checks.Add($"{(condition ? "PASS" : "FAIL")} {name} - {detail}");
            pass &= condition;
        }

        private string DescribeRenderConfig()
        {
            Camera camera = demo.SceneCamera;
            string view = camera ? $"camera={camera.name} cameraHDR={camera.allowHDR}" : "camera=none";
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp))
                return view;

            string pipeline = FormattableString.Invariant(
                $"urp={urp.name} renderScale={urp.renderScale} msaa={urp.msaaSampleCount} pipelineHDR={urp.supportsHDR} shadowDistance={urp.shadowDistance}");
            if (camera && camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
                view += $" renderer={data.scriptableRenderer.GetType().Name} postProcessing={data.renderPostProcessing} antialiasing={data.antialiasing} depthTexture={data.requiresDepthTexture} opaqueTexture={data.requiresColorTexture} volumeMask={data.volumeLayerMask.value}";
            return pipeline + " " + view;
        }

        private void WriteFiles()
        {
            FractureMaterial settings = demo.GlassSettings;
            string[] config =
            {
                FormattableString.Invariant($"fixed_step_s={FracturePlayground.Step} active_cap={demo.World.MaxActiveFragments} replacements_per_frame={demo.World.ReplacementsPerFrame} fragments_per_impact={settings.maxFragmentsPerImpact}"),
                FormattableString.Invariant($"min_size_m={settings.minimumFragmentSize} impulse_threshold_Ns={settings.impulseToBreak} damage_min_Ns={settings.minimumDamageImpulse} damage_per_impulse={settings.accumulatedDamagePerImpulse} damage_radius_m={settings.damageRadius} damage_decay_Ns_per_s={settings.damageDecayPerSecond} max_count_severity={settings.fullFragmentCountAtSeverity} spread_m_s={settings.separationSpeed}"),
                $"screen={Screen.width}x{Screen.height} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} vSync={QualitySettings.vSyncCount} targetFrameRate={Application.targetFrameRate} gpu={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceType} cpu={SystemInfo.processorType}",
                $"scene={demo.gameObject.scene.path} colorSpace={QualitySettings.activeColorSpace} activeCameras={Camera.allCamerasCount}",
                DescribeRenderConfig()
            };
            File.WriteAllText(Path.Combine(directory, "checks.txt"), string.Join("\n", config) + "\n" + string.Join("\n", checks) + "\n");
            using var writer = new StreamWriter(Path.Combine(directory, "frames.csv"));
            writer.WriteLine("case,frame,frame_ms,physics_steps,physics_ms_including_contacts,contact_ms,geometry_ms,spawn_and_cook_ms,threshold_impacts,replaced,generated,active");
            for (int i = 0; i < frameDurations.Count; i++)
            {
                FrameSample row = frames[i];
                writer.WriteLine(FormattableString.Invariant(
                    $"{row.Case},{row.Frame},{frameDurations[i]:F4},{row.Steps},{row.PhysicsMs:F4},{row.Work.ContactsMs:F4},{row.Work.GeometryMs:F4},{row.Work.SpawnMs:F4},{row.Work.Impacts},{row.Work.Replaced},{row.Work.Generated},{row.Active}"));
            }

            File.WriteAllText(Path.Combine(directory, "impacts.csv"),
                "case,source,impact_frame,severity,normal_impulse_Ns,local_x,local_y,local_z,normal_x,normal_y,normal_z,pair_impulse_x,pair_impulse_y,pair_impulse_z\n" +
                string.Join("\n", impactRows) + "\n");
            File.WriteAllText(Path.Combine(directory, "fractures.csv"),
                "case,source,impact_frame,ready_frame,ready_delay_frames,depth,shards,sorted_mass_fractions,mass_error_kg,linear_error_kgm_s,angular_error_kgm2_s,source_linear_kgm_s,source_angular_kgm2_s\n" +
                string.Join("\n", resultRows) + "\n");
        }
    }
}
