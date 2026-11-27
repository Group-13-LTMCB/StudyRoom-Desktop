using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using CozyFocus.UI;
using CozyFocus.Gameplay;

namespace CozyFocus.Editor
{
    public static class CozyCampSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/CozyCampScene.unity";
        private const string MaterialFolder = "Assets/Art/Materials/CozyCamp";

        // Prefab asset paths
        private const string NatureTree01 = "Assets/SimpleNaturePack/Prefabs/Tree_01.prefab";
        private const string NatureTree02 = "Assets/SimpleNaturePack/Prefabs/Tree_02.prefab";
        private const string NatureTree03 = "Assets/SimpleNaturePack/Prefabs/Tree_03.prefab";
        private const string NatureTree04 = "Assets/SimpleNaturePack/Prefabs/Tree_04.prefab";
        private const string NatureBush01 = "Assets/SimpleNaturePack/Prefabs/Bush_01.prefab";
        private const string NatureBush02 = "Assets/SimpleNaturePack/Prefabs/Bush_02.prefab";
        private const string NatureBush03 = "Assets/SimpleNaturePack/Prefabs/Bush_03.prefab";
        private const string NatureRock01 = "Assets/SimpleNaturePack/Prefabs/Rock_01.prefab";
        private const string NatureRock02 = "Assets/SimpleNaturePack/Prefabs/Rock_02.prefab";
        private const string NatureRock03 = "Assets/SimpleNaturePack/Prefabs/Rock_03.prefab";
        private const string NatureGrass01 = "Assets/SimpleNaturePack/Prefabs/Grass_01.prefab";
        private const string NatureFlowers01 = "Assets/SimpleNaturePack/Prefabs/Flowers_01.prefab";

        private const string AptDesk = "Assets/Brick Project Studio/Apartment Kit/_Prefabs/Furniture/Living Room/Table_Computer_01.prefab";
        private const string AptChair = "Assets/Brick Project Studio/Apartment Kit/_Prefabs/Furniture/Living Room/Chair_Apt_01.prefab";
        private const string AptCloset = "Assets/Brick Project Studio/Apartment Kit/_Prefabs/Furniture/Bedroom/Dresser Closet_01.prefab";
        private const string AptDeskLamp = "Assets/Brick Project Studio/Apartment Kit/_Prefabs/Props/Lighting/Lamp_Table_Apt_01.prefab";

        [InitializeOnLoadMethod]
        private static void AutoRebuildOnCompile()
        {
            EditorApplication.delayCall += () =>
            {
                string marker = "Assets/Scenes/.rebuilt_v2_assets";
                if (!File.Exists(marker))
                {
                    File.WriteAllText(marker, "done");
                    BuildScene();
                }
            };
        }

