using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools.Constraints;
using UnityIs = UnityEngine.TestTools.Constraints.Is;

namespace DoA.Tests
{
    /// <summary>
    /// The results stage (ResultsStage) as ResultsStageSetup builds it into the mansion courtyard: one stage of four
    /// steps with all its camera marks, the old purple podium gone, opening and closing it leaves the scene as it was,
    /// two tied winners fit on the top step, running the setup again changes nothing, and the banner's lines fit its
    /// cloth in every language. Opens the golden-round scene in the editor (no Play Mode), which takes a while
    /// </summary>
    public class ResultsStageTests
    {
        const float ASPECT = 16f / 9f;
        const float FIELD_OF_VIEW = 50f; // the results camera's
        const float TIE_APART = 1.4f;    // two ghosts on the top step stand at least this far apart
        const string PLAYER_AVATAR = "Assets/Prefabs/Player Prefabs/PlayerAvatar.prefab";
        const string FOUNTAIN_STONE = "Assets/Materials/Fountain.mat"; // the fountains' stone (the podium's before)

        Scene scene;
        readonly TestObjects objects = new TestObjects();

        [SetUp]
        public void SetUp()
        {
            ResultsStageSetup.EnsureBuilt();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
            Loc.SetLanguage("en");
            if (scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, true);
        }

        void OpenCourtyard()
        {
            scene = EditorSceneManager.OpenScene(ResultsStageSetup.COURTYARD, OpenSceneMode.Additive);
        }

        // The game scene, where the results show when no golden round was played
        void OpenCity()
        {
            scene = EditorSceneManager.OpenScene(ResultsCitySetup.CITY, OpenSceneMode.Additive);
            Physics.SyncTransforms();
        }

        List<T> All<T>() where T : Component
        {
            return scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToList();
        }

        ResultsStage Stage()
        {
            List<ResultsStage> stages = All<ResultsStage>();
            Assert.AreEqual(1, stages.Count, "one stage in " + scene.name);
            return stages[0];
        }

        static RevealSpot Step(int step, int slot = 0)
        {
            return new RevealSpot { Step = step, Slot = slot };
        }

        static Vector3 Seen(Transform mark, Vector3 point)
        {
            Vector3 local = mark.InverseTransformPoint(point);
            float tan = Mathf.Tan(FIELD_OF_VIEW * 0.5f * Mathf.Deg2Rad);
            return new Vector3(0.5f + 0.5f * local.x / local.z / (tan * ASPECT), 0.5f + 0.5f * local.y / local.z / tan, local.z);
        }

        [Test]
        public void Courtyard_HasOneStage_WithFourStepsAndAllMarks()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            stage.Open();

            // Each step lower than the one before, its model's top where a ball stands, its plaque on the front
            for (int step = 0; step < 4; step++)
            {
                Vector3 spot = stage.StepSpot(Step(step));
                if (step > 0)
                    Assert.Less(spot.y, stage.StepSpot(Step(step - 1)).y, "step " + step + " is lower than the one before");

                Renderer stone = stage.GetComponentsInChildren<Renderer>().Single(r => r.name == "Step " + (step + 1));
                Assert.AreEqual(spot.y - ResultsStage.BALL_RADIUS, stone.bounds.max.y, 0.02f, "a ball rests on step " + step);
                Vector3 middle = stage.transform.InverseTransformPoint(stone.bounds.center);
                Vector3 standing = stage.transform.InverseTransformPoint(spot);
                Assert.AreEqual(standing.x, middle.x, 0.1f, "the ball stands over step " + step + "'s model");

                Collider box = stone.GetComponent<Collider>();
                Assert.IsNotNull(box, "step " + step + " has something to stand on");
                Assert.AreEqual(spot.y - ResultsStage.BALL_RADIUS, box.bounds.max.y, 0.01f);

                Renderer plaque = stage.GetComponentsInChildren<Renderer>().Single(r => r.name == "Plaque " + (step + 1));
                Assert.Less(stage.transform.InverseTransformPoint(plaque.bounds.center).z, -ResultsStageSetup.DEPTH / 2f + 0.01f, "plaque " + step + " faces the audience");
            }