        [MenuItem("Tools/CozyFocus/Build Cozy Camp Scene", priority = 10)]
        public static void BuildScene()
        {
            EnsureDirectories();

            // Create new scene or open existing
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Setup Materials
            var materials = CreateOrLoadMaterials();

            // 2. Setup Lighting & Sky
            SetupLighting(materials);

            // 3. Setup Camera
            SetupCamera();

            // 4. Create Environment Hierarchy
            GameObject envRoot = new GameObject("--- ENVIRONMENT ---");
            CreateGroundAndRiver(envRoot.transform, materials);
            CreateNaturalPerimeter(envRoot.transform, materials);

            // 5. Create Plaza & Pathways
            GameObject plazaRoot = new GameObject("--- PLAZA ---");
            CreatePlazaAndRoads(plazaRoot.transform, materials);

            // 6. Create Plots (Camps)
            GameObject plotsRoot = new GameObject("--- PLOTS ---");
            CreateAllPlots(plotsRoot.transform, materials);

            // 7. Save Scene
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"<color=#66FF66>[CozyFocus]</color> Successfully built Cozy Camp Scene with authentic assets at: {ScenePath}!");
        }

        private static void EnsureDirectories()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");

            if (!AssetDatabase.IsValidFolder("Assets/Art"))
                AssetDatabase.CreateFolder("Assets", "Art");

            if (!AssetDatabase.IsValidFolder("Assets/Art/Materials"))
                AssetDatabase.CreateFolder("Assets/Art", "Materials");

            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Art/Materials", "CozyCamp");
        }

        #region Material Management
        public class MaterialPalette
        {
            public Material Grass;
            public Material Stone;
            public Material StoneBorder;
            public Material River;
            public Material Wood;
            public Material StreetLampMetal;
            public Material LampGlow;
            public Material LeafRust;
            public Material LeafOrange;
            public Material HotspotGlow;
            public Material BadgeBg;
            public Material SquadPink;
        }

        private static MaterialPalette CreateOrLoadMaterials()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");

            var p = new MaterialPalette
            {
                Grass = GetOrCreateMat("M_Grass", litShader, new Color(0.12f, 0.22f, 0.14f)),
                Stone = GetOrCreateMat("M_Stone", litShader, new Color(0.42f, 0.46f, 0.52f)),
                StoneBorder = GetOrCreateMat("M_StoneBorder", litShader, new Color(0.28f, 0.31f, 0.36f)),
                River = GetOrCreateMat("M_River", litShader, new Color(0.12f, 0.28f, 0.48f)),
                Wood = GetOrCreateMat("M_Wood", litShader, new Color(0.32f, 0.20f, 0.14f)),
                StreetLampMetal = GetOrCreateMat("M_LampMetal", litShader, new Color(0.10f, 0.12f, 0.14f)),
                LampGlow = GetOrCreateMat("M_LampGlow", unlitShader, new Color(1.0f, 0.90f, 0.60f)),
                LeafRust = GetOrCreateMat("M_LeafRust", unlitShader, new Color(0.45f, 0.18f, 0.10f)),
                LeafOrange = GetOrCreateMat("M_LeafOrange", unlitShader, new Color(0.78f, 0.40f, 0.15f)),
                HotspotGlow = GetOrCreateMat("M_HotspotGlow", unlitShader, Color.white),
                BadgeBg = GetOrCreateMat("M_BadgeBg", unlitShader, new Color(1.0f, 0.97f, 0.90f)),
                SquadPink = GetOrCreateMat("M_SquadPink", unlitShader, new Color(0.96f, 0.65f, 0.73f))
            };

            return p;
        }

        private static Material GetOrCreateMat(string name, Shader shader, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { color = color };
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", color);

                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.color = color;
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", color);
            }
            return mat;
        }
        #endregion

        #region Lighting & Camera
        private static void SetupLighting(MaterialPalette mats)
        {
            GameObject lightRoot = new GameObject("--- LIGHTING ---");

            // Directional Moonlight
            GameObject moonObj = new GameObject("MoonLight_Directional");
            moonObj.transform.parent = lightRoot.transform;
            moonObj.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            var moon = moonObj.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.25f, 0.35f, 0.50f);
            moon.intensity = 0.35f;
            moon.shadows = LightShadows.Soft;

            // Street Lamps on the path towards the river
            CreateStreetLamp(lightRoot.transform, new Vector3(7.4f, 0f, 1.2f), mats);
            CreateStreetLamp(lightRoot.transform, new Vector3(7.0f, 0f, -2.6f), mats);
        }

        private static void CreateStreetLamp(Transform parent, Vector3 pos, MaterialPalette mats)
        {
            GameObject lamp = new GameObject("StreetLamp");
            lamp.transform.parent = parent;
            lamp.transform.position = pos;

            // Pole
            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            pole.transform.parent = lamp.transform;
            pole.transform.localPosition = new Vector3(0, 1.5f, 0);
            pole.transform.localScale = new Vector3(0.12f, 1.5f, 0.12f);
            pole.GetComponent<MeshRenderer>().sharedMaterial = mats.StreetLampMetal;

            // Lantern Head
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.name = "Lantern";
            head.transform.parent = lamp.transform;
            head.transform.localPosition = new Vector3(0, 3.1f, 0);
            head.transform.localScale = new Vector3(0.45f, 0.55f, 0.45f);
            head.GetComponent<MeshRenderer>().sharedMaterial = mats.LampGlow;

            // Warm Point Light
            GameObject lightObj = new GameObject("WarmLight");
            lightObj.transform.parent = lamp.transform;
            lightObj.transform.localPosition = new Vector3(0, 2.9f, 0);
            var pl = lightObj.AddComponent<Light>();
            pl.type = LightType.Point;
            pl.color = new Color(1.0f, 0.88f, 0.60f); // Warm cozy amber
            pl.range = 9.0f;
            pl.intensity = 2.4f;
            pl.shadows = LightShadows.Soft;
        }

        private static void SetupCamera()
        {
            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            // Classic Isometric top-down angle
            camObj.transform.position = new Vector3(0f, 19.5f, -16.5f);
            camObj.transform.rotation = Quaternion.Euler(49f, 0f, 0f);

            var cam = camObj.AddComponent<Camera>();
            cam.fieldOfView = 30f; // Narrow FOV for flat isometric look
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.12f, 0.10f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 150f;

            camObj.AddComponent<AudioListener>();
        }
        #endregion

        #region Environment
        private static void CreateGroundAndRiver(Transform parent, MaterialPalette mats)
        {
            // Ground Plane
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground_Grass";
            ground.transform.parent = parent;
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(7.0f, 1f, 7.0f); // 70x70m
            ground.GetComponent<MeshRenderer>().sharedMaterial = mats.Grass;

            // River on the East edge
            GameObject river = GameObject.CreatePrimitive(PrimitiveType.Plane);
            river.name = "River_Water";
            river.transform.parent = parent;
            river.transform.position = new Vector3(25f, -0.05f, 0f);
            river.transform.localScale = new Vector3(1.8f, 1f, 7.0f);
            river.GetComponent<MeshRenderer>().sharedMaterial = mats.River;

            // Riverbank edge
            GameObject bank = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bank.name = "RiverBank";
            bank.transform.parent = parent;
            bank.transform.position = new Vector3(16f, 0.02f, 0f);
            bank.transform.localScale = new Vector3(0.5f, 0.15f, 70f);
            bank.GetComponent<MeshRenderer>().sharedMaterial = mats.StoneBorder;

            // Add decorative rocks along the riverbank using SimpleNaturePack rocks
            Vector3[] rockPositions = new Vector3[]
            {
                new Vector3(15.6f, 0f, 12f),
                new Vector3(15.8f, 0f, 7f),
                new Vector3(15.5f, 0f, 1.5f),
                new Vector3(15.7f, 0f, -4.5f),
                new Vector3(15.6f, 0f, -10f)
            };

            for (int i = 0; i < rockPositions.Length; i++)
            {
                string rockPath = (i % 2 == 0) ? NatureRock01 : (i % 3 == 0) ? NatureRock02 : NatureRock03;
                InstantiateAsset(rockPath, parent, rockPositions[i], Quaternion.Euler(0, i * 45f, 0), Vector3.one * (1.2f + (i % 3) * 0.3f));
            }
        }

        private static void CreateNaturalPerimeter(Transform parent, MaterialPalette mats)
        {
            GameObject natureGroup = new GameObject("PerimeterNature");
            natureGroup.transform.parent = parent;

            // Real tree prefabs from SimpleNaturePack
            string[] treePrefabs = new string[] { NatureTree01, NatureTree02, NatureTree03, NatureTree04 };
            Vector3[] treePositions = new Vector3[]
            {
                new Vector3(-16f, 0, 14f),
                new Vector3(-13f, 0, 18f),
                new Vector3(-7f, 0, 20f),
                new Vector3(2f, 0, 22f),
                new Vector3(-18f, 0, 6f),
                new Vector3(-19f, 0, -5f),
                new Vector3(-16f, 0, -14f),
                new Vector3(-9f, 0, -18f),
                new Vector3(4f, 0, -19f),
                new Vector3(13f, 0, -16f)
            };

            for (int i = 0; i < treePositions.Length; i++)
            {
                string treePath = treePrefabs[i % treePrefabs.Length];
                float scale = 1.0f + (i % 3) * 0.2f;
                InstantiateAsset(treePath, natureGroup.transform, treePositions[i], Quaternion.Euler(0, i * 37f, 0), Vector3.one * scale);
            }

            // Scatter bushes and grass tufts
            Vector3[] bushPositions = new Vector3[]
            {
                new Vector3(-14f, 0, 10f),
                new Vector3(-11f, 0, 15f),
                new Vector3(-5f, 0, 17f),
                new Vector3(6f, 0, 18f),
                new Vector3(-15f, 0, -10f),
                new Vector3(10f, 0, -12f)
            };

            for (int i = 0; i < bushPositions.Length; i++)
            {
                string bushPath = (i % 2 == 0) ? NatureBush01 : NatureBush02;
                InstantiateAsset(bushPath, natureGroup.transform, bushPositions[i], Quaternion.Euler(0, i * 60f, 0), Vector3.one * 1.2f);
                InstantiateAsset(NatureGrass01, natureGroup.transform, bushPositions[i] + new Vector3(1f, 0, 0.5f), Quaternion.identity, Vector3.one * 1.5f);
            }
        }
        #endregion

        #region Plaza & Roads
        private static void CreatePlazaAndRoads(Transform parent, MaterialPalette mats)
        {
            // Center Plaza Courtyard (Circular stone ring)
            GameObject plazaDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            plazaDisc.name = "Plaza_CenterFloor";
            plazaDisc.transform.parent = parent;
            plazaDisc.transform.position = new Vector3(0, 0.01f, 0);
            plazaDisc.transform.localScale = new Vector3(11f, 0.02f, 11f);
            plazaDisc.GetComponent<MeshRenderer>().sharedMaterial = mats.Stone;

            // Plaza Outer Border Ring
            GameObject plazaBorder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            plazaBorder.name = "Plaza_OuterBorder";
            plazaBorder.transform.parent = parent;
            plazaBorder.transform.position = new Vector3(0, 0.005f, 0);
            plazaBorder.transform.localScale = new Vector3(11.8f, 0.02f, 11.8f);
            plazaBorder.GetComponent<MeshRenderer>().sharedMaterial = mats.StoneBorder;

            // Central Planter (Shrub / tree mound)
            GameObject planter = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            planter.name = "Central_Planter";
            planter.transform.parent = parent;
            planter.transform.position = new Vector3(0, 0.08f, 0);
            planter.transform.localScale = new Vector3(3.4f, 0.1f, 3.4f);
            planter.GetComponent<MeshRenderer>().sharedMaterial = mats.StoneBorder;

            // Center Bush & Flower assets from SimpleNaturePack
            InstantiateAsset(NatureBush01, planter.transform, new Vector3(0.2f, 0.1f, 0f), Quaternion.identity, Vector3.one * 1.4f);
            InstantiateAsset(NatureBush02, planter.transform, new Vector3(-0.3f, 0.1f, -0.2f), Quaternion.Euler(0, 45, 0), Vector3.one * 1.2f);
            InstantiateAsset(NatureFlowers01, planter.transform, new Vector3(0f, 0.1f, 0.4f), Quaternion.identity, Vector3.one * 1.5f);

            // Connecting Paths to plots
            CreatePath(parent, new Vector3(0, 0.015f, 7.5f), new Vector3(2.4f, 0.02f, 4.5f), mats.Stone); // North
            CreatePath(parent, new Vector3(6.5f, 0.015f, 5.5f), new Vector3(2.4f, 0.02f, 4.0f), mats.Stone, 45f); // North-East
            CreatePath(parent, new Vector3(6.5f, 0.015f, -5.5f), new Vector3(2.4f, 0.02f, 4.0f), mats.Stone, -45f); // South-East
            CreatePath(parent, new Vector3(-6.5f, 0.015f, -5.5f), new Vector3(2.4f, 0.02f, 4.0f), mats.Stone, 45f); // South-West
            CreatePath(parent, new Vector3(-7.5f, 0.015f, 0f), new Vector3(4.5f, 0.02f, 2.4f), mats.Stone); // West
            CreatePath(parent, new Vector3(9.5f, 0.015f, 0f), new Vector3(8.0f, 0.02f, 3.6f), mats.Stone); // East towards river & lamps
        }

        private static void CreatePath(Transform parent, Vector3 pos, Vector3 size, Material mat, float rotY = 0f)
        {
            GameObject path = GameObject.CreatePrimitive(PrimitiveType.Cube);
            path.name = "Path_Walkway";
            path.transform.parent = parent;
            path.transform.position = pos;
            path.transform.rotation = Quaternion.Euler(0, rotY, 0);
            path.transform.localScale = size;
            path.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }
        #endregion

        #region Plots & Hotspots
        private static void CreateAllPlots(Transform parent, MaterialPalette mats)
        {
            // 1. My Home Plot (Top-Right: ~ X=8.5, Z=8.5)
            CreateMyHomePlot(parent, new Vector3(9.0f, 0f, 8.5f), mats);

            // 2. North Squad Plot (Top: ~ X=0, Z=11.5)
            CreateSquadPlot(parent, new Vector3(0f, 0f, 11.5f), "Invite your squad\n4 open", true, mats);

            // 3. West Squad Plot (Left: ~ X=-10.5, Z=0)
            CreateSquadPlot(parent, new Vector3(-10.5f, 0f, 0f), "+", false, mats);

            // 4. South-West Squad Plot (~ X=-6.5, Z=-10.0)
            CreateSquadPlot(parent, new Vector3(-6.5f, 0f, -10.0f), "+", false, mats);

            // 5. South-East Squad Plot (~ X=7.5, Z=-10.0)
            CreateSquadPlot(parent, new Vector3(7.5f, 0f, -10.0f), "+", false, mats);
        }

        private static void CreateFencePerimeter(Transform parent, float width, float length, MaterialPalette mats)
        {
            GameObject fence = new GameObject("Fence");
            fence.transform.parent = parent;
            fence.transform.localPosition = Vector3.zero;

            float halfW = width * 0.5f;
            float halfL = length * 0.5f;

            // 4 Corner Posts
            CreatePost(fence.transform, new Vector3(-halfW, 0, halfL), mats.Wood);
            CreatePost(fence.transform, new Vector3(halfW, 0, halfL), mats.Wood);
            CreatePost(fence.transform, new Vector3(-halfW, 0, -halfL), mats.Wood);
            CreatePost(fence.transform, new Vector3(halfW, 0, -halfL), mats.Wood);

            // Side rope rails (3 sides closed, entrance side open)
            CreateRope(fence.transform, new Vector3(0, 0.45f, halfL), new Vector3(width, 0.05f, 0.05f), mats.Wood);
            CreateRope(fence.transform, new Vector3(-halfW, 0.45f, 0), new Vector3(0.05f, 0.05f, length), mats.Wood);
            CreateRope(fence.transform, new Vector3(halfW, 0.45f, 0), new Vector3(0.05f, 0.05f, length), mats.Wood);
        }

        private static void CreatePost(Transform parent, Vector3 localPos, Material mat)
        {
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "FencePost";
            post.transform.parent = parent;
            post.transform.localPosition = localPos + new Vector3(0, 0.35f, 0);
            post.transform.localScale = new Vector3(0.12f, 0.35f, 0.12f);
            post.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static void CreateRope(Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject rope = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rope.name = "FenceRope";
            rope.transform.parent = parent;
            rope.transform.localPosition = localPos;
            rope.transform.localScale = scale;
            rope.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static void CreateMyHomePlot(Transform parent, Vector3 pos, MaterialPalette mats)
        {
            GameObject plot = new GameObject("Plot_MyHome");
            plot.transform.parent = parent;
            plot.transform.position = pos;

            CreateFencePerimeter(plot.transform, 6.5f, 6.5f, mats);

            // Authentic Study Desk from Brick Project Studio
            GameObject deskObj = InstantiateAsset(AptDesk, plot.transform, new Vector3(-1.0f, 0f, 0.5f), Quaternion.Euler(0, 180f, 0), Vector3.one * 1.1f);
            
            // Authentic Chair from Brick Project Studio
            InstantiateAsset(AptChair, plot.transform, new Vector3(-1.0f, 0f, -0.4f), Quaternion.Euler(0, 0f, 0), Vector3.one * 1.1f);

            // Table Lamp on Desk
            InstantiateAsset(AptDeskLamp, plot.transform, new Vector3(-1.4f, 0.85f, 0.5f), Quaternion.identity, Vector3.one * 1.0f);

            // Authentic Closet from Brick Project Studio
            InstantiateAsset(AptCloset, plot.transform, new Vector3(1.8f, 0f, 1.2f), Quaternion.Euler(0, -90f, 0), Vector3.one * 1.1f);

            // Scatter fallen autumn leaves
            System.Random rnd = new System.Random(42);
            for (int i = 0; i < 28; i++)
            {
                float rx = (float)(rnd.NextDouble() * 5.0 - 2.5);
                float rz = (float)(rnd.NextDouble() * 5.0 - 2.5);
                float rot = (float)(rnd.NextDouble() * 360.0);
                Material leafMat = (i % 2 == 0) ? mats.LeafRust : mats.LeafOrange;

                GameObject leaf = GameObject.CreatePrimitive(PrimitiveType.Quad);
                leaf.name = "FallenLeaf";
                leaf.transform.parent = plot.transform;
                leaf.transform.localPosition = new Vector3(rx, 0.02f, rz);
                leaf.transform.localRotation = Quaternion.Euler(90f, rot, 0f);
                leaf.transform.localScale = new Vector3(0.35f, 0.22f, 1f);
                leaf.GetComponent<MeshRenderer>().sharedMaterial = leafMat;
                Object.DestroyImmediate(leaf.GetComponent<Collider>());
            }

            // Interactive Hotspots in MyHome
            CreateHotspotPrompt(plot.transform, new Vector3(-1.0f, 1.1f, 0.5f), "Study", "Sit at your desk", mats);
            CreateHotspotPrompt(plot.transform, new Vector3(1.8f, 2.2f, 1.2f), "Closet", "", mats);
            CreatePlotHeaderBadge(plot.transform, new Vector3(0f, 3.2f, 0f), "🏠 My Home", mats);
        }

        private static void CreateSquadPlot(Transform parent, Vector3 pos, string label, bool isLargeBanner, MaterialPalette mats)
        {
            GameObject plot = new GameObject("Plot_Squad");
            plot.transform.parent = parent;
            plot.transform.position = pos;

            CreateFencePerimeter(plot.transform, 6.0f, 6.0f, mats);

            // Add grass details inside plots
            InstantiateAsset(NatureGrass01, plot.transform, new Vector3(1.5f, 0, 1.5f), Quaternion.identity, Vector3.one * 1.2f);
            InstantiateAsset(NatureGrass01, plot.transform, new Vector3(-1.5f, 0, -1.2f), Quaternion.identity, Vector3.one * 1.0f);

            if (isLargeBanner)
            {
                CreatePlotHeaderBadge(plot.transform, new Vector3(0f, 3.2f, 0f), "👥 " + label, mats);
            }
            else
            {
                CreatePinkAvatarPin(plot.transform, new Vector3(0f, 2.2f, 0f), mats);
            }
        }

        private static void CreateHotspotPrompt(Transform parent, Vector3 localPos, string title, string subtext, MaterialPalette mats)
        {
            GameObject hotspot = new GameObject($"Prompt_{title}");
            hotspot.transform.parent = parent;
            hotspot.transform.localPosition = localPos;

            // Anchor Glowing Dot
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "AnchorDot";
            dot.transform.parent = hotspot.transform;
            dot.transform.localPosition = Vector3.zero;
            dot.transform.localScale = Vector3.one * 0.22f;
            dot.GetComponent<MeshRenderer>().sharedMaterial = mats.HotspotGlow;

            // Hotspot logic
            var prompt = hotspot.AddComponent<WorldSpacePrompt>();

            // UI Speech Bubble
            GameObject bubble = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bubble.name = "SpeechBubble";
            bubble.transform.parent = hotspot.transform;
            bubble.transform.localPosition = new Vector3(0, 0.45f, 0);
            bubble.transform.localScale = new Vector3(1.6f, 0.55f, 1f);
            bubble.GetComponent<MeshRenderer>().sharedMaterial = mats.BadgeBg;
            Object.DestroyImmediate(bubble.GetComponent<Collider>());

            // Add Billboard so it faces the camera
            bubble.AddComponent<BillboardUI>();

            // Text Label
            GameObject textObj = new GameObject("Label");
            textObj.transform.parent = bubble.transform;
            textObj.transform.localPosition = new Vector3(0, 0, -0.01f);
            textObj.transform.localScale = Vector3.one * 0.08f;
            var textMesh = textObj.AddComponent<TextMesh>();
            textMesh.text = string.IsNullOrEmpty(subtext) ? title : $"{title}\n{subtext}";
            textMesh.fontSize = 28;
            textMesh.alignment = TextAlignment.Center;
            textMesh.anchor = TextAnchor.MiddleCenter;
            textMesh.color = new Color(0.25f, 0.15f, 0.10f);
        }

        private static void CreatePlotHeaderBadge(Transform parent, Vector3 localPos, string text, MaterialPalette mats)
        {
            GameObject badge = new GameObject("PlotHeaderBadge");
            badge.transform.parent = parent;
            badge.transform.localPosition = localPos;

            // Glowing anchor dot
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "AnchorDot";
            dot.transform.parent = badge.transform;
            dot.transform.localPosition = Vector3.zero;
            dot.transform.localScale = Vector3.one * 0.25f;
            dot.GetComponent<MeshRenderer>().sharedMaterial = mats.HotspotGlow;

            // Capsule/Badge background
            GameObject bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bg.name = "BadgePlate";
            bg.transform.parent = badge.transform;
            bg.transform.localPosition = new Vector3(0, 0.55f, 0);
            bg.transform.localScale = new Vector3(2.4f, 0.7f, 1f);
            bg.GetComponent<MeshRenderer>().sharedMaterial = mats.BadgeBg;
            Object.DestroyImmediate(bg.GetComponent<Collider>());

            bg.AddComponent<BillboardUI>();

            // Text Label
            GameObject textObj = new GameObject("BadgeText");
            textObj.transform.parent = bg.transform;
            textObj.transform.localPosition = new Vector3(0, 0, -0.01f);
            textObj.transform.localScale = Vector3.one * 0.08f;
            var tm = textObj.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 26;
            tm.alignment = TextAlignment.Center;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = new Color(0.3f, 0.18f, 0.1f);
        }

        private static void CreatePinkAvatarPin(Transform parent, Vector3 localPos, MaterialPalette mats)
        {
            GameObject pin = new GameObject("AvatarPin");
            pin.transform.parent = parent;
            pin.transform.localPosition = localPos;

            // Anchor dot
            GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "AnchorDot";
            dot.transform.parent = pin.transform;
            dot.transform.localPosition = Vector3.zero;
            dot.transform.localScale = Vector3.one * 0.22f;
            dot.GetComponent<MeshRenderer>().sharedMaterial = mats.HotspotGlow;

            // Circular pink badge
            GameObject circle = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            circle.name = "PinCircle";
            circle.transform.parent = pin.transform;
            circle.transform.localPosition = new Vector3(0, 0.55f, 0);
            circle.transform.localScale = new Vector3(0.65f, 0.65f, 0.1f);
            circle.GetComponent<MeshRenderer>().sharedMaterial = mats.SquadPink;

            circle.AddComponent<BillboardUI>();

            // Plus icon text
            GameObject plusObj = new GameObject("PlusIcon");
            plusObj.transform.parent = circle.transform;
            plusObj.transform.localPosition = new Vector3(0, 0, -0.55f);
            plusObj.transform.localScale = Vector3.one * 0.2f;
            var tm = plusObj.AddComponent<TextMesh>();
            tm.text = "+";
            tm.fontSize = 42;
            tm.alignment = TextAlignment.Center;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.color = Color.white;
        }

        private static GameObject InstantiateAsset(string assetPath, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[CozyFocus] Missing asset at path: {assetPath}");
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            if (instance == null)
            {
                instance = Object.Instantiate(prefab, parent);
            }

            instance.transform.localPosition = localPos;
            instance.transform.localRotation = localRot;
            instance.transform.localScale = localScale;

            // Ensure materials are compatible with URP
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit != null)
            {
                foreach (var renderer in instance.GetComponentsInChildren<Renderer>())
                {
                    var mats = renderer.sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        if (mats[m] != null && mats[m].shader != null && (mats[m].shader.name == "Standard" || !mats[m].shader.name.StartsWith("Universal Render Pipeline")))
                        {
                            mats[m].shader = urpLit;
                        }
                    }
                }
            }

            return instance;
        }
        #endregion
    }
}