            // Every mark exists; from the group and reveal shots the podium reads second, first, third, fourth
            foreach (StageShot shot in System.Enum.GetValues(typeof(StageShot)))
                Assert.IsNotNull(stage.Mark(shot), shot + " mark");
            foreach (StageShot shot in new[] { StageShot.Wide, StageShot.Reveal, StageShot.Group })
            {
                Transform mark = stage.Mark(shot);
                float[] across = Enumerable.Range(0, 4).Select(step => Seen(mark, stage.StepSpot(Step(step))).x).ToArray();
                Assert.Less(across[1], across[0], shot + ": second left of first");
                Assert.Less(across[0], across[2], shot + ": first left of third");
                Assert.Less(across[2], across[3], shot + ": third left of fourth");
                for (int step = 0; step < 4; step++)
                {
                    Vector3 seen = Seen(mark, stage.StepSpot(Step(step)));
                    Assert.IsTrue(seen.z > 0f && seen.x > 0.05f && seen.x < 0.95f && seen.y > 0.1f && seen.y < 0.9f, shot + " sees step " + step + " at " + seen);
                    if (shot == StageShot.Group)
                        Assert.AreEqual(seen.x, stage.ViewportX(Step(step), ASPECT, FIELD_OF_VIEW), 0.001f, "ViewportX is the group shot's");
                }
            }
            Vector3 winner = Seen(stage.Mark(StageShot.Winner), stage.StepSpot(Step(0)));
            Assert.IsTrue(winner.z > 0f && Mathf.Abs(winner.x - 0.5f) < 0.2f, "the winner's shot is on the top step: " + winner);
            // ...with the whole banner in it, its top included (it was cropped)
            MeshFilter cloth = stage.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == "Cloth");
            Bounds own = cloth.sharedMesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 at = cloth.transform.TransformPoint(own.center + Vector3.Scale(own.extents, new Vector3(corner % 2 == 0 ? -1 : 1, corner / 2 % 2 == 0 ? -1 : 1, corner / 4 == 0 ? -1 : 1)));
                Vector3 seen = Seen(stage.Mark(StageShot.Winner), at);
                Assert.IsTrue(seen.z > 0f && seen.x > 0.02f && seen.x < 0.98f && seen.y > 0.02f && seen.y < 0.95f, "the winner's shot sees the banner's corner " + corner + " at " + seen);
            }

            stage.Close();
        }

        const float GRAIN_MATCH = 0.05f;   // the wood's grain is the same size on every step and the base, within this share
        const float PLAQUE_HEIGHT = 0.45f; // every plaque at least this tall, to read from the group shot

        // UV units per metre over a mesh's faces that face a way (world space), the material's tiling included
        static float UvPerMetre(MeshFilter filter, System.Func<Vector3, bool> facing, Vector2 tiling)
        {
            Mesh mesh = filter.sharedMesh;
            Vector3[] v = mesh.vertices;
            Vector2[] uv = mesh.uv;
            int[] tris = mesh.GetTriangles(0);
            Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
            double world = 0, area = 0;
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = toWorld.MultiplyPoint3x4(v[tris[t]]), b = toWorld.MultiplyPoint3x4(v[tris[t + 1]]), c = toWorld.MultiplyPoint3x4(v[tris[t + 2]]);
                Vector3 cross = Vector3.Cross(b - a, c - a);
                if (cross.sqrMagnitude < 1e-12f || !facing(cross.normalized))
                    continue;
                Vector2 ua = Vector2.Scale(uv[tris[t]], tiling), ub = Vector2.Scale(uv[tris[t + 1]], tiling), uc = Vector2.Scale(uv[tris[t + 2]], tiling);
                world += cross.magnitude / 2f;
                area += Mathf.Abs((ub.x - ua.x) * (uc.y - ua.y) - (uc.x - ua.x) * (ub.y - ua.y)) / 2f;
            }
            Assert.Greater(world, 0.01, filter.name + " has faces that way");
            return (float)System.Math.Sqrt(area / world);
        }

        /// <summary>
        /// The podium is an awards stage (Ryan, 2026-12-21: the stone brick repeated what fills the rest of the picture):
        /// polished wood with its grain, a gold band round each step's top and round the base, a purple carpet on each
        /// step's top, and no stone anywhere
        /// </summary>
        [Test]
        public void Stage_IsWoodGoldAndCarpet_NoStone()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            Material stone = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(FOUNTAIN_STONE);
            Assert.IsNotNull(stone, "the fountains' stone");
            MeshRenderer[] podium = stage.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.transform.parent.name == "Podium").ToArray();
            Assert.Greater(podium.Length, 0, "the podium's parts");
            foreach (MeshRenderer part in podium)
                Assert.IsFalse(part.sharedMaterials.Contains(stone), part.name + " wears no stone");
            MeshRenderer Part(string name) => podium.SingleOrDefault(r => r.name == name);

            MeshRenderer baseDeck = Part("Base");
            Assert.IsNotNull(baseDeck, "the base");
            Material wood = baseDeck.sharedMaterial;
            Material gold = Part("Plaque 1").sharedMaterial;
            Assert.IsNotNull(wood.GetTexture("_BaseMap"), "the wood has its grain");
            Color brown = wood.GetColor("_BaseColor");
            Assert.IsTrue(brown.r > brown.g && brown.g > brown.b, "the wood is brown: " + brown);
            Assert.IsNotNull(Part("Base Trim"), "a band round the base");
            Assert.AreSame(gold, Part("Base Trim").sharedMaterial, "the base's band is gold");

            Vector3 towardsAudience = -stage.transform.forward;
            float grain = UvPerMetre(baseDeck.GetComponent<MeshFilter>(), n => Vector3.Dot(n, towardsAudience) > 0.9f, wood.GetTextureScale("_BaseMap"));
            for (int step = 0; step < 4; step++)
            {
                string place = " " + (step + 1);
                MeshRenderer body = Part("Step" + place), carpet = Part("Carpet" + place), trim = Part("Trim" + place);
                Assert.IsNotNull(carpet, "step" + place + " has a carpet");
                Assert.IsNotNull(trim, "step" + place + " has a band");
                Assert.AreSame(wood, body.sharedMaterial, "step" + place + "'s faces are wood");
                Assert.AreSame(gold, trim.sharedMaterial, "step" + place + "'s band is gold");
                float front = UvPerMetre(body.GetComponent<MeshFilter>(), n => Vector3.Dot(n, towardsAudience) > 0.9f, wood.GetTextureScale("_BaseMap"));
                Assert.AreEqual(grain, front, grain * GRAIN_MATCH, "step" + place + "'s grain is the base's size");

                // The carpet lies on the top, inside its band; the band runs round the top's edge
                Bounds top = body.bounds, rug = carpet.bounds, band = trim.bounds;
                Assert.AreEqual(top.max.y, rug.min.y, 0.01f, "step" + place + "'s carpet lies on its top");
                Assert.IsTrue(rug.min.x > band.min.x && rug.max.x < band.max.x && rug.min.z > band.min.z && rug.max.z < band.max.z, "step" + place + "'s carpet is inside its band");
                Assert.GreaterOrEqual(band.max.y, top.max.y, "step" + place + "'s band is at its top");
                Assert.Less(band.min.y, top.max.y - 0.05f, "step" + place + "'s band runs down over the top's edge");
                Assert.Greater(band.size.x, top.size.x, "step" + place + "'s band runs right round it");
            }
            Material rugMaterial = Part("Carpet 1").sharedMaterial;
            Color purple = rugMaterial.GetColor("_BaseColor");
            Assert.IsTrue(purple.b > purple.g && purple.r > purple.g, "the carpet is purple: " + purple);
            Assert.IsTrue(Enumerable.Range(1, 4).All(n => Part("Carpet " + n).sharedMaterial == rugMaterial), "one carpet");
        }

        // Every ghost in the crowd: its body (the skinned mesh), its colour and its hat ("none" bare-headed)
        static SkinnedMeshRenderer BodyOf(Transform member)
        {
            SkinnedMeshRenderer[] bodies = member.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.AreEqual(1, bodies.Length, member.name + " is one ghost");
            return bodies[0];
        }

        static string HatOf(Transform member)
        {
            MeshFilter hat = member.GetComponentsInChildren<MeshFilter>(true).SingleOrDefault(f => f.name == "Hat Object");
            Assert.IsNotNull(hat, member.name + " has the ghost's hat holder");
            return hat.gameObject.activeSelf && hat.sharedMesh != null ? hat.sharedMesh.name : "none";
        }

        const float NEIGHBOURS = 3.5f;    // two crowd ghosts this close (metres, across the ground) are neighbours
        const float TAIL_CLEAR_MIN = 0.05f, TAIL_CLEAR_MAX = 0.6f; // a crowd ghost's tail hovers this high over the paving

        /// <summary>
        /// The crowd is the players' own ghost, off its scooter (Ryan, 2026-12-21): the same body, the game's colours and
        /// hats with no two neighbours alike, nothing of the scooter and none of the game's scripts, colliders, sounds or
        /// lights, hovering just over the paving
        /// </summary>
        [Test]
        public void Crowd_IsThePlayersGhost_NoScooter()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            GameObject avatar = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PLAYER_AVATAR);
            Mesh ghost = avatar.transform.Find(ScooterLook.GHOST).GetComponent<SkinnedMeshRenderer>().sharedMesh;
            HashSet<Mesh> scooter = new HashSet<Mesh>(avatar.transform.Find(ScooterLook.MODEL + "/Scooter Object").GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh));
            Assert.Greater(scooter.Count, 1, "the scooter and its wheels");
            HashSet<Material> colours = new HashSet<Material>(UnityEditor.AssetDatabase.FindAssets("t:PlayerColorInformationSO")
                .Select(g => UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerColorInformationSO>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)).colorMaterial));
            HashSet<string> hats = new HashSet<string>(UnityEditor.AssetDatabase.FindAssets("t:PlayerHatInformationSO")
                .Select(g => UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerHatInformationSO>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)))
                .Select(h => h.displayHat ? h.hatMesh.name : "none"));
            System.Reflection.Assembly game = typeof(ResultsStage).Assembly;
            float paving = stage.transform.position.y;

            Transform[] members = stage.CrowdView.Members;
            Assert.AreEqual(12, members.Length);
            foreach (Transform member in members)
            {
                SkinnedMeshRenderer body = BodyOf(member);
                Assert.AreSame(ghost, body.sharedMesh, member.name + " is the players' ghost");
                Assert.IsTrue(colours.Contains(body.sharedMaterials[0]), member.name + " wears a player's colour: " + body.sharedMaterials[0].name);
                Assert.IsTrue(hats.Contains(HatOf(member)), member.name + " wears a player's hat: " + HatOf(member));
                foreach (MeshFilter part in member.GetComponentsInChildren<MeshFilter>(true))
                    Assert.IsFalse(scooter.Contains(part.sharedMesh), member.name + " has no scooter: " + part.name);
                Assert.IsEmpty(member.GetComponentsInChildren<Collider>(true), member.name + "'s colliders");
                Assert.IsEmpty(member.GetComponentsInChildren<AudioSource>(true), member.name + "'s sounds");
                Assert.IsEmpty(member.GetComponentsInChildren<Light>(true), member.name + "'s lights");
                Assert.IsEmpty(member.GetComponentsInChildren<TrailRenderer>(true), member.name + "'s trails");
                Assert.IsEmpty(member.GetComponentsInChildren<ParticleSystem>(true), member.name + "'s particles");
                Assert.IsEmpty(member.GetComponentsInChildren<MonoBehaviour>(true).Where(b => b.GetType().Assembly == game), member.name + "'s game scripts");
                Animator animator = member.GetComponentInChildren<Animator>(true);
                Assert.IsTrue(animator != null && animator.runtimeAnimatorController != null, member.name + " moves with the ghost's own animations");

                float tail = body.bounds.min.y - paving;
                Assert.IsTrue(tail > TAIL_CLEAR_MIN && tail < TAIL_CLEAR_MAX, member.name + "'s tail hovers just over the paving: " + tail.ToString("F2") + " m");
            }

            List<string> alike = new List<string>();
            for (int i = 0; i < members.Length; i++)
                for (int j = i + 1; j < members.Length; j++)
                {
                    Vector3 apart = members[i].position - members[j].position;
                    apart.y = 0f;
                    if (apart.magnitude > NEIGHBOURS)
                        continue;
                    if (BodyOf(members[i]).sharedMaterials[0] == BodyOf(members[j]).sharedMaterials[0])
                        alike.Add(members[i].name + " and " + members[j].name + " share a colour");
                    if (HatOf(members[i]) == HatOf(members[j]))
                        alike.Add(members[i].name + " and " + members[j].name + " share a hat");
                }
            Assert.IsEmpty(alike);
        }

        // How tall a ghost of this height stands on screen from a mark, standing at this spot (viewport heights)
        static float SeenHeight(Transform mark, Vector3 foot, float height)
        {
            return Seen(mark, foot + Vector3.up * height).y - Seen(mark, foot).y;
        }

        /// <summary>
        /// The players are the stars: every crowd ghost is the rider's ghost at its size or a little smaller, and none
        /// stands taller on screen than the ghost on the first step from the group shot, or than any ghost of the waiting
        /// row from the wide shot
        /// </summary>
        [Test]
        public void Crowd_IsNoBiggerThanAPlayer()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            Transform avatarGhost = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PLAYER_AVATAR).transform.Find(ScooterLook.MODEL + "/Player Model");
            float rider = avatarGhost.lossyScale.y;
            Transform group = stage.Mark(StageShot.Group), wide = stage.Mark(StageShot.Wide);
            List<string> big = new List<string>();
            float riderHeight = 0f;
            foreach (Transform member in stage.CrowdView.Members)
            {
                SkinnedMeshRenderer body = BodyOf(member);
                float size = member.Find("Ghost").lossyScale.y / rider;
                if (size > 1.001f || size < 0.849f)
                    big.Add(member.name + " is " + size.ToString("F2") + " of a rider's ghost");
                // The same mesh in the same rest pose, so the rider's ghost is this one's height over its size
                riderHeight = body.bounds.size.y / size;
            }
            Assert.Greater(riderHeight, 0.5f, "a rider's ghost height");

            float onStep = SeenHeight(group, stage.StepSpot(Step(0)), riderHeight);
            float waiting = Enumerable.Range(0, 4).Min(i => SeenHeight(wide, stage.WaitingSpot(i, 4), riderHeight));
            foreach (Transform member in stage.CrowdView.Members)
            {
                Bounds body = BodyOf(member).bounds;
                Vector3 foot = new Vector3(body.center.x, body.min.y, body.center.z);
                float fromGroup = SeenHeight(group, foot, body.size.y), fromWide = SeenHeight(wide, foot, body.size.y);
                if (Seen(group, foot).z > 0f && fromGroup > onStep)
                    big.Add("Group: " + member.name + " stands " + (fromGroup / onStep).ToString("F2") + " of the first step's ghost");
                if (Seen(wide, foot).z > 0f && fromWide > waiting)
                    big.Add("Wide: " + member.name + " stands " + (fromWide / waiting).ToString("F2") + " of a waiting ghost");
            }
            Assert.IsEmpty(big);
        }

        [Test]
        public void Crowd_HornsAreTonedDown_AndBackOnClose()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            List<(string member, Renderer body, int slot)> horns = new List<(string, Renderer, int)>();
            foreach (Transform member in stage.CrowdView.Members)
            {
                SkinnedMeshRenderer body = BodyOf(member);
                Material[] slots = body.sharedMaterials;
                int found = 0;
                for (int slot = 0; slot < slots.Length; slot++)
                    if (slots[slot] != null && slots[slot].name.StartsWith(ResultsStage.HORN_MATERIAL))
                    {
                        horns.Add((member.name, body, slot));
                        found++;
                    }
                Assert.Greater(found, 0, member.name + " has horns");
            }
            List<string> before = horns.Select(h => SlotBlock(h.body, h.slot)).ToList();

            stage.Open();
            foreach ((string member, Renderer body, int slot) in horns)
            {
                Color glow = body.sharedMaterials[slot].GetColor(EMISSION);
                Assert.AreEqual(ResultsStage.TonedHorn(glow).ToString("F3"), SlotBlock(body, slot), member + "'s horns glow less");
            }
            stage.Close();
            CollectionAssert.AreEqual(before, horns.Select(h => SlotBlock(h.body, h.slot)).ToList(), "every crowd ghost's horns back as they were");
        }

        // Where a renderer shows on screen from a mark (viewport rectangle), and how near it is at its nearest
        static Rect OnScreen(Transform mark, Bounds bounds, out float nearest)
        {
            Vector2 min = Vector2.one * float.MaxValue, max = Vector2.one * float.MinValue;
            nearest = float.MaxValue;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 point = bounds.center + Vector3.Scale(bounds.extents, new Vector3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1) * 2f - Vector3.one);
                Vector3 seen = Seen(mark, point);
                nearest = Mathf.Min(nearest, seen.z);
                min = Vector2.Min(min, seen);
                max = Vector2.Max(max, seen);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        [Test]
        public void Crowd_BlocksNoStepOrPlaque_FromAnyMark()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            stage.Open();
            Renderer[] plaques = stage.GetComponentsInChildren<Renderer>().Where(r => r.name.StartsWith("Plaque ")).ToArray();
            Assert.AreEqual(4, plaques.Length);
            foreach (Renderer plaque in plaques)
                Assert.GreaterOrEqual(plaque.bounds.size.y, PLAQUE_HEIGHT, plaque.name + " reads from the group shot");

            List<string> blocked = new List<string>();
            Transform[] everyone = stage.CrowdView.Members.Concat(stage.CrowdView.Guests).ToArray();
            Assert.AreEqual(14, everyone.Length, "twelve and the two guests");
            foreach (StageShot shot in System.Enum.GetValues(typeof(StageShot)))
            {
                Transform mark = stage.Mark(shot);
                List<(string name, Rect rect, float near)> targets = plaques.Select(p => { Rect r = OnScreen(mark, p.bounds, out float d); return (p.name, r, d); }).ToList();
                for (int step = 0; step < 4; step++)
                {
                    // A ghost on the step: its ball and the rider above it
                    Vector3 spot = stage.StepSpot(Step(step));
                    Rect r = OnScreen(mark, new Bounds(spot + Vector3.up * 1f, new Vector3(2f, 4f, 2f)), out float d);
                    targets.Add(("the ghost on step " + step, r, d));
                }
                foreach (Transform one in everyone)
                {
                    Bounds body = new Bounds(one.position, Vector3.zero);
                    foreach (Renderer part in one.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer || r is SkinnedMeshRenderer))
                        body.Encapsulate(part.bounds); // the body, not its lantern's glow particles
                    Rect seen = OnScreen(mark, body, out float near);
                    foreach (var target in targets)
                        if (near > 0f && target.near > 0f && near < target.near && target.rect.Overlaps(new Rect(0f, 0f, 1f, 1f)) && seen.Overlaps(target.rect))
                            blocked.Add(shot + ": " + one.name + " in front of " + target.name);
                }
            }
            stage.Close();
            Assert.IsEmpty(blocked);
        }

        const float TITLE_WHITE = 0.85f;  // the banner title's brightest pixels reach at least this much of white
        const float GOLD_RED = 0.85f;     // the mode line's brightest: red at least this,
        const float GOLD_GREEN = 0.65f;   // green at least this but clearly under the red (gold, not pale yellow),
        const float GOLD_UNDER = 0.08f;
        const float GOLD_BLUE = 0.45f;    // and blue at most this

        /// <summary>
        /// The banner as the game shows it from the group shot: the camera draws into its own HDR buffer (it has no target
        /// texture), then the volumes' exposure and tonemapping. The title's letters come out white and the mode line gold
        /// </summary>
        [Test]
        public void Banner_ReadsBright_FromTheGroupMark()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            stage.Open();
            Camera source = All<Camera>().Single(c => c.name == "ResutsCamera");
            System.Text.StringBuilder probe = new System.Text.StringBuilder();
            Describe(stage, probe);

            BannerLight look = Look(stage, source, stage.Mark(StageShot.Group), true);
            probe.AppendLine("in the game's HDR buffer: " + look);
            probe.AppendLine("into an 8-bit picture (clamped before post): " + Look(stage, source, stage.Mark(StageShot.Group)));
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "banner-probe.txt"), probe.ToString());
            stage.Close();

            Assert.GreaterOrEqual(look.Title, TITLE_WHITE, "the title reads white\n" + probe);
            Assert.GreaterOrEqual(look.Mode.r, GOLD_RED, "the mode line is gold\n" + probe);
            Assert.GreaterOrEqual(look.Mode.g, GOLD_GREEN, "the mode line is gold\n" + probe);
            Assert.LessOrEqual(look.Mode.g, look.Mode.r - GOLD_UNDER, "the mode line is gold, not pale yellow\n" + probe);
            Assert.LessOrEqual(look.Mode.b, GOLD_BLUE, "the mode line is gold, not white\n" + probe);
        }

        static void Describe(ResultsStage stage, System.Text.StringBuilder probe)
        {
            foreach (TMP_Text line in new[] { stage.TitleText, stage.ModeText })
            {
                Material drawn = line.materialForRendering;
                probe.AppendLine(line.name + ": colour " + line.color + " shared " + line.fontSharedMaterial.name + " drawn " + drawn.name + " shader " + drawn.shader.name
                    + " face " + drawn.GetColor("_FaceColor") + " outline " + drawn.GetFloat("_OutlineWidth") + " queue " + drawn.renderQueue
                    + " keywords " + string.Join(",", drawn.shaderKeywords));
                Canvas canvas = line.canvas;
                probe.AppendLine("  canvas " + canvas.name + " " + canvas.renderMode + " order " + canvas.sortingOrder + " layer " + LayerMask.LayerToName(canvas.gameObject.layer));
            }
            foreach (Volume volume in Object.FindObjectsOfType<Volume>())
            {
                if (volume.sharedProfile == null)
                    continue;
                probe.AppendLine("volume " + volume.name + " global " + volume.isGlobal + " weight " + volume.weight + " priority " + volume.priority + " layer " + LayerMask.LayerToName(volume.gameObject.layer));
                foreach (VolumeComponent part in volume.sharedProfile.components)
                {
                    string detail = part is Tonemapping tone ? " " + tone.mode.value + (tone.mode.overrideState ? "" : " (not set)")
                        : part is Bloom bloom ? " threshold " + bloom.threshold.value + " intensity " + bloom.intensity.value
                        : part is ColorAdjustments adjust ? " exposure " + adjust.postExposure.value + (adjust.postExposure.overrideState ? "" : " (not set)") + " contrast " + adjust.contrast.value + " saturation " + adjust.saturation.value
                        : "";
                    probe.AppendLine("  " + part.GetType().Name + (part.active ? "" : " (off)") + detail);
                }
            }
        }

        // The banner's two lines as the results camera sees them from a mark: the title's brightest pixels' luminance,
        // and the mode line's brightest pixels' colour
        struct BannerLight
        {
            public float Title;
            public Color Mode;
            public override string ToString() => "title " + Title.ToString("F3") + " mode " + Mode.ToString("F3");
        }

        // hdrPicture: into a float picture, as the game draws to the screen; otherwise into an 8-bit one, which URP draws
        // the whole scene in (clamping it at white before the exposure and tonemapping)
        static BannerLight Look(ResultsStage stage, Camera source, Transform mark, bool hdrPicture = false)
        {
            const int WIDTH = 1920, HEIGHT = 1080;
            RenderTexture picture = hdrPicture ? RenderTexture.GetTemporary(WIDTH, HEIGHT, 24, RenderTextureFormat.DefaultHDR, RenderTextureReadWrite.Linear)
                : RenderTexture.GetTemporary(WIDTH, HEIGHT, 24);
            Vector3 position = source.transform.position;
            Quaternion rotation = source.transform.rotation;
            RenderTexture target = source.targetTexture;
            bool on = source.gameObject.activeSelf;
            source.gameObject.SetActive(true);
            source.transform.SetPositionAndRotation(mark.position, mark.rotation);
            source.targetTexture = picture;
            Canvas.ForceUpdateCanvases();
            source.Render();

            RenderTexture before = RenderTexture.active;
            RenderTexture.active = picture;
            Texture2D frame = hdrPicture ? new Texture2D(WIDTH, HEIGHT, TextureFormat.RGBAFloat, false, true) : new Texture2D(WIDTH, HEIGHT, TextureFormat.RGBA32, false);
            frame.ReadPixels(new Rect(0, 0, WIDTH, HEIGHT), 0, 0);
            frame.Apply();
            RenderTexture.active = before;
            if (hdrPicture)
            {
                // As the screen shows it: linear light to the screen's encoding, like the ordinary picture
                Color[] pixels = frame.GetPixels();
                for (int i = 0; i < pixels.Length; i++)
                    pixels[i] = pixels[i].gamma;
                frame.SetPixels(pixels);
            }

            BannerLight light = new BannerLight
            {
                Title = Brightest(frame, source, stage.TitleText).grayscale,
                Mode = Brightest(frame, source, stage.ModeText),
            };
            Object.DestroyImmediate(frame);
            source.targetTexture = target;
            source.transform.SetPositionAndRotation(position, rotation);
            source.gameObject.SetActive(on);
            RenderTexture.ReleaseTemporary(picture);
            return light;
        }

        // The mean of the brightest 2% of the pixels inside a line's box on the picture (the letters' faces)
        static Color Brightest(Texture2D frame, Camera camera, TMP_Text line)
        {
            Bounds box = line.textBounds;
            Vector3[] corners = { line.transform.TransformPoint(box.min), line.transform.TransformPoint(box.max),
                line.transform.TransformPoint(new Vector3(box.min.x, box.max.y)), line.transform.TransformPoint(new Vector3(box.max.x, box.min.y)) };
            Vector2 min = Vector2.one * float.MaxValue, max = Vector2.one * float.MinValue;
            foreach (Vector3 corner in corners)
            {
                Vector3 seen = camera.WorldToScreenPoint(corner);
                min = Vector2.Min(min, seen);
                max = Vector2.Max(max, seen);
            }
            int x0 = Mathf.Clamp((int)min.x, 0, frame.width - 1), x1 = Mathf.Clamp((int)max.x, 0, frame.width - 1);
            int y0 = Mathf.Clamp((int)min.y, 0, frame.height - 1), y1 = Mathf.Clamp((int)max.y, 0, frame.height - 1);
            List<Color> inside = new List<Color>();
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    inside.Add(frame.GetPixel(x, y));
            Assert.IsNotEmpty(inside, line.name + " is on the picture");
            List<Color> top = inside.OrderByDescending(c => c.grayscale).Take(Mathf.Max(1, inside.Count / 50)).ToList();
            return new Color(top.Average(c => c.r), top.Average(c => c.g), top.Average(c => c.b));
        }

        [Test]
        public void Courtyard_OldPodiumIsGone()
        {
            OpenCourtyard();

            ResultsStage stage = Stage();
            string[] names = All<Transform>().Where(t => !t.IsChildOf(stage.transform)).Select(t => t.name).ToArray();
            CollectionAssert.DoesNotContain(names, "Podium");
            CollectionAssert.DoesNotContain(names, "Podium Grass");

            // The old spots stay, for a scene the setup was never run on; the old grass bed's rim goes with the grass
            ResultsMovementController moves = All<ResultsMovementController>().Single();
            GameObject results = (GameObject)new UnityEditor.SerializedObject(moves).FindProperty("enableThisForResults").objectReferenceValue;
            Assert.IsNull(results.transform.Find("Border"), "the grass bed's rim");
            Transform[] spots = (Transform[])typeof(ResultsMovementController).GetField("playerSpawns", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(moves);
            Assert.AreEqual(4, spots.Count(s => s != null));
        }

        // ---- The city: the results where the match was played, when there is no golden round

        const float WATER_CLEAR = 6f;     // every spot and mark stands at least this far from the canal's water
        const int WATER_DIRECTIONS = 16;  // ...checked each metre out to it, this many ways round
        const float DROP_FROM = 40f;      // a drop from this high meets the roofs, the bridges and the ground, not the sky
        const float TOWER_BEHIND = 6f;    // degrees: the clocktower stands behind the first step, seen from the group shot
        const float FOUNTAIN_ASIDE = 8f;  // degrees: ...and the fountain at least this far to one side of it

        // Every place something stands on the stage or a camera looks from: the steps (a tie's halves too), the waiting
        // row, the crowd and the camera marks
        static List<KeyValuePair<string, Vector3>> Places(ResultsStage stage)
        {
            List<KeyValuePair<string, Vector3>> places = new List<KeyValuePair<string, Vector3>>();
            foreach (RevealSpot spot in new[] { Step(0), Step(0, 1), Step(0, 2), Step(1), Step(2), Step(3) })
                places.Add(new KeyValuePair<string, Vector3>("step " + spot.Step + " slot " + spot.Slot, stage.StepSpot(spot)));
            for (int i = 0; i < 4; i++)
                places.Add(new KeyValuePair<string, Vector3>("waiting " + i, stage.WaitingSpot(i, 4)));
            foreach (Transform one in stage.CrowdView.Members)
                places.Add(new KeyValuePair<string, Vector3>(one.name, one.position));
            foreach (StageShot shot in System.Enum.GetValues(typeof(StageShot)))
                places.Add(new KeyValuePair<string, Vector3>("mark " + shot, stage.Mark(shot).position));
            return places;
        }

        // The first thing a drop from high above a point meets, triggers included (the canal's water is one): null for nothing
        static Collider Under(Vector3 at)
        {
            return Physics.Raycast(new Vector3(at.x, at.y + DROP_FROM, at.z), Vector3.down, out RaycastHit hit, DROP_FROM * 3f, ~0, QueryTriggerInteraction.Collide) ? hit.collider : null;
        }

        // A point's direction across the ground from another, in degrees
        static float Bearing(Vector3 from, Vector3 to)
        {
            return Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;
        }

        Transform CityObject(string name)
        {
            Transform found = All<Transform>().FirstOrDefault(t => t.name == name);
            Assert.IsNotNull(found, name + " in the city");
            return found;
        }

        [Test]
        public void City_HasOneStage_OverDryGround()
        {
            OpenCity();
            ResultsStage stage = Stage();

            // Under every spot and mark is something solid, and no water within WATER_CLEAR: a ball that touches the
            // water respawns, and a frozen ball can still fall
            List<string> wet = new List<string>();
            foreach (KeyValuePair<string, Vector3> place in Places(stage))
            {
                Collider under = Under(place.Value);
                if (under == null || under.CompareTag("Water"))
                    wet.Add(place.Key + " at " + place.Value.ToString("F1") + " stands over " + (under == null ? "nothing" : "the water"));
                for (float metres = 1f; metres <= WATER_CLEAR; metres += 1f)
                    for (int way = 0; way < WATER_DIRECTIONS; way++)
                    {
                        float angle = way * Mathf.PI * 2f / WATER_DIRECTIONS;
                        Vector3 near = place.Value + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * metres;
                        Collider there = Under(near);
                        if (there == null || there.CompareTag("Water"))
                            wet.Add(place.Key + ": water " + metres + " m away at " + near.ToString("F1"));
                    }
            }
            CollectionAssert.IsEmpty(wet.Distinct().Take(20).ToList());

            // Nothing of the city between a camera mark and any step
            List<string> blocked = new List<string>();
            foreach (StageShot shot in System.Enum.GetValues(typeof(StageShot)))
                for (int step = 0; step < 4; step++)
                {
                    Vector3 eye = stage.Mark(shot).position, spot = stage.StepSpot(Step(step));
                    if (Physics.Linecast(eye, spot, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                        blocked.Add(shot + " to step " + step + ": " + hit.collider.name + " at " + hit.point.ToString("F1"));
                }
            CollectionAssert.IsEmpty(blocked);
        }

        [Test]
        public void City_ClocktowerStandsBehindTheFirstStep_TheFountainToOneSide()
        {
            OpenCity();
            ResultsStage stage = Stage();
            Vector3 eye = stage.Mark(StageShot.Group).position;
            float first = Bearing(eye, stage.StepSpot(Step(0)));
            float tower = Bearing(eye, CityObject(ResultsCitySetup.CLOCKTOWER).position);
            float fountain = Bearing(eye, CityObject(ResultsCitySetup.FOUNTAIN).position);

            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(first, tower)), TOWER_BEHIND, "the clocktower behind the first step");
            Assert.Greater(Vector3.Distance(eye, CityObject(ResultsCitySetup.CLOCKTOWER).position), Vector3.Distance(eye, stage.StepSpot(Step(0))), "behind it, not in front");
            Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(first, fountain)), FOUNTAIN_ASIDE, "the fountain to one side");
        }

        [Test]
        public void City_StageIsHiddenDuringPlay()
        {
            OpenCity();
            ResultsStage stage = Stage();

            Assert.IsTrue(stage.gameObject.activeSelf, "the stage itself is on, so the results find it");
            Assert.IsFalse(stage.transform.Find("Show").gameObject.activeSelf, "everything seen is hidden");
            Assert.AreEqual(0f, stage.Darkening.weight, "the surroundings as they are");
            Assert.IsFalse(stage.GetComponentsInChildren<Light>(true).Any(l => l.enabled && l.gameObject.activeInHierarchy), "no stage light on");
            Assert.IsEmpty(stage.CrowdView.Guests ?? new Transform[0], "the city has no guests");
        }

        [Test]
        public void City_HasTheResultsScreen_AndACameraThatCoversThePlayersViews()
        {
            OpenCity();
            List<ResultsMenu> screens = All<ResultsMenu>();
            Assert.AreEqual(1, screens.Count, "one results screen");
            ResultsMenu menu = screens[0];
            Camera cam = menu.ResultsCamera;
            Assert.IsNotNull(cam, "its camera");
            Assert.AreEqual(scene, cam.gameObject.scene, "the city's own");
            Assert.IsFalse(cam.enabled, "off until the results");
            Assert.IsTrue(CameraBudget.Covers(cam.targetTexture != null, cam.rect, cam.clearFlags, cam.depth), "covers the players' views when on");
            Assert.IsNull(cam.GetComponent<Animator>(), "no old camera move: the reveal moves it");
            Assert.IsTrue(cam.GetUniversalAdditionalCameraData().renderPostProcessing, "draws the stage's darkening");
            Assert.IsNull(cam.GetComponent<AudioListener>(), "no second listener");
        }

        [Test]
        public void City_OpenQuietsTheArea_CloseRestoresIt()
        {
            OpenCity();
            ResultsStage stage = Stage();
            // What a match puts there: a wandering pedestrian (CivilianManager spawns them as the match starts) and an
            // order's beacon. The moving platforms are the city's own
            GameObject walker = objects.NewGameObject("Test Walker");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(walker, scene);
            walker.AddComponent<CivilianAgent>();
            GameObject beacon = objects.NewGameObject("Test Beacon");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(beacon, scene);
            beacon.AddComponent<OrderBeacon>();
            List<MovingPlatform> platforms = All<MovingPlatform>().Where(p => p.enabled && p.gameObject.activeInHierarchy).ToList();
            Assert.Greater(platforms.Count, 0, "the city's moving platforms");
            List<string> before = Snapshot(stage);

            stage.Open();
            Assert.IsFalse(walker.activeSelf, "the pedestrian hides");
            Assert.IsFalse(beacon.activeSelf, "the beacon hides");
            Assert.IsTrue(platforms.All(p => !p.enabled), "the platforms stop");
            Assert.IsTrue(stage.transform.Find("Show").gameObject.activeSelf, "the stage shows");

            stage.Close();
            Assert.IsTrue(walker.activeSelf, "the pedestrian is back");
            Assert.IsTrue(beacon.activeSelf, "the beacon is back");
            Assert.IsTrue(platforms.All(p => p.enabled), "the platforms move again");
            CollectionAssert.AreEqual(before, Snapshot(stage));
        }

        static readonly int EMISSION = Shader.PropertyToID("_EmissionColor");
        static readonly int BEAM_INTENSITY = Shader.PropertyToID("_Intensity");
        static readonly int BEAM_COLOUR = Shader.PropertyToID("_Color");

        // Every horn in the loaded scenes: a renderer and its slot that wears the horns' material
        static List<KeyValuePair<Renderer, int>> Horns()
        {
            List<KeyValuePair<Renderer, int>> horns = new List<KeyValuePair<Renderer, int>>();
            foreach (Renderer renderer in Object.FindObjectsOfType<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                for (int slot = 0; slot < slots.Length; slot++)
                    if (slots[slot] != null && slots[slot].name.StartsWith(ResultsStage.HORN_MATERIAL))
                        horns.Add(new KeyValuePair<Renderer, int>(renderer, slot));
            }
            return horns;
        }

        // A slot's own property block as text: none, or its glow
        static string SlotBlock(Renderer renderer, int slot)
        {
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block, slot);
            return block.isEmpty ? "no block" : block.GetColor(EMISSION).ToString("F3");
        }

        [Test]
        public void Open_TonesDownTheHorns()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            List<KeyValuePair<Renderer, int>> horns = Horns();
            Assert.GreaterOrEqual(horns.Count, 2, "the mayor's and the first lady's horns");

            stage.Open();

            foreach (KeyValuePair<Renderer, int> horn in horns)
            {
                Color glow = horn.Key.sharedMaterials[horn.Value].GetColor(EMISSION);
                Assert.Greater(glow.maxColorComponent, 0f, horn.Key.name + "'s horns glow");
                Assert.AreEqual(ResultsStage.TonedHorn(glow).ToString("F3"), SlotBlock(horn.Key, horn.Value), horn.Key.name + "'s horns glow less");
                Assert.LessOrEqual(ResultsStage.TonedHorn(glow).maxColorComponent, ResultsStage.HORN_PEAK + 0.001f, "and no brighter than the peak");
            }
            stage.Close();
            foreach (KeyValuePair<Renderer, int> horn in horns)
                Assert.AreEqual("no block", SlotBlock(horn.Key, horn.Value), horn.Key.name + "'s horns back as they were");
        }

        [Test]
        public void AGhostAfterOpen_HasItsHornsToneDownToo_AndBackOnClose()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            Material horn = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Ghost Materials/PlayerHorn.mat");
            Assert.IsNotNull(horn, "the horns' material");
            GameObject ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                Renderer renderer = ghost.GetComponent<Renderer>();
                renderer.sharedMaterials = new[] { renderer.sharedMaterial, horn };
                stage.ToneDownHorns(ghost);
                Assert.AreEqual("no block", SlotBlock(renderer, 1), "nothing while the stage is closed");

                ghost.SetActive(false); // not on the stage yet as it opens
                stage.Open();
                ghost.SetActive(true);
                Assert.AreEqual("no block", SlotBlock(renderer, 1), "not there when it opened");
                stage.ToneDownHorns(ghost);
                stage.ToneDownHorns(ghost); // twice changes nothing
                Assert.AreEqual(ResultsStage.TonedHorn(horn.GetColor(EMISSION)).ToString("F3"), SlotBlock(renderer, 1), "toned down as it arrives");
                Assert.AreEqual("no block", SlotBlock(renderer, 0), "only the horns' slot");

                stage.Close();
                Assert.AreEqual("no block", SlotBlock(renderer, 1), "back as it was");
            }
            finally
            {
                Object.DestroyImmediate(ghost);
            }
        }

        // A renderer's property block as text: none, or the values Open and the lights write into it
        static string Block(Renderer renderer, params int[] colours)
        {
            if (!renderer.HasPropertyBlock())
                return "no block";
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            return string.Join(" ", colours.Select(id => block.GetColor(id).ToString("F3")))
                   + (block.HasFloat(BEAM_INTENSITY) ? " intensity " + block.GetFloat(BEAM_INTENSITY).ToString("F3") : "");
        }

        // A window's own glow: its first material that glows (as ResultsStage dims it)
        static Color GlowOf(Renderer renderer)
        {
            foreach (Material material in renderer.sharedMaterials)
                if (material != null && material.HasProperty(EMISSION) && material.IsKeywordEnabled("_EMISSION"))
                    return material.GetColor(EMISSION);
            return Color.black;
        }

        // Everything Open touches, as text, so a before and after compare in one go. Windows go by their place in the
        // list, so a destroyed one can be left out
        List<string> Snapshot(ResultsStage stage)
        {
            List<string> state = new List<string> { "volume " + stage.Darkening.weight, "open " + stage.IsOpen };
            foreach (Transform part in stage.GetComponentsInChildren<Transform>(true))
                state.Add(part.name + " active " + part.gameObject.activeSelf);
            foreach (Light light in stage.GetComponentsInChildren<Light>(true))
                state.Add(light.name + " light " + light.enabled + " " + light.intensity + " " + light.color + " " + light.transform.rotation.eulerAngles.ToString("F2"));
            foreach (Renderer renderer in stage.GetComponentsInChildren<Renderer>(true))
                state.Add(renderer.name + " drawn " + renderer.enabled + " " + renderer.transform.localScale.ToString("F3") + " " + Block(renderer, BEAM_COLOUR));
            foreach (Transform one in stage.CrowdView.Members.Concat(stage.CrowdView.Guests))
                state.Add(one.name + " at " + one.position.ToString("F3") + " " + one.rotation.eulerAngles.ToString("F2"));
            state.Add("crowd " + stage.CrowdView.Mood);
            ParticleSystem confetti = stage.GetComponentInChildren<ParticleSystem>(true);
            state.Add("confetti playing " + confetti.isPlaying + " particles " + confetti.particleCount);
            for (int i = 0; i < stage.DimWhenOpen.Length; i++)
            {
                Renderer window = stage.DimWhenOpen[i];
                if (window != null)
                    state.Add("window " + i + " " + window.name + " " + Block(window, EMISSION) + " " + string.Join(",", window.sharedMaterials.Select(m => m != null ? m.name : "-")));
            }
            foreach (KeyValuePair<Renderer, int> horn in Horns())
                state.Add("horn " + horn.Key.name + " " + horn.Value + " " + SlotBlock(horn.Key, horn.Value) + " whole " + Block(horn.Key, EMISSION));
            foreach (CivilianAgent walker in Object.FindObjectsOfType<CivilianAgent>(true))
                state.Add(walker.name + " walking " + walker.gameObject.activeSelf);
            foreach (MovingPlatform platform in Object.FindObjectsOfType<MovingPlatform>(true))
                state.Add(platform.name + " moving " + platform.enabled);
            foreach (OrderBeacon beacon in Object.FindObjectsOfType<OrderBeacon>(true))
                state.Add(beacon.name + " beacon " + beacon.gameObject.activeSelf);
            return state;
        }

        // Runs the crowd's animation a few frames (Update doesn't run in Edit Mode)
        static void Animate(ResultsStage stage)
        {
            for (int frame = 0; frame < 5; frame++)
                Reflect.Invoke(stage.CrowdView, "Update");
        }

        [Test]
        public void Stage_OpenThenClose_RestoresEverything()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            OrderBeacon beacon = objects.Add<OrderBeacon>();
            List<string> before = Snapshot(stage);

            stage.Open();
            Assert.IsTrue(stage.IsOpen);
            Assert.AreEqual(1f, stage.Darkening.weight, "the surroundings darken");
            Assert.IsFalse(beacon.gameObject.activeSelf, "order beacons hide");
            Assert.IsTrue(Object.FindObjectsOfType<CivilianAgent>().Length == 0, "no pedestrian wanders");
            Assert.IsTrue(Object.FindObjectsOfType<MovingPlatform>().All(p => !p.enabled), "the platforms stop");
            Assert.Greater(stage.DimWhenOpen.Length, 0, "the mansion's windows are listed");
            int glowing = 0;
            foreach (Renderer window in stage.DimWhenOpen)
            {
                Color glow = GlowOf(window);
                Assert.AreEqual((glow * ResultsStage.DIM_EMISSION).ToString("F3"), Block(window, EMISSION), window.name + " dims to a share of its glow");
                if (glow.maxColorComponent > 0f)
                    glowing++;
            }
            Assert.Greater(glowing, 0, "some listed window glows");
            stage.LightStep(0, true, true);
            stage.LightStep(2, true);
            stage.Roam(1, stage.StepSpot(Step(1)), 1f);
            StringAssert.Contains("intensity 0.500", Block(stage.GetComponentsInChildren<Renderer>(true).First(r => r.name == "Beam" && r.enabled), BEAM_COLOUR), "a lit beam's block carries its brightness");
            stage.Confetti(true);
            stage.SetTitle("A", "B");
            foreach (CrowdMood mood in new[] { CrowdMood.Waiting, CrowdMood.LeanIn, CrowdMood.Cheer, CrowdMood.BigCheer })
            {
                stage.Crowd(mood);
                Animate(stage);
            }

            stage.Close();

            Assert.IsFalse(stage.IsOpen);
            CollectionAssert.AreEqual(before, Snapshot(stage));
            // The banner's text stays as the last results left it: the banner is hidden while closed, and every results
            // screen sets its title again before it opens
            Assert.IsFalse(stage.TitleText.gameObject.activeInHierarchy, "the banner is hidden");
            Assert.IsFalse(stage.ModeText.gameObject.activeInHierarchy, "the banner is hidden");
        }

        [Test]
        public void Stage_CrowdMoods_EachRestoredByClose()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            List<string> before = Snapshot(stage);
            foreach (CrowdMood mood in System.Enum.GetValues(typeof(CrowdMood)))
            {
                stage.Open();
                stage.Crowd(mood);
                Animate(stage);
                stage.Close();
                CollectionAssert.AreEqual(before, Snapshot(stage), "after " + mood);
            }
        }

        [Test]
        public void Stage_Close_SurvivesThingsDestroyedMeanwhile()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            GameObject walker = new GameObject("Doomed Walker");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(walker, scene);
            walker.AddComponent<CivilianAgent>();
            List<string> before = Snapshot(stage);

            stage.Open();
            Assert.IsFalse(walker.activeSelf, "the walker hides");
            Renderer window = stage.DimWhenOpen[0];
            Object.DestroyImmediate(walker);
            Object.DestroyImmediate(window.gameObject);

            Assert.DoesNotThrow(() => stage.Close());

            List<string> expected = before.Where(line => !line.StartsWith("Doomed Walker ") && !line.StartsWith("window 0 ")).ToList();
            CollectionAssert.AreEqual(expected, Snapshot(stage));
        }

        [Test]
        public void Stage_Close_WithItsOwnPartsGone_DoesNotThrow()
        {
            // As in a scene unloading: the stage's own lights, beams and show go before it closes
            OpenCourtyard();
            ResultsStage stage = Stage();
            stage.Open();
            foreach (Light light in stage.GetComponentsInChildren<Light>(true))
                Object.DestroyImmediate(light.gameObject);
            Object.DestroyImmediate(stage.transform.Find("Show").gameObject); // the podium, banner, crowd and confetti

            Assert.DoesNotThrow(() => stage.Close());
            Assert.IsFalse(stage.IsOpen);
            Assert.AreEqual(0f, stage.Darkening.weight, "the surroundings come back");
        }

        [Test]
        public void Stage_OpenTwice_CloseTwice_IsSafe()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            OrderBeacon beacon = objects.Add<OrderBeacon>();
            List<string> before = Snapshot(stage);

            stage.Close(); // never opened
            CollectionAssert.AreEqual(before, Snapshot(stage), "closing a closed stage changes nothing");

            stage.Open();
            List<string> opened = Snapshot(stage);
            stage.Open();
            CollectionAssert.AreEqual(opened, Snapshot(stage), "opening twice is opening once");
            stage.Close();
            CollectionAssert.AreEqual(before, Snapshot(stage), "closed once");
            stage.Close();
            CollectionAssert.AreEqual(before, Snapshot(stage), "closed twice");
            Assert.IsTrue(beacon.gameObject.activeSelf, "nothing left hidden");
        }

        [Test]
        public void Confetti_ReduceMotion_NoBurst_ButTheDriftStillFalls()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            ParticleSystem confetti = stage.GetComponentInChildren<ParticleSystem>(true);
            bool reduceMotion = Comfort.ReduceMotion;
            try
            {
                stage.Open();
                Comfort.ReduceMotion = true;
                stage.Confetti(true);
                Assert.IsTrue(confetti.isPlaying, "the gentle drift still falls");
                Assert.AreEqual(0, confetti.particleCount, "no burst with reduced motion");
                stage.Close();

                stage.Open();
                Comfort.ReduceMotion = false;
                stage.Confetti(true);
                Assert.Greater(confetti.particleCount, 0, "with motion on, the burst comes out at once");
                stage.Close();
            }
            finally
            {
                Comfort.ReduceMotion = reduceMotion;
            }
        }

        [Test]
        public void Stage_Roam_AllocatesNothing()
        {
            // The reveal points the roaming lights every frame
            OpenCourtyard();
            ResultsStage stage = Stage();
            stage.Open();
            Vector3 at = stage.StepSpot(Step(0));
            stage.Roam(0, at, 1f);
            stage.LightStep(0, true);

            // (System.GC's own count reads 0 under Unity's Mono: Unity's constraint measures it)
            Assert.That(() =>
            {
                for (int frame = 0; frame < 100; frame++)
                {
                    stage.Roam(frame % 2, at + Vector3.right * (frame * 0.01f), 0.5f + frame * 0.004f);
                    stage.LightStep(frame % 4, true, frame % 3 == 0);
                }
            }, UnityIs.Not.AllocatingGCMemory(), "100 frames of roaming");
            stage.Close();
        }

        [Test]
        public void Stage_BallRestsOnEachStep()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            stage.Open();

            // The player's ball as it is at the results: its real size, mass and drag, held still across (BallDriving.Freeze)
            GameObject avatar = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PLAYER_AVATAR);
            Rigidbody real = avatar.GetComponentsInChildren<Rigidbody>(true).Single(r => r.GetComponent<SphereCollider>() != null && r.GetComponent<BallDriving>() == null);
            SphereCollider realShape = real.GetComponent<SphereCollider>();
            float radius = realShape.radius * Mathf.Max(real.transform.lossyScale.x, real.transform.lossyScale.y, real.transform.lossyScale.z);
            Assert.AreEqual(ResultsStage.BALL_RADIUS, radius, 0.01f, "the stage's ball radius is the player's");

            bool simulating = Physics.autoSimulation;
            Physics.autoSimulation = false;
            List<string> off = new List<string>();
            try
            {
                foreach (RevealSpot spot in new[] { Step(0), Step(0, 1), Step(0, 2), Step(1), Step(2), Step(3) })
                {
                    GameObject ball = objects.NewGameObject("Test Ball");
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(ball, scene);
                    ball.transform.position = stage.StepSpot(spot);
                    SphereCollider shape = ball.AddComponent<SphereCollider>();
                    shape.radius = radius;
                    shape.sharedMaterial = realShape.sharedMaterial;
                    Rigidbody body = ball.AddComponent<Rigidbody>();
                    body.mass = real.mass;
                    body.drag = real.drag;
                    body.angularDrag = real.angularDrag;
                    body.constraints = RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ;

                    for (float time = 0f; time < 2f; time += Time.fixedDeltaTime)
                        Physics.Simulate(Time.fixedDeltaTime);

                    float drop = Vector3.Distance(ball.transform.position, stage.StepSpot(spot));
                    if (drop > 0.05f)
                        off.Add("step " + spot.Step + " slot " + spot.Slot + " moved " + drop.ToString("F3") + " m to " + ball.transform.position.ToString("F2"));
                    Object.DestroyImmediate(ball);
                }
            }
            finally
            {
                Physics.autoSimulation = simulating;
            }
            stage.Close();
            Assert.IsEmpty(off);
        }

        [Test]
        public void Stage_TopStepHoldsTwo()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            stage.Open();

            Vector3 left = stage.StepSpot(Step(0, 1));
            Vector3 right = stage.StepSpot(Step(0, 2));
            Assert.GreaterOrEqual(Vector3.Distance(left, right), TIE_APART);
            Bounds top = stage.GetComponentsInChildren<Collider>().Single(c => c.name == "Step 1").bounds;
            foreach (Vector3 spot in new[] { left, right })
            {
                Vector3 on = new Vector3(spot.x, top.center.y, spot.z);
                Assert.IsTrue(top.Contains(on), "over the first step: " + spot);
            }
            Assert.Less(stage.ViewportX(Step(0, 1), ASPECT, FIELD_OF_VIEW), stage.ViewportX(Step(0, 2), ASPECT, FIELD_OF_VIEW), "slot 1 is the left half");

            stage.Close();
        }

        // The courtyard and the prefab, counted
        string Count()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            string counted = "stages " + All<ResultsStage>().Count + " parts " + stage.GetComponentsInChildren<Transform>(true).Length
                             + " scene " + All<Transform>().Count + " members " + stage.CrowdView.Members.Length + " guests " + stage.CrowdView.Guests.Length
                             + " windows " + stage.DimWhenOpen.Length;
            EditorSceneManager.CloseScene(scene, true);

            OpenCity();
            counted += " | city stages " + All<ResultsStage>().Count + " screens " + All<ResultsMenu>().Count
                       + " cameras " + All<Camera>().Count + " scene " + All<Transform>().Count
                       + " at " + Stage().transform.position.ToString("F2") + " " + Stage().transform.eulerAngles.ToString("F1");
            EditorSceneManager.CloseScene(scene, true);
            return counted;
        }

        [Test]
        public void Setup_RunTwice_AddsNothingTwice()
        {
            ResultsStageSetup.Build();
            string prefab = File.ReadAllText(ResultsStageSetup.PREFAB);
            string counted = Count();

            ResultsStageSetup.Build();

            Assert.AreEqual(counted, Count());
            StringAssert.Contains("stages 1 ", counted);
            StringAssert.Contains("members 12 ", counted);
            StringAssert.Contains("guests 2 ", counted);
            StringAssert.Contains("city stages 1 screens 1 ", counted);
            Assert.AreEqual(prefab, File.ReadAllText(ResultsStageSetup.PREFAB), "the prefab comes out the same");
        }

        [Test]
        public void Banner_FitsTheLongestTitle()
        {
            OpenCourtyard();
            ResultsStage stage = Stage();
            stage.Open();
            Renderer cloth = stage.GetComponentsInChildren<Renderer>().Single(r => r.name == "Cloth");
            MeshFilter shape = cloth.GetComponent<MeshFilter>();
            float clothWidth = shape.sharedMesh.bounds.size.x * shape.transform.lossyScale.x;

            List<string> misfits = new List<string>();
            foreach (string language in LocaleCodes.All)
            {
                Loc.SetLanguage(language);
                foreach (GameMode mode in System.Enum.GetValues(typeof(GameMode)))
                {
                    stage.SetTitle(Loc.Get("results.employee"), Loc.Get(ResultsScoreRules.HeadlineKey(mode)));
                    foreach (TMP_Text line in new[] { stage.TitleText, stage.ModeText })
                    {
                        line.ForceMeshUpdate();
                        float width = line.textBounds.size.x * line.transform.lossyScale.x;
                        float room = line.rectTransform.rect.width * line.transform.lossyScale.x;
                        if (width > room + 0.001f || width > clothWidth)
                            misfits.Add(language + " " + mode + " '" + line.text + "' " + width.ToString("F2") + " m in " + room.ToString("F2"));
                    }
                }
            }
            stage.Close();

            Assert.IsEmpty(misfits);
            Assert.Greater(clothWidth, 1f, "the cloth has a width");
        }

        // ---- The show's sounds (ResultsSound): the state the code keeps is asserted, and the sources' own where they play ----

        const string RESULTS_THEME = "Assets/Audio/Audio Objects/Music/Results Theme.asset";

        ResultsSound Sound()
        {
            GameObject made = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ResultsStageSetup.PREFAB));
            objects.Keep(made);
            ResultsStage stage = made.GetComponent<ResultsStage>();
            stage.Open();
            return stage.Sound;
        }

        static float Peak(AudioClip clip)
        {
            float[] data = new float[clip.samples * clip.channels];
            Assert.IsTrue(clip.GetData(data, 0), clip.name + " can be read");
            return data.Max(sample => Mathf.Abs(sample));
        }

        [Test]
        public void Cues_AllHaveClips_AndVolumesInRange()
        {
            ResultsSound sound = Sound();
            // DrumStop ends a sound and makes none; a cue Ryan rejected would be listed here, and none was
            ResultsCue[] silent = { ResultsCue.DrumStop };
            foreach (ResultsCue cue in System.Enum.GetValues(typeof(ResultsCue)))
            {
                if (silent.Contains(cue))
                    continue;
                Assert.Less((int)cue, sound.Clips.Length, cue + " has a slot");
                Assert.IsNotNull(sound.Clips[(int)cue], cue + " has a clip");
                float volume = ResultsSound.VolumeOf(cue);
                Assert.IsTrue(volume > 0f && volume <= 1f, cue + "'s volume " + volume + " is in 0..1");
            }
            Assert.IsTrue(sound.DrumSource.loop, "the drum loops (the roll, and the slow beat once a second)");
            Assert.IsTrue(sound.MurmurSource.loop, "the murmur loops");
            Assert.IsFalse(sound.Shots.loop, "the one-shots do not");
            Assert.IsFalse(sound.Shots.playOnAwake || sound.DrumSource.playOnAwake || sound.MurmurSource.playOnAwake, "nothing starts by itself");
        }

        [Test]
        public void Sounds_FollowTheEffectsVolume()
        {
            // The options' effects slider sets the mixer's SFX parameter (SoundManager.SetSFX): the group the game's other
            // effects play through, on the game's own mixer
            ResultsSound sound = Sound();
            foreach (AudioSource source in new[] { sound.Shots, sound.DrumSource, sound.MurmurSource })
            {
                AudioMixerGroup group = source.outputAudioMixerGroup;
                Assert.IsNotNull(group, source.name + " has a mixer group");
                Assert.AreEqual(ResultsStageSetup.EFFECTS_GROUP, group.name);
                Assert.AreEqual("Mixer", group.audioMixer.name);
                Assert.IsTrue(group.audioMixer.GetFloat("SFX", out _), "the group's volume is the one the options set");
            }
        }

        [Test]
        public void Levels_CymbalAndBigCheerAreLoudest_AndTheWinnerBeatDoesNotClip()
        {
            ResultsSound sound = Sound();
            float Level(ResultsCue cue) => Peak(sound.Clips[(int)cue]) * ResultsSound.VolumeOf(cue);
            AudioObject theme = AssetDatabase.LoadAssetAtPath<AudioObject>(RESULTS_THEME);
            // The music is compressed in memory (its samples can't be read here): taken at full scale, its worst case
            // (the file measures 0.0 dB)
            float music = 1f * theme.volume;

            float winners = Mathf.Min(Level(ResultsCue.Cymbal), Level(ResultsCue.BigCheer));
            foreach (ResultsCue quieter in new[] { ResultsCue.DrumRoll, ResultsCue.DrumSlow, ResultsCue.Murmur, ResultsCue.Cheer, ResultsCue.Spotlight, ResultsCue.Tick })
                Assert.Less(Level(quieter), winners, quieter + " peaks under the cymbal and the big cheer");
            Assert.Less(Level(ResultsCue.Cheer), Level(ResultsCue.BigCheer), "an arrival's cheer is smaller than the winner's");
            Assert.Less(Level(ResultsCue.Murmur), music, "the murmur sits under the music");
            Assert.Less(Level(ResultsCue.DrumRoll), music, "the drum roll sits under the music");

            // Every peak at once, as a worst case at the Winner beat
            float sum = music + Level(ResultsCue.Cymbal) + Level(ResultsCue.BigCheer) + Level(ResultsCue.Murmur);
            Assert.Less(sum, 1f, "music + cymbal + big cheer + murmur, peaks together");
        }

        [Test]
        public void Drum_RollThenSlow_LeavesExactlyOneDrum()
        {
            ResultsSound sound = Sound();
            sound.Play(ResultsCue.DrumRoll);
            Assert.AreEqual(ResultsSound.Drum.Roll, sound.Sounding);
            Assert.AreEqual(1, sound.DrumsPlaying);
            Assert.IsTrue(sound.DrumSource.isPlaying, "the source plays (the isPlaying checks below mean something)");
            Assert.AreSame(sound.Clips[(int)ResultsCue.DrumRoll], sound.DrumSource.clip);

            sound.Play(ResultsCue.DrumSlow);
            Assert.AreEqual(1, sound.DrumsPlaying, "the roll is giving way, not joined");
            sound.Advance(ResultsSound.DRUM_FADE + 0.01f);
            Assert.AreEqual(ResultsSound.Drum.Slow, sound.Sounding);
            Assert.AreEqual(1, sound.DrumsPlaying);
            Assert.AreSame(sound.Clips[(int)ResultsCue.DrumSlow], sound.DrumSource.clip);
            Assert.AreEqual(ResultsSound.DRUM_SLOW_VOLUME, sound.DrumSource.volume, 0.001f);
        }

        [Test]
        public void Drum_Stop_LeavesNone_AfterAShortFade()
        {
            foreach (ResultsCue drum in new[] { ResultsCue.DrumRoll, ResultsCue.DrumSlow })
            {
                ResultsSound sound = Sound();
                sound.Play(drum);
                sound.Advance(0.5f);
                sound.Play(ResultsCue.DrumStop);
                Assert.Less(sound.DrumSource.volume, ResultsSound.VolumeOf(drum) + 0.001f);
                sound.Advance(ResultsSound.DRUM_FADE * 0.5f);
                Assert.IsTrue(sound.DrumSource.volume > 0f && sound.DrumSource.volume < ResultsSound.VolumeOf(drum), drum + " fades, it does not cut");
                sound.Advance(ResultsSound.DRUM_FADE);
                Assert.AreEqual(0, sound.DrumsPlaying, drum + " stopped");
                Assert.IsFalse(sound.DrumSource.isPlaying);
            }
        }

        [Test]
        public void Murmur_LoopsUnderTheShow_AndDipsUnderACheer()
        {
            ResultsSound sound = Sound();
            sound.Play(ResultsCue.Murmur);
            Assert.IsTrue(sound.Murmuring);
            Assert.AreEqual(ResultsSound.MURMUR_VOLUME, sound.MurmurNow, 0.001f);

            sound.Play(ResultsCue.Cheer);
            sound.Advance(ResultsSound.DUCK_FADE + 0.01f);
            Assert.AreEqual(ResultsSound.MURMUR_VOLUME * ResultsSound.DUCK_SHARE, sound.MurmurNow, 0.001f, "dips under a cheer");
            sound.Advance(ResultsSound.CHEER_DUCK);
            sound.Advance(ResultsSound.DUCK_FADE + 0.01f);
            Assert.AreEqual(ResultsSound.MURMUR_VOLUME, sound.MurmurNow, 0.001f, "and comes back");
            Assert.IsTrue(sound.Murmuring, "it never stopped");
        }

        [Test]
        public void Close_StopsEveryLoopAndOneShot()
        {
            GameObject made = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ResultsStageSetup.PREFAB));
            objects.Keep(made);
            ResultsStage stage = made.GetComponent<ResultsStage>();
            stage.Open();
            foreach (ResultsCue cue in new[] { ResultsCue.Murmur, ResultsCue.DrumRoll, ResultsCue.Cymbal, ResultsCue.BigCheer, ResultsCue.Tick })
                stage.Cue(cue);
            Assert.IsTrue(stage.Sound.Murmuring);

            stage.Close();
            Assert.IsFalse(stage.Sound.Murmuring, "the murmur");
            Assert.AreEqual(0, stage.Sound.DrumsPlaying, "the drum");
            foreach (AudioSource source in new[] { stage.Sound.Shots, stage.Sound.DrumSource, stage.Sound.MurmurSource })
                Assert.IsFalse(source.isPlaying, source.name);
            Assert.AreEqual(ResultsSound.MURMUR_VOLUME, stage.Sound.MurmurSource.volume, 0.001f, "the dip is forgotten");
        }

        [Test]
        public void Tick_IsRateLimited()
        {
            ResultsSound sound = Sound();
            float gap = 1f / ResultsSound.MAX_TICKS_PER_SECOND;
            sound.Play(ResultsCue.Tick, 10f);
            sound.Play(ResultsCue.Tick, 10f + gap * 0.5f);
            sound.Play(ResultsCue.Tick, 10f + gap * 0.9f);
            Assert.AreEqual(1, sound.TicksPlayed, "a fast count does not buzz");
            sound.Play(ResultsCue.Tick, 10f + gap * 1.01f);
            Assert.AreEqual(2, sound.TicksPlayed, "the next one after the gap");

            // A second of every-frame cues at 100 a second sounds about the limit, and no more
            ResultsSound busy = Sound();
            for (int frame = 0; frame < 100; frame++)
                busy.Play(ResultsCue.Tick, 20f + frame * 0.01f);
            Assert.LessOrEqual(busy.TicksPlayed, (int)ResultsSound.MAX_TICKS_PER_SECOND + 1);
            Assert.GreaterOrEqual(busy.TicksPlayed, (int)ResultsSound.MAX_TICKS_PER_SECOND - 2);
        }
    }
}
