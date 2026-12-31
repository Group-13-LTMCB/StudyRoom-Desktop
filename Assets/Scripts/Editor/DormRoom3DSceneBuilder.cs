using System.Collections.Generic;
using System.IO;
using CozyFocus.Gameplay;
using CozyFocus.UI;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace CozyFocus.Editor
{
    /// <summary>
    /// Builds Assets/Scenes/DormRoom.unity in full 3D from the approved Kenney, KayKit,
    /// Tiny Treats, and Ultimate House Interior prefabs/FBXs according to the DormRoom concept.
    /// Does not modify any other scene or script.
    /// </summary>
    public static class DormRoom3DSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/DormRoom.unity";
        private const string MaterialFolder = "Assets/Art/Materials/DormRoom3D";

        // Room dimensions: 8m x 8m spacious floor centered at (0, 0, 0) -> X in [-4, +4], Z in [-4, +4]
        private const float RoomSize = 8.0f;
        private const float HalfRoom = RoomSize * 0.5f; // 4.0m
        private const float WallHeight = 2.90f;
        private const float WallThickness = 0.20f;

        // Approved asset paths
        private const string KayKitFbxDir = "Assets/KayKit_Furniture_Bits_1.0_FREE/Assets/fbx (unity)/";
        private const string KayKitFbxFallbackDir = "Assets/KayKit_Furniture_Bits_1.0_FREE/Assets/fbx/";
        private const string KayKitTexturePath = "Assets/KayKit_Furniture_Bits_1.0_FREE/Assets/texture/furniturebits_texture.png";

        private const string KenneyFbxDir = "Assets/kenney_furniture-kit/Models/FBX format/";

        private const string TinyTreatsFbxPath = "Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx(unity)/monstera_plant_medium_potted.fbx";
        private const string TinyTreatsFbxFallbackPath = "Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx/monstera_plant_medium_potted.fbx";
        private const string TinyTreatsTexturePath = "Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/Textures/tiny_treats_texture_1.png";

        private const string UltimateFbxDir = "Assets/Ultimate House Interior Pack - June 2020/FBX/";

        private const string MiniSimpleCharPrefabPath = "Assets/Mini Simple Characters Demo/Prefabs/mini simple demo_01.prefab";
        private const string MiniSimpleCharTexPath = "Assets/Mini Simple Characters Demo/Materials/Mini Simple Characters_texture.png";
        private const string MiniSimpleCharAnimFbxPath = "Assets/Mini Simple Characters Demo/Models/Animations/mini simple characters animations.fbx";

        private sealed class Palette
        {
            public Material KayKitAtlas;
            public Material TinyTreatsAtlas;
            public Material FloorWood;
            public Material FloorEdge;
            public Material WallCream;
            public Material WallSage;
            public Material TrimCream;
            public Material WoodWarm;
            public Material WoodDark;
            public Material WindowGlass;
            public Material DoormatSage;
            public Material RugCream;
            public Material WallArt1;
            public Material WallArt2;
            public Material LaptopMetal;
            public Material LaptopScreen;
            public Material BookCoral;
            public Material BookSage;
            public Material BookMustard;
            public Material FairyCord;
            public Material FairyBulbEmissive;
            public readonly Dictionary<string, Material> ConvertedCache = new Dictionary<string, Material>();
        }

        [MenuItem("Tools/CozyFocus/Build DormRoom 3D (From Concept)")]
        public static void BuildDormRoom3D()
        {
            EnsureFolder("Assets/Scenes");
            EnsureFolder("Assets/Art");
            EnsureFolder("Assets/Art/Materials");
            EnsureFolder(MaterialFolder);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "DormRoom";

            Palette palette = BuildPalette();

            GameObject root = new GameObject("DormRoom_3D");

            // 1. Floor (6x6m) + 2 Walls (Back wall Z=+3, Right wall X=+3)
            GameObject architecture = CreateChild(root, "Architecture");
            BuildFloor6x6(architecture.transform, palette);
            BuildTwoWalls(architecture.transform, palette);

            // 2. Furniture & Props per approved concept layout
            GameObject furniture = CreateChild(root, "Furniture");
            BuildBedArea(furniture.transform, palette);
            BuildStudyArea(furniture.transform, palette);
            BuildRightWallProps(furniture.transform, palette);
            BuildCenterRug(furniture.transform, palette);

            // 3. Cozy Decor (Wall Frames + String Lights)
            GameObject decor = CreateChild(root, "Decor");
            BuildWallFrames(decor.transform, palette);
            BuildStringLights(decor.transform, palette);

            // 4. Navigation, click colliders (sit at desk) and the playable Mini Simple Character
            Vector3 startPos = new Vector3(-0.40f, 0f, -0.60f);
            SetupNavigationAndInteraction(root, architecture, furniture, decor, out Transform studySpotClick, out Vector3 seatPos, out Vector3 standPos);
            ClickMarkerEffect dormClickMarker = CreateDormClickMarker(root.transform);
            ClickToMoveController playerCtm = CreatePlayer(root.transform, startPos, studySpotClick, seatPos, standPos, dormClickMarker);

            // 5. Free-roam follow camera (Animal Crossing style) & Warm Lighting
            Camera mainCam = SetupFollowCamera(root.transform, startPos);
            SetupLighting(root.transform);

            // 6. Interactive Atmosphere (Morning / Sunset / NightRain + Rain/Dust VFX), Focus Camera & HUD
            SetupAtmosphereAndFocusSystems(root, architecture, furniture, decor, mainCam, playerCtm);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[DormRoom3DSceneBuilder] Built 3D DormRoom successfully at {ScenePath}");
        }

        // =====================================================================
        // Architecture: 6x6 Floor + 2 Walls (Back Z=+3 & Right X=+3)
        // =====================================================================

        private static void BuildFloor6x6(Transform parent, Palette p)
        {
            GameObject floorRoot = CreateChild(parent, "Floor_6x6");

            // Base plinth beneath the 6x6 wooden floor
            GameObject plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plinth.name = "Floor_DioramaPlinth";
            plinth.transform.SetParent(floorRoot.transform, false);
            plinth.transform.position = new Vector3(0f, -0.14f, 0f);
            plinth.transform.localScale = new Vector3(RoomSize + 0.12f, 0.24f, RoomSize + 0.12f);
            ApplyMaterial(plinth, p.FloorEdge);

            // Continuous warm wood-plank floor (no harsh tile grid seams)
            GameObject woodFloor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            woodFloor.name = "Floor_WoodPlanks_6x6";
            woodFloor.transform.SetParent(floorRoot.transform, false);
            woodFloor.transform.position = new Vector3(0f, -0.02f, 0f);
            woodFloor.transform.localScale = new Vector3(RoomSize, 0.04f, RoomSize);
            ApplyMaterial(woodFloor, p.FloorWood);
        }

        private static void BuildTwoWalls(Transform parent, Palette p)
        {
            GameObject wallsRoot = CreateChild(parent, "Walls_2Sides");

            // --- BACK WALL (Z = +4, X from -4 to +4) with wide 3x3 cozy window at X in [-1.85, -0.35] ---
            GameObject backWallRoot = CreateChild(wallsRoot, "BackWall_North");
            float winMinX = -1.85f;
            float winMaxX = -0.35f;
            float winCx = (winMinX + winMaxX) * 0.5f; // -1.10
            float winW = winMaxX - winMinX;           // 1.50m
            float winBottomY = 1.02f;
            float winTopY = 2.40f;
            float winH = winTopY - winBottomY;        // 1.38m
            float winCy = (winBottomY + winTopY) * 0.5f;
            float backZ = HalfRoom + WallThickness * 0.5f;

            // Left solid wall [-3.0, -1.25]
            float leftW = winMinX - (-HalfRoom);
            float leftCx = -HalfRoom + leftW * 0.5f;
            CreateFallbackWallSegment(backWallRoot.transform, "BackWall_Left", new Vector3(leftCx, WallHeight * 0.5f, backZ), new Vector3(leftW, WallHeight, WallThickness), p.WallCream);
            AddWainscotingPanel(backWallRoot.transform, "BackWainscot_Left", new Vector3(leftCx, 0.46f, HalfRoom - 0.012f), new Vector3(leftW + 0.004f, 0.92f, 0.024f), p);

            // Right solid wall [+0.15, +3.0]
            float rightW = HalfRoom - winMaxX;
            float rightCx = winMaxX + rightW * 0.5f;
            CreateFallbackWallSegment(backWallRoot.transform, "BackWall_Right", new Vector3(rightCx, WallHeight * 0.5f, backZ), new Vector3(rightW, WallHeight, WallThickness), p.WallCream);
            AddWainscotingPanel(backWallRoot.transform, "BackWainscot_Right", new Vector3(rightCx, 0.46f, HalfRoom - 0.012f), new Vector3(rightW + 0.004f, 0.92f, 0.024f), p);

            // Wall above window & below window
            float headerH = WallHeight - winTopY;
            CreateFallbackWallSegment(backWallRoot.transform, "BackWall_WinHeader", new Vector3(winCx, winTopY + headerH * 0.5f, backZ), new Vector3(winW, headerH, WallThickness), p.WallCream);
            CreateFallbackWallSegment(backWallRoot.transform, "BackWall_WinLower", new Vector3(winCx, winBottomY * 0.5f, backZ), new Vector3(winW, winBottomY, WallThickness), p.WallCream);
            AddWainscotingPanel(backWallRoot.transform, "BackWainscot_Win", new Vector3(winCx, 0.46f, HalfRoom - 0.012f), new Vector3(winW + 0.004f, 0.92f, 0.024f), p);

            // Transparent tinted window glass (lets 3D exterior trees & animated rain show right through!)
            GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "Window_TransparentGlass";
            glass.transform.SetParent(backWallRoot.transform, false);
            glass.transform.position = new Vector3(winCx, winCy, HalfRoom + WallThickness * 0.52f);
            glass.transform.rotation = Quaternion.identity;
            glass.transform.localScale = new Vector3(winW - 0.06f, winH - 0.06f, 1f);
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            ApplyMaterial(glass, CreateOrUpdateUrpGlassMaterial("M_Dorm3D_ClearGlass", new Color(0.78f, 0.88f, 1.0f, 0.14f)));

            // Real 3D Exterior Diorama outside the window (3D stylized trees + distant sky backdrop)
            BuildExteriorOutsideWindow(wallsRoot.transform, p);

            // Crisp White Outer Window Frame + Deep Sill
            CreateTrimBar(backWallRoot.transform, "Window_FrameTop", new Vector3(winCx, winTopY + 0.03f, HalfRoom + 0.02f), new Vector3(winW + 0.14f, 0.07f, 0.12f), p.TrimCream);
            CreateTrimBar(backWallRoot.transform, "Window_FrameLeft", new Vector3(winMinX - 0.03f, winCy, HalfRoom + 0.02f), new Vector3(0.07f, winH + 0.04f, 0.12f), p.TrimCream);
            CreateTrimBar(backWallRoot.transform, "Window_FrameRight", new Vector3(winMaxX + 0.03f, winCy, HalfRoom + 0.02f), new Vector3(0.07f, winH + 0.04f, 0.12f), p.TrimCream);
            CreateTrimBar(backWallRoot.transform, "Window_Sill", new Vector3(winCx, winBottomY - 0.02f, HalfRoom - 0.04f), new Vector3(winW + 0.20f, 0.06f, 0.22f), p.TrimCream);

            // 3x3 Cozy White Window Mullions (2 vertical, 2 horizontal + thicker center sash)
            float thirdW = (winW - 0.08f) / 3f;
            float thirdH = (winH - 0.08f) / 3f;
            float mullionZ = HalfRoom + 0.08f;
            CreateTrimBar(backWallRoot.transform, "Window_MullionV1", new Vector3(winMinX + 0.04f + thirdW, winCy, mullionZ), new Vector3(0.032f, winH - 0.06f, 0.045f), p.TrimCream);
            CreateTrimBar(backWallRoot.transform, "Window_MullionV2", new Vector3(winMaxX - 0.04f - thirdW, winCy, mullionZ), new Vector3(0.032f, winH - 0.06f, 0.045f), p.TrimCream);
            CreateTrimBar(backWallRoot.transform, "Window_MullionH_Mid", new Vector3(winCx, winCy, mullionZ - 0.005f), new Vector3(winW - 0.06f, 0.055f, 0.055f), p.TrimCream);
            CreateTrimBar(backWallRoot.transform, "Window_MullionH_Top", new Vector3(winCx, winCy + thirdH * 0.78f, mullionZ), new Vector3(winW - 0.06f, 0.028f, 0.042f), p.TrimCream);
            CreateTrimBar(backWallRoot.transform, "Window_MullionH_Bot", new Vector3(winCx, winCy - thirdH * 0.78f, mullionZ), new Vector3(winW - 0.06f, 0.028f, 0.042f), p.TrimCream);

            // Crown molding & baseboard along Back Wall
            CreateTrimBar(backWallRoot.transform, "BackWall_Crown", new Vector3(0f, WallHeight + 0.04f, backZ), new Vector3(RoomSize + WallThickness, 0.08f, WallThickness + 0.06f), p.TrimCream);
            CreateTrimBar(backWallRoot.transform, "BackWall_Baseboard", new Vector3(0f, 0.06f, HalfRoom - 0.022f), new Vector3(RoomSize, 0.12f, 0.032f), p.TrimCream);

            // --- RIGHT WALL (X = +4, Z from +4 down to -4) with clean doorway cutout at Z in [+0.20, +1.15] ---
            GameObject rightWallRoot = CreateChild(wallsRoot, "RightWall_East");
            float doorMinZ = 0.20f;
            float doorMaxZ = 1.15f;
            float doorCz = (doorMinZ + doorMaxZ) * 0.5f; // +0.675
            float doorW = doorMaxZ - doorMinZ;           // 0.95m
            float doorTopY = 2.08f;
            float rightX = HalfRoom + WallThickness * 0.5f;

            // Back section [doorMaxZ, +3.0]
            float rBackLen = HalfRoom - doorMaxZ;
            float rBackCz = doorMaxZ + rBackLen * 0.5f;
            CreateFallbackWallSegment(rightWallRoot.transform, "RightWall_Back", new Vector3(rightX, WallHeight * 0.5f, rBackCz), new Vector3(WallThickness, WallHeight, rBackLen), p.WallCream);
            AddWainscotingPanel(rightWallRoot.transform, "RightWainscot_Back", new Vector3(HalfRoom - 0.012f, 0.46f, rBackCz), new Vector3(0.024f, 0.92f, rBackLen + 0.004f), p);

            // Front section [-3.0, doorMinZ]
            float rFrontLen = doorMinZ - (-HalfRoom);
            float rFrontCz = -HalfRoom + rFrontLen * 0.5f;
            CreateFallbackWallSegment(rightWallRoot.transform, "RightWall_Front", new Vector3(rightX, WallHeight * 0.5f, rFrontCz), new Vector3(WallThickness, WallHeight, rFrontLen), p.WallCream);
            AddWainscotingPanel(rightWallRoot.transform, "RightWainscot_Front", new Vector3(HalfRoom - 0.012f, 0.46f, rFrontCz), new Vector3(0.024f, 0.92f, rFrontLen + 0.004f), p);

            // Header above doorway
            float doorHeaderH = WallHeight - doorTopY;
            CreateFallbackWallSegment(rightWallRoot.transform, "RightWall_DoorHeader", new Vector3(rightX, doorTopY + doorHeaderH * 0.5f, doorCz), new Vector3(WallThickness, doorHeaderH, doorW), p.WallCream);

            // Crown molding & baseboard along Right Wall (split cleanly around doorway)
            CreateTrimBar(rightWallRoot.transform, "RightWall_Crown", new Vector3(rightX, WallHeight + 0.04f, 0f), new Vector3(WallThickness + 0.06f, 0.08f, RoomSize + WallThickness), p.TrimCream);
            CreateTrimBar(rightWallRoot.transform, "RightWall_Baseboard_Back", new Vector3(HalfRoom - 0.022f, 0.06f, rBackCz), new Vector3(0.032f, 0.12f, rBackLen), p.TrimCream);
            CreateTrimBar(rightWallRoot.transform, "RightWall_Baseboard_Front", new Vector3(HalfRoom - 0.022f, 0.06f, rFrontCz), new Vector3(0.032f, 0.12f, rFrontLen), p.TrimCream);

            // Clean architectural corner pillar joining Back Wall and Right Wall at (+3, +3)
            CreateFallbackWallSegment(wallsRoot.transform, "WallCorner_NE", new Vector3(rightX, WallHeight * 0.5f, backZ), new Vector3(WallThickness, WallHeight, WallThickness), p.WallCream);
            CreateTrimBar(wallsRoot.transform, "WallCorner_Crown", new Vector3(rightX, WallHeight + 0.04f, backZ), new Vector3(WallThickness + 0.06f, 0.08f, WallThickness + 0.06f), p.TrimCream);

            // --- ENCLOSED SINGLE-SIDED WEST WALL (X=-3, faces +X) & SOUTH WALL (Z=-3, faces +Z) + CEILING ---
            // Back-face culling keeps these 100% transparent from the outside camera while sealing the room inside!
            GameObject enclosedRoot = CreateChild(wallsRoot, "EnclosedWalls_OneSided");
            float upperH = WallHeight - 0.92f;
            float upperCy = 0.92f + upperH * 0.5f;

            // West Wall (X = -3, facing +X -> Euler(0, -90, 0))
            CreateOneSidedQuad(enclosedRoot.transform, "WestWall_Upper", new Vector3(-HalfRoom, upperCy, 0f), Quaternion.Euler(0f, -90f, 0f), new Vector3(RoomSize, upperH, 1f), p.WallCream);
            CreateOneSidedQuad(enclosedRoot.transform, "WestWall_Wainscot", new Vector3(-HalfRoom, 0.46f, 0f), Quaternion.Euler(0f, -90f, 0f), new Vector3(RoomSize, 0.92f, 1f), p.WallSage);

            // South Wall (Z = -3, facing +Z -> Euler(0, 180, 0))
            CreateOneSidedQuad(enclosedRoot.transform, "SouthWall_Upper", new Vector3(0f, upperCy, -HalfRoom), Quaternion.Euler(0f, 180f, 0f), new Vector3(RoomSize, upperH, 1f), p.WallCream);
            CreateOneSidedQuad(enclosedRoot.transform, "SouthWall_Wainscot", new Vector3(0f, 0.46f, -HalfRoom), Quaternion.Euler(0f, 180f, 0f), new Vector3(RoomSize, 0.92f, 1f), p.WallSage);

            // Ceiling (Y = WallHeight, facing -Y -> Euler(-90, 0, 0))
            CreateOneSidedQuad(enclosedRoot.transform, "Ceiling_OneSided", new Vector3(0f, WallHeight, 0f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(RoomSize, RoomSize, 1f), p.TrimCream);
        }

        private static void CreateOneSidedQuad(Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            q.transform.SetParent(parent, false);
            q.transform.position = pos;
            q.transform.rotation = rot;
            q.transform.localScale = scale;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            ApplyMaterial(q, mat);
        }

        private static void BuildExteriorOutsideWindow(Transform parent, Palette p)
        {
            GameObject ext = CreateChild(parent, "Exterior_OutsideWindow");

            // Distant sky plane far outside the window (tinted dynamically by DormAtmosphereController)
            GameObject sky = GameObject.CreatePrimitive(PrimitiveType.Quad);
            sky.name = "Exterior_SkyBackdrop";
            sky.transform.SetParent(ext.transform, false);
            sky.transform.position = new Vector3(-1.10f, 2.3f, HalfRoom + 7.5f);
            sky.transform.rotation = Quaternion.identity;
            sky.transform.localScale = new Vector3(16f, 9f, 1f);
            Object.DestroyImmediate(sky.GetComponent<Collider>());
            ApplyMaterial(sky, p.WindowGlass);

            Material trunkMat = CreateOrUpdateUrpLitMaterial("M_Dorm3D_ExtTrunk", Hex("#4C392C"), 0.08f);
            Material leafDark = CreateOrUpdateUrpLitMaterial("M_Dorm3D_ExtLeafDark", Hex("#2C4A3E"), 0.10f);
            Material leafMid = CreateOrUpdateUrpLitMaterial("M_Dorm3D_ExtLeafMid", Hex("#3D634E"), 0.12f);

            // 3D stylized low-poly trees outside the window for real depth & parallax
            CreateStylizedExteriorTree(ext.transform, "ExtTree_LeftNear", new Vector3(-2.15f, 0.2f, HalfRoom + 1.95f), 1.10f, trunkMat, leafMid, leafDark);
            CreateStylizedExteriorTree(ext.transform, "ExtTree_RightNear", new Vector3(0.10f, 0.1f, HalfRoom + 2.25f), 1.20f, trunkMat, leafDark, leafMid);
            CreateStylizedExteriorTree(ext.transform, "ExtTree_CenterFar", new Vector3(-1.10f, 0.0f, HalfRoom + 4.10f), 1.50f, trunkMat, leafDark, leafMid);
            CreateStylizedExteriorTree(ext.transform, "ExtTree_LeftFar", new Vector3(-3.00f, 0.0f, HalfRoom + 4.40f), 1.40f, trunkMat, leafMid, leafDark);
        }

        private static void CreateStylizedExteriorTree(Transform parent, string name, Vector3 basePos, float scale, Material trunkMat, Material leafA, Material leafB)
        {
            GameObject tree = CreateChild(parent, name);
            tree.transform.position = basePos;

            GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            trunk.transform.SetParent(tree.transform, false);
            trunk.transform.localPosition = new Vector3(0f, 0.85f * scale, 0f);
            trunk.transform.localScale = new Vector3(0.22f * scale, 0.85f * scale, 0.22f * scale);
            Object.DestroyImmediate(trunk.GetComponent<Collider>());
            ApplyMaterial(trunk, trunkMat);

            Vector3[] puffs =
            {
                new Vector3(0f, 1.75f, 0f),
                new Vector3(-0.42f, 1.48f, 0.15f),
                new Vector3(0.42f, 1.52f, -0.10f),
                new Vector3(0.10f, 2.18f, 0.05f),
                new Vector3(-0.22f, 1.98f, -0.18f)
            };
            float[] radii = { 0.82f, 0.62f, 0.65f, 0.58f, 0.54f };

            for (int i = 0; i < puffs.Length; i++)
            {
                GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                puff.name = $"Canopy_{i}";
                puff.transform.SetParent(tree.transform, false);
                puff.transform.localPosition = puffs[i] * scale;
                puff.transform.localScale = Vector3.one * (radii[i] * scale);
                Object.DestroyImmediate(puff.GetComponent<Collider>());
                ApplyMaterial(puff, (i % 2 == 0) ? leafA : leafB);
            }
        }

        // =====================================================================
        // Furniture: Bed (Left Corner), Study Desk + Chair (By Window), Bookcase + Door (Right)
        // =====================================================================

        private static void BuildBedArea(Transform parent, Palette p)
        {
            GameObject area = CreateChild(parent, "BedArea_LeftCorner");

            // 1. Single Bed (KayKit bed_single_A) in back-left corner, headboard against Back Wall (Z = +3)
            GameObject bedPrefab = LoadKayKit("bed_single_A.fbx");
            Bounds bedBounds = new Bounds(new Vector3(-2.15f, 0.45f, 1.75f), new Vector3(1.25f, 0.9f, 2.1f));
            if (bedPrefab != null)
            {
                GameObject bed = InstantiatePrefab(bedPrefab, area.transform, "Bed_Single");
                bed.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                ScaleToTargetLengthZ(bed, 2.15f);
                PlaceOnFloor(bed, new Vector3(-2.15f, 0f, 1.80f));
                AlignBoundsMaxZ(bed, HalfRoom - 0.06f);
                AlignBoundsMinX(bed, -HalfRoom + 0.18f);
                ApplyMaterialToAll(bed, p.KayKitAtlas);
                bedBounds = CalculateBounds(bed);
            }

            // 2. Pillows (KayKit pillow_A & pillow_B) resting at the head of the bed
            GameObject pillowAPrefab = LoadKayKit("pillow_A.fbx");
            if (pillowAPrefab != null)
            {
                GameObject pillowA = InstantiatePrefab(pillowAPrefab, area.transform, "Pillow_A");
                pillowA.transform.rotation = Quaternion.Euler(-15f, 175f, 0f);
                ScaleToTargetWidthX(pillowA, 0.48f);
                float mattressTopY = bedBounds.min.y + bedBounds.size.y * 0.58f;
                PlaceOnFloor(pillowA, new Vector3(bedBounds.center.x - 0.22f, mattressTopY, bedBounds.max.z - 0.34f));
                ApplyMaterialToAll(pillowA, p.KayKitAtlas);
            }

            GameObject pillowBPrefab = LoadKayKit("pillow_B.fbx");
            if (pillowBPrefab != null)
            {
                GameObject pillowB = InstantiatePrefab(pillowBPrefab, area.transform, "Pillow_B");
                pillowB.transform.rotation = Quaternion.Euler(-12f, 188f, 0f);
                ScaleToTargetWidthX(pillowB, 0.44f);
                float mattressTopY = bedBounds.min.y + bedBounds.size.y * 0.58f;
                PlaceOnFloor(pillowB, new Vector3(bedBounds.center.x + 0.20f, mattressTopY, bedBounds.max.z - 0.42f));
                ApplyMaterialToAll(pillowB, p.KayKitAtlas);
            }

            // 3. Nightstand (Ultimate House NightStand_1.fbx wrapped in upright container to preserve Z-up FBX root transform)
            GameObject nightStandPrefab = LoadAssetAtPath(UltimateFbxDir + "NightStand_1.fbx");
            if (nightStandPrefab != null)
            {
                GameObject ns = CreateChild(area.transform, "NightStand");
                InstantiatePrefab(nightStandPrefab, ns.transform, "NightStand_Model");
                ns.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                ScaleToTargetHeight(ns, 0.56f);
                PlaceOnFloor(ns, new Vector3(bedBounds.max.x + 0.36f, 0f, HalfRoom - 0.36f));
                AlignBoundsMaxZ(ns, HalfRoom - 0.08f);
                ApplyMaterialToAll(ns, p.WoodWarm);
            }
        }

        private static void BuildStudyArea(Transform parent, Palette p)
        {
            GameObject area = CreateChild(parent, "StudyArea_ByWindow");

            // 1. Desk (Kenney desk) next to the window toward the back-right corner (matching concept)
            GameObject deskPrefab = LoadAssetAtPath(KenneyFbxDir + "desk.fbx");
            Bounds deskBounds = new Bounds(new Vector3(1.55f, 0.38f, 3.45f), new Vector3(1.65f, 0.78f, 0.78f));
            if (deskPrefab != null)
            {
                GameObject desk = InstantiatePrefab(deskPrefab, area.transform, "StudyDesk");
                desk.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                ScaleToTargetWidthX(desk, 1.65f);
                PlaceOnFloor(desk, new Vector3(1.55f, 0f, 3.45f));
                AlignBoundsMaxZ(desk, HalfRoom - 0.08f);
                ApplyMaterialToAll(desk, p.WoodWarm);
                deskBounds = CalculateBounds(desk);
            }

            float deskTopY = deskBounds.max.y;

            // 2. Wooden Chair (KayKit chair_A_wood) tucked in front of desk, facing the desk
            GameObject chairPrefab = LoadKayKit("chair_A_wood.fbx");
            if (chairPrefab != null)
            {
                GameObject chair = InstantiatePrefab(chairPrefab, area.transform, "StudyChair");
                // KayKit chair: backrest at -Z, seat front at +Z -> yaw ~0 faces the desk (+Z, wall side)
                chair.transform.rotation = Quaternion.Euler(0f, 6f, 0f);
                ScaleToTargetHeight(chair, 0.90f);
                PlaceOnFloor(chair, new Vector3(KneeholeCenterX(deskBounds), 0f, deskBounds.min.z - 0.24f));
                ApplyMaterialToAll(chair, p.KayKitAtlas);
            }

            // 3. Sleek Matte Cozy Laptop (replaces glaring Kenney laptop) + Ceramic Coffee Mug
            BuildCozyLaptopAndMug(area.transform, deskBounds, p);

            // 4. Stack of Books (Kenney books) on left side of desk
            GameObject booksPrefab = LoadAssetAtPath(KenneyFbxDir + "books.fbx");
            if (booksPrefab != null)
            {
                GameObject books = InstantiatePrefab(booksPrefab, area.transform, "DeskBooks");
                books.transform.rotation = Quaternion.Euler(0f, 18f, 0f);
                ScaleToTargetWidthX(books, 0.30f);
                PlaceOnFloor(books, new Vector3(deskBounds.min.x + 0.24f, deskTopY, deskBounds.center.z - 0.02f));
                ConvertMaterialsToUrp(books, p, p.BookCoral);
            }

            // 5. Table Lamp (KayKit lamp_table) on right corner of desk
            GameObject lampPrefab = LoadKayKit("lamp_table.fbx");
            if (lampPrefab != null)
            {
                GameObject lamp = InstantiatePrefab(lampPrefab, area.transform, "DeskLamp");
                lamp.transform.rotation = Quaternion.Euler(0f, -35f, 0f);
                ScaleToTargetHeight(lamp, 0.42f);
                PlaceOnFloor(lamp, new Vector3(deskBounds.max.x - 0.14f, deskTopY, deskBounds.max.z - 0.18f));
                ApplyMaterialToAll(lamp, p.KayKitAtlas);

                // Warm desk lamp fill light without point-light soft shadows (avoids 6 cubemap passes/frame; sun & window spot cast room shadows)
                GameObject lampLightGo = CreateChild(lamp, "DeskLamp_PointLight");
                lampLightGo.transform.position = new Vector3(deskBounds.max.x - 0.18f, deskTopY + 0.30f, deskBounds.max.z - 0.24f);
                Light l = lampLightGo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1.0f, 0.78f, 0.46f);
                l.intensity = 1.95f;
                l.range = 4.0f;
                l.shadows = LightShadows.None;
            }
        }

        private static void BuildCozyLaptopAndMug(Transform parent, Bounds deskBounds, Palette p)
        {
            float deskTopY = deskBounds.max.y;
            float cx = KneeholeCenterX(deskBounds) - 0.06f;
            float cz = deskBounds.center.z + 0.02f;

            Material bodyMat = CreateOrUpdateUrpLitMaterial("M_Dorm3D_LaptopBody", Hex("#7A7E85"), 0.22f);
            Material keyMat = CreateOrUpdateUrpLitMaterial("M_Dorm3D_LaptopKeys", Hex("#34363A"), 0.14f);
            Material screenMat = CreateOrUpdateUrpLitMaterial("M_Dorm3D_LaptopDisplay", Color.white, 0.12f, CreateLaptopScreenTexture(), Hex("#9BB2D6"), 0.18f);

            GameObject laptop = CreateChild(parent, "CozyLaptop");
            laptop.transform.position = new Vector3(cx, deskTopY, cz);
            laptop.transform.rotation = Quaternion.Euler(0f, -4f, 0f);

            // Slim matte aluminum base
            GameObject baseDeck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            baseDeck.name = "BaseDeck";
            baseDeck.transform.SetParent(laptop.transform, false);
            baseDeck.transform.localPosition = new Vector3(0f, 0.008f, 0f);
            baseDeck.transform.localScale = new Vector3(0.38f, 0.016f, 0.26f);
            Object.DestroyImmediate(baseDeck.GetComponent<Collider>());
            ApplyMaterial(baseDeck, bodyMat);

            // Recessed dark matte keyboard & trackpad
            GameObject keys = GameObject.CreatePrimitive(PrimitiveType.Cube);
            keys.name = "Keyboard";
            keys.transform.SetParent(laptop.transform, false);
            keys.transform.localPosition = new Vector3(0f, 0.0165f, 0.025f);
            keys.transform.localScale = new Vector3(0.32f, 0.003f, 0.12f);
            Object.DestroyImmediate(keys.GetComponent<Collider>());
            ApplyMaterial(keys, keyMat);

            GameObject trackpad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            trackpad.name = "Trackpad";
            trackpad.transform.SetParent(laptop.transform, false);
            trackpad.transform.localPosition = new Vector3(0f, 0.0163f, -0.075f);
            trackpad.transform.localScale = new Vector3(0.10f, 0.002f, 0.065f);
            Object.DestroyImmediate(trackpad.GetComponent<Collider>());
            ApplyMaterial(trackpad, keyMat);

            // Angled screen lid hinged at the back (+Z) edge
            GameObject lidPivot = CreateChild(laptop, "LidPivot");
            lidPivot.transform.localPosition = new Vector3(0f, 0.016f, 0.126f);
            lidPivot.transform.localRotation = Quaternion.Euler(-16f, 0f, 0f);

            GameObject lidBack = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lidBack.name = "LidShell";
            lidBack.transform.SetParent(lidPivot.transform, false);
            lidBack.transform.localPosition = new Vector3(0f, 0.125f, 0f);
            lidBack.transform.localScale = new Vector3(0.38f, 0.25f, 0.012f);
            Object.DestroyImmediate(lidBack.GetComponent<Collider>());
            ApplyMaterial(lidBack, bodyMat);

            // Crisp dark-mode study display (Quad front face is -Z -> faces the seated student cleanly)
            GameObject screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name = "DisplayScreen";
            screen.transform.SetParent(lidPivot.transform, false);
            screen.transform.localPosition = new Vector3(0f, 0.125f, -0.007f);
            screen.transform.localRotation = Quaternion.identity;
            screen.transform.localScale = new Vector3(0.35f, 0.22f, 1f);
            Object.DestroyImmediate(screen.GetComponent<Collider>());
            ApplyMaterial(screen, screenMat);

            // Cozy ceramic coffee mug next to the laptop
            Material mugMat = CreateOrUpdateUrpLitMaterial("M_Dorm3D_MugCream", Hex("#E8DEC8"), 0.25f);
            Material coffeeMat = CreateOrUpdateUrpLitMaterial("M_Dorm3D_Coffee", Hex("#4E3222"), 0.35f);
            GameObject mug = CreateChild(parent, "CozyCoffeeMug");
            mug.transform.position = new Vector3(cx - 0.28f, deskTopY, cz - 0.06f);

            GameObject cup = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cup.name = "Cup";
            cup.transform.SetParent(mug.transform, false);
            cup.transform.localPosition = new Vector3(0f, 0.042f, 0f);
            cup.transform.localScale = new Vector3(0.078f, 0.042f, 0.078f);
            Object.DestroyImmediate(cup.GetComponent<Collider>());
            ApplyMaterial(cup, mugMat);

            GameObject coffee = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coffee.name = "CoffeeTop";
            coffee.transform.SetParent(mug.transform, false);
            coffee.transform.localPosition = new Vector3(0f, 0.080f, 0f);
            coffee.transform.localScale = new Vector3(0.066f, 0.004f, 0.066f);
            Object.DestroyImmediate(coffee.GetComponent<Collider>());
            ApplyMaterial(coffee, coffeeMat);

            // Subtle rising warm steam above the coffee mug
            GameObject steamGo = CreateChild(mug, "CoffeeSteam");
            steamGo.transform.localPosition = new Vector3(0f, 0.095f, 0f);
            ParticleSystem steamPs = steamGo.AddComponent<ParticleSystem>();
            var smain = steamPs.main;
            smain.playOnAwake = true;
            smain.loop = true;
            smain.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.2f);
            smain.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.11f);
            smain.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f);
            smain.startColor = new Color(1f, 0.98f, 0.94f, 0.24f);
            smain.maxParticles = 14;
            smain.simulationSpace = ParticleSystemSimulationSpace.World;
            var sem = steamPs.emission;
            sem.rateOverTime = 5f;
            var ssh = steamPs.shape;
            ssh.shapeType = ParticleSystemShapeType.Circle;
            ssh.radius = 0.024f;
            var spsr = steamGo.GetComponent<ParticleSystemRenderer>();
            spsr.sharedMaterial = CreateOrUpdateUrpParticleMaterial("M_Dorm3D_CoffeeSteam", new Color(1f, 0.98f, 0.94f, 0.26f));

            // Small cozy cactus on the window sill if Tiny Treats asset exists
            GameObject cactusPrefab = LoadAssetAtPath("Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx(unity)/cacti_plant_pot_small.fbx")
                                   ?? LoadAssetAtPath("Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx/cacti_plant_pot_small.fbx");
            if (cactusPrefab != null)
            {
                GameObject cactus = InstantiatePrefab(cactusPrefab, parent, "WindowSill_Cactus");
                ScaleToTargetHeight(cactus, 0.24f);
                PlaceOnFloor(cactus, new Vector3(-0.55f, 1.03f, HalfRoom - 0.06f));
                ApplyMaterialToAll(cactus, p.TinyTreatsAtlas);
            }
        }

        private static Texture2D CreateLaptopScreenTexture()
        {
            const int w = 256;
            const int h = 160;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color bg = Hex("#1F2530");
            Color sidebar = Hex("#171C24");
            Color accent = Hex("#7CB887");
            Color textLine = Hex("#8C96A8");
            Color titleLine = Hex("#D8DEE9");

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color px = x < 54 ? sidebar : bg;
                    // Top bar
                    if (y > h - 16) px = Hex("#141820");
                    // Subtle note/code lines
                    if (x >= 68 && x <= 190 && y >= 112 && y <= 120) px = titleLine;
                    if (x >= 68 && x <= 225 && (y == 94 || y == 95 || y == 80 || y == 81 || y == 66 || y == 67)) px = textLine;
                    if (x >= 68 && x <= 175 && (y == 52 || y == 53 || y == 38 || y == 39)) px = textLine;
                    // Small green focus indicator pill on sidebar
                    if (x >= 12 && x <= 42 && y >= 112 && y <= 122) px = accent;
                    tex.SetPixel(x, y, px);
                }
            }
            tex.Apply();
            return SaveProceduralTexture("T_Dorm3D_LaptopScreen", tex);
        }

        private static void BuildRightWallProps(Transform parent, Palette p)
        {
            GameObject area = CreateChild(parent, "RightWall_BookcaseAndDoor");

            // 1. Low Open Bookcase (Kenney bookcaseOpenLow) on Right Wall right beside the desk corner
            GameObject bookcasePrefab = LoadAssetAtPath(KenneyFbxDir + "bookcaseOpenLow.fbx");
            if (bookcasePrefab != null)
            {
                GameObject bc = InstantiatePrefab(bookcasePrefab, area.transform, "Bookcase_Right");
                bc.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                ScaleToTargetHeight(bc, 1.08f);
                PlaceOnFloor(bc, new Vector3(HalfRoom - 0.26f, 0f, 2.35f));
                AlignBoundsMaxX(bc, HalfRoom - 0.06f);
                ApplyMaterialToAll(bc, p.WoodWarm);

                // Populate bookcase top & shelves with colorful cozy book stacks
                GameObject booksPrefab = LoadAssetAtPath(KenneyFbxDir + "books.fbx");
                if (booksPrefab != null)
                {
                    Bounds bcBounds = CalculateBounds(bc);
                    GameObject topBooks = InstantiatePrefab(booksPrefab, area.transform, "Bookcase_TopBooks");
                    topBooks.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                    ScaleToTargetWidthX(topBooks, 0.26f);
                    PlaceOnFloor(topBooks, new Vector3(bcBounds.center.x, bcBounds.max.y, bcBounds.center.z + 0.18f));
                    ApplyMaterialToAll(topBooks, p.BookSage);

                    GameObject midBooks = InstantiatePrefab(booksPrefab, area.transform, "Bookcase_MidBooks");
                    midBooks.transform.rotation = Quaternion.Euler(0f, -86f, 0f);
                    ScaleToTargetWidthX(midBooks, 0.24f);
                    PlaceOnFloor(midBooks, new Vector3(bcBounds.center.x, bcBounds.min.y + bcBounds.size.y * 0.50f, bcBounds.center.z - 0.14f));
                    ApplyMaterialToAll(midBooks, p.BookCoral);

                    GameObject lowBooks = InstantiatePrefab(booksPrefab, area.transform, "Bookcase_LowBooks");
                    lowBooks.transform.rotation = Quaternion.Euler(0f, -94f, 0f);
                    ScaleToTargetWidthX(lowBooks, 0.24f);
                    PlaceOnFloor(lowBooks, new Vector3(bcBounds.center.x, bcBounds.min.y + bcBounds.size.y * 0.14f, bcBounds.center.z + 0.12f));
                    ApplyMaterialToAll(lowBooks, p.BookMustard);
                }
            }

            // 2. Wooden Door (Ultimate House Door_1.fbx wrapped in upright container) cleanly nested in Right Wall doorway cutout (Z in [+0.20, +1.15])
            GameObject doorPrefab = LoadAssetAtPath(UltimateFbxDir + "Door_1.fbx")
                                 ?? LoadAssetAtPath(KenneyFbxDir + "doorwayFront.fbx");
            if (doorPrefab != null)
            {
                GameObject door = CreateChild(area.transform, "DormDoor_Right");
                InstantiatePrefab(doorPrefab, door.transform, "DormDoor_Model");
                door.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                ScaleToTargetHeight(door, 2.06f);
                PlaceOnFloor(door, new Vector3(HalfRoom + 0.08f, 0f, 0.675f));
                ApplyMaterialToAll(door, p.WoodWarm);

                // Clean white door frame around the doorway
                CreateTrimBar(area.transform, "DoorFrame_Top", new Vector3(HalfRoom + 0.01f, 2.10f, 0.675f), new Vector3(0.09f, 0.07f, 1.05f), p.TrimCream);
                CreateTrimBar(area.transform, "DoorFrame_Left", new Vector3(HalfRoom + 0.01f, 1.04f, 1.17f), new Vector3(0.09f, 2.10f, 0.065f), p.TrimCream);
                CreateTrimBar(area.transform, "DoorFrame_Right", new Vector3(HalfRoom + 0.01f, 1.04f, 0.18f), new Vector3(0.09f, 2.10f, 0.065f), p.TrimCream);
            }

            // 3. Doormat (Kenney rugDoormat) on floor right in front of the door
            GameObject doormatPrefab = LoadAssetAtPath(KenneyFbxDir + "rugDoormat.fbx");
            if (doormatPrefab != null)
            {
                GameObject mat = InstantiatePrefab(doormatPrefab, area.transform, "Doormat");
                mat.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                ScaleToTargetLengthZ(mat, 0.96f);
                PlaceOnFloor(mat, new Vector3(HalfRoom - 0.50f, 0.004f, 0.675f));
                ApplyMaterialToAll(mat, p.DoormatSage);
            }

            // 4. Potted Monstera (Tiny Treats monstera_plant_medium_potted) next to door toward front-right
            GameObject plantPrefab = LoadAssetAtPath(TinyTreatsFbxPath)
                                  ?? LoadAssetAtPath(TinyTreatsFbxFallbackPath);
            if (plantPrefab != null)
            {
                GameObject plant = InstantiatePrefab(plantPrefab, area.transform, "Monstera_Potted");
                plant.transform.rotation = Quaternion.Euler(0f, -35f, 0f);
                ScaleToTargetHeight(plant, 1.05f);
                PlaceOnFloor(plant, new Vector3(HalfRoom - 0.55f, 0f, -0.75f));
                ApplyMaterialToAll(plant, p.TinyTreatsAtlas);
            }

            // 5. Small Pothos plant accent on top of the right-wall bookcase
            GameObject pothosPrefab = LoadAssetAtPath("Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx(unity)/pothos_plant_small_potted.fbx")
                                   ?? LoadAssetAtPath("Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx/pothos_plant_small_potted.fbx");
            GameObject bcGo = FindDeep(area.transform, "Bookcase_Right");
            if (pothosPrefab != null && bcGo != null)
            {
                Bounds bcBounds = CalculateBounds(bcGo);
                GameObject pothos = InstantiatePrefab(pothosPrefab, area.transform, "Bookcase_Pothos");
                ScaleToTargetHeight(pothos, 0.34f);
                PlaceOnFloor(pothos, new Vector3(bcBounds.center.x, bcBounds.max.y, bcBounds.center.z - 0.24f));
                ApplyMaterialToAll(pothos, p.TinyTreatsAtlas);
            }
        }

        private static void BuildCenterRug(Transform parent, Palette p)
        {
            GameObject rugPrefab = LoadKayKit("rug_oval_A.fbx");
            if (rugPrefab == null) return;

            GameObject rug = InstantiatePrefab(rugPrefab, parent, "Rug_CenterOval");
            rug.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            ScaleToTargetWidthX(rug, 2.65f);
            PlaceOnFloor(rug, new Vector3(-0.35f, 0.005f, -0.25f));
            ApplyMaterialToAll(rug, p.RugCream);
        }

        // =====================================================================
        // Decor: Picture Frames (with Pastel Art) & Warm String Lights
        // =====================================================================

        private static void BuildWallFrames(Transform parent, Palette p)
        {
            GameObject framesRoot = CreateChild(parent, "WallFrames");

            GameObject frameMed = LoadKayKit("pictureframe_medium.fbx");
            if (frameMed != null)
            {
                GameObject f1 = InstantiatePrefab(frameMed, framesRoot.transform, "PictureFrame_Medium");
                f1.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                ScaleToTargetHeight(f1, 0.52f);
                PlaceOnFloor(f1, new Vector3(0.92f, 1.56f, HalfRoom - 0.04f));
                AlignBoundsMaxZ(f1, HalfRoom - 0.015f);
                ApplyMaterialToAll(f1, p.KayKitAtlas);

                Bounds b1 = CalculateBounds(f1);
                GameObject art1 = GameObject.CreatePrimitive(PrimitiveType.Quad);
                art1.name = "WallArt_Poster1";
                art1.transform.SetParent(framesRoot.transform, false);
                art1.transform.position = new Vector3(b1.center.x, b1.center.y, b1.min.z - 0.006f);
                art1.transform.rotation = Quaternion.identity;
                art1.transform.localScale = new Vector3(b1.size.x * 0.76f, b1.size.y * 0.78f, 1f);
                Object.DestroyImmediate(art1.GetComponent<Collider>());
                ApplyMaterial(art1, p.WallArt1);
            }

            GameObject frameSmall = LoadKayKit("pictureframe_small_A.fbx");
            if (frameSmall != null)
            {
                GameObject f2 = InstantiatePrefab(frameSmall, framesRoot.transform, "PictureFrame_Small");
                f2.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                ScaleToTargetHeight(f2, 0.42f);
                PlaceOnFloor(f2, new Vector3(1.56f, 1.74f, HalfRoom - 0.04f));
                AlignBoundsMaxZ(f2, HalfRoom - 0.015f);
                ApplyMaterialToAll(f2, p.KayKitAtlas);

                Bounds b2 = CalculateBounds(f2);
                GameObject art2 = GameObject.CreatePrimitive(PrimitiveType.Quad);
                art2.name = "WallArt_Poster2";
                art2.transform.SetParent(framesRoot.transform, false);
                art2.transform.position = new Vector3(b2.center.x, b2.center.y, b2.min.z - 0.006f);
                art2.transform.rotation = Quaternion.identity;
                art2.transform.localScale = new Vector3(b2.size.x * 0.76f, b2.size.y * 0.78f, 1f);
                Object.DestroyImmediate(art2.GetComponent<Collider>());
                ApplyMaterial(art2, p.WallArt2);
            }
        }

        private static void BuildStringLights(Transform parent, Palette p)
        {
            GameObject lightsRoot = CreateChild(parent, "FairyStringLights");

            // 3 gentle draped arcs along the top of the Back Wall and Right Wall (matching concept)
            BuildLightGarland(lightsRoot.transform, "Garland_BackLeft",
                new Vector3(-3.75f, WallHeight - 0.10f, HalfRoom - 0.06f),
                new Vector3(-1.90f, WallHeight - 0.10f, HalfRoom - 0.06f),
                0.22f, 5, p);

            BuildLightGarland(lightsRoot.transform, "Garland_BackRight",
                new Vector3(0.35f, WallHeight - 0.10f, HalfRoom - 0.06f),
                new Vector3(3.85f, WallHeight - 0.10f, HalfRoom - 0.06f),
                0.26f, 8, p);

            BuildLightGarland(lightsRoot.transform, "Garland_RightWall",
                new Vector3(HalfRoom - 0.06f, WallHeight - 0.10f, 3.85f),
                new Vector3(HalfRoom - 0.06f, WallHeight - 0.10f, 1.25f),
                0.24f, 7, p);
        }

        private static void BuildLightGarland(Transform parent, string name, Vector3 start, Vector3 end, float sag, int bulbCount, Palette p)
        {
            GameObject g = CreateChild(parent, name);

            // Thin cord segments
            int cordSteps = 12;
            Vector3 prev = start;
            for (int i = 1; i <= cordSteps; i++)
            {
                float t = i / (float)cordSteps;
                Vector3 curr = Vector3.Lerp(start, end, t);
                curr.y -= Mathf.Sin(t * Mathf.PI) * sag;

                GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                seg.name = $"Cord_{i}";
                seg.transform.SetParent(g.transform, false);
                Vector3 mid = (prev + curr) * 0.5f;
                Vector3 dir = curr - prev;
                seg.transform.position = mid;
                seg.transform.up = dir.normalized;
                seg.transform.localScale = new Vector3(0.012f, dir.magnitude * 0.5f, 0.012f);
                Object.DestroyImmediate(seg.GetComponent<Collider>());
                ApplyMaterial(seg, p.FairyCord);
                prev = curr;
            }

            // Warm emissive bulbs
            for (int i = 1; i <= bulbCount; i++)
            {
                float t = i / (float)(bulbCount + 1);
                Vector3 pos = Vector3.Lerp(start, end, t);
                pos.y -= Mathf.Sin(t * Mathf.PI) * sag + 0.035f;

                GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulb.name = $"Bulb_{i}";
                bulb.transform.SetParent(g.transform, false);
                bulb.transform.position = pos;
                bulb.transform.localScale = Vector3.one * 0.065f;
                Object.DestroyImmediate(bulb.GetComponent<Collider>());
                ApplyMaterial(bulb, p.FairyBulbEmissive);
            }

            // One soft warm Point Light per garland positioned well inward so it washes the wall softly without white hotspots
            Vector3 lightPos = Vector3.Lerp(start, end, 0.5f);
            lightPos.y -= sag + 0.24f;
            lightPos += new Vector3(-0.52f, 0f, -0.52f);
            GameObject ptGo = CreateChild(g, $"{name}_Glow");
            ptGo.transform.position = lightPos;
            Light pt = ptGo.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = new Color(1.0f, 0.84f, 0.56f);
            pt.intensity = 1.15f;
            pt.range = 4.4f;
            pt.shadows = LightShadows.None;
        }

        // =====================================================================
        // Camera & Lighting (Isometric 45° Cozy Warm Diorama)
        // =====================================================================

        // Desk drawers sit at the world -X end (Kenney desk rotated 180°); the knee-hole is the rest.
        private const float DeskDrawerWidth = 0.62f;

        private static float KneeholeCenterX(Bounds deskBounds)
        {
            float start = deskBounds.min.x + DeskDrawerWidth;
            return (start + deskBounds.max.x) * 0.5f;
        }

        // =====================================================================
        // Navigation, click colliders, and Player (Chibi from CozyCampScene)
        // =====================================================================

        private static void MarkNavBlocker(GameObject go)
        {
            if (go == null) return;
            NavMeshModifier m = go.AddComponent<NavMeshModifier>();
            m.overrideArea = true;
            m.area = 1; // Not Walkable
        }

        private static void MarkNavIgnored(GameObject go)
        {
            if (go == null) return;
            NavMeshModifier m = go.AddComponent<NavMeshModifier>();
            m.ignoreFromBuild = true;
        }

        private static GameObject FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t.gameObject;
            return null;
        }

        private static void AddWorldBoxCollider(Transform parent, string name, Bounds b)
        {
            GameObject go = CreateChild(parent, name);
            go.transform.position = b.center;
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = b.size;
        }

        private static void SetupNavigationAndInteraction(
            GameObject root, GameObject architecture, GameObject furniture, GameObject decor,
            out Transform studySpotClick, out Vector3 seatPos, out Vector3 standPos)
        {
            // Floor collider so mouse clicks hit the floor everywhere
            GameObject floorCol = CreateChild(architecture, "Floor_ClickCollider");
            floorCol.transform.position = new Vector3(0f, -0.05f, 0f);
            BoxCollider fc = floorCol.AddComponent<BoxCollider>();
            fc.size = new Vector3(RoomSize, 0.1f, RoomSize);

            // Keep non-floor geometry out of the NavMesh build
            MarkNavIgnored(FindDeep(architecture.transform, "Floor_DioramaPlinth"));
            MarkNavIgnored(FindDeep(architecture.transform, "Walls_2Sides"));
            MarkNavIgnored(decor);

            // Big furniture blocks walking; rugs, chair and doormat stay walkable
            foreach (string n in new[] { "Bed_Single", "NightStand", "StudyDesk", "Bookcase_Right", "Monstera_Potted", "DormDoor_Right" })
                MarkNavBlocker(FindDeep(furniture.transform, n));

            // Sit-at-desk click zone (desk + chair)
            GameObject interaction = CreateChild(root, "Interaction");
            GameObject spot = CreateChild(interaction, "StudySpot_Click");
            studySpotClick = spot.transform;

            seatPos = new Vector3(-0.2f, 0f, 1.9f);
            standPos = new Vector3(-0.2f, 0f, 1.0f);
            GameObject desk = FindDeep(furniture.transform, "StudyDesk");
            GameObject chair = FindDeep(furniture.transform, "StudyChair");
            Bounds deskB = desk != null ? CalculateBounds(desk) : new Bounds(new Vector3(1.15f, 0.4f, 2.5f), new Vector3(1.55f, 0.8f, 0.8f));
            if (desk != null) AddWorldBoxCollider(spot.transform, "Desk_Click", deskB);
            if (chair != null)
            {
                Bounds chairB = CalculateBounds(chair);
                AddWorldBoxCollider(spot.transform, "Chair_Click", chairB);
                // Lift hips cleanly onto the wooden chair seat (~0.42m) so character sits naturally facing the laptop
                seatPos = new Vector3(chairB.center.x, 0.14f, chairB.center.z - 0.02f);
                standPos = new Vector3(chairB.center.x, 0f, deskB.min.z - 1.05f);
            }

            // Clickable Door Hotspot -> opens VNU Campus Map modal
            GameObject door = FindDeep(furniture.transform, "DormDoor_Right");
            if (door != null)
            {
                Bounds doorB = CalculateBounds(door);
                GameObject doorClick = CreateChild(interaction, "DormDoor_CampusMapHotspot");
                doorClick.transform.position = new Vector3(doorB.center.x - 0.08f, doorB.center.y, doorB.center.z);
                BoxCollider doorCol = doorClick.AddComponent<BoxCollider>();
                doorCol.size = new Vector3(Mathf.Max(doorB.size.x, 0.28f), doorB.size.y, Mathf.Max(doorB.size.z, 1.02f));
                doorClick.AddComponent<CampusMapDoorHotspot>();
            }

            // Named SpawnPoints for seamless room transitions ("default" & "from_library")
            GameObject spawns = CreateChild(root, "SpawnPoints");
            CreateSpawnPoint(spawns.transform, "SpawnPoint_Default", "default", new Vector3(-0.40f, 0f, -0.60f), 200f);
            CreateSpawnPoint(spawns.transform, "SpawnPoint_FromLibrary", "from_library", new Vector3(HalfRoom - 1.15f, 0f, 0.675f), -90f);

            // Bake walkable NavMesh over the 6x6 floor
            NavMeshSurface surface = architecture.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.BuildNavMesh();
        }

        private static ClickMarkerEffect CreateDormClickMarker(Transform parent)
        {
            GameObject markerGo = CreateChild(parent, "DormClickMarker");
            markerGo.transform.position = Vector3.zero;

            const string meshPath = "Assets/Art/Materials/LibraryRoom3D/LibraryClickMarkerRing.asset";
            Mesh ringMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (ringMesh != null)
            {
                MeshFilter mf = markerGo.AddComponent<MeshFilter>();
                mf.sharedMesh = ringMesh;
            }
            else
            {
                GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.transform.SetParent(markerGo.transform, false);
                disc.transform.localScale = new Vector3(0.45f, 0.006f, 0.45f);
                Object.DestroyImmediate(disc.GetComponent<Collider>());
            }

            Renderer mr = markerGo.GetComponentInChildren<Renderer>();
            if (mr == null)
                mr = markerGo.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sharedMaterial = CreateOrUpdateUrpParticleMaterial("M_Dorm3D_ClickMarker", new Color(1.0f, 0.96f, 0.72f, 0.85f));

            ClickMarkerEffect effect = markerGo.AddComponent<ClickMarkerEffect>();
            SerializedObject so = new SerializedObject(effect);
            so.FindProperty("duration").floatValue = 0.75f;
            so.FindProperty("startScale").floatValue = 0.20f;
            so.FindProperty("endScale").floatValue = 0.50f;
            so.FindProperty("yOffset").floatValue = 0.03f;
            so.ApplyModifiedPropertiesWithoutUndo();

            markerGo.SetActive(false);
            return effect;
        }

        private static ClickToMoveController CreatePlayer(Transform parent, Vector3 startPos, Transform deskTarget, Vector3 seatPos, Vector3 standPos, ClickMarkerEffect clickMarker = null)
        {
            GameObject player = new GameObject("Player");
            player.tag = "Player";
            player.transform.SetParent(parent, false);
            player.transform.position = startPos;
            player.transform.rotation = Quaternion.Euler(0f, 200f, 0f);

            NavMeshAgent agent = player.AddComponent<NavMeshAgent>();
            agent.radius = 0.22f;
            agent.height = 1.3f;
            agent.speed = 2.4f;

            CapsuleCollider capsule = player.AddComponent<CapsuleCollider>();
            capsule.radius = 0.22f;
            capsule.height = 1.3f;
            capsule.center = new Vector3(0f, 0.65f, 0f);
            capsule.isTrigger = true; // never intercept the click ray

            Rigidbody rb = player.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            GameObject visual;
            GameObject miniChar = AssetDatabase.LoadAssetAtPath<GameObject>(MiniSimpleCharPrefabPath);
            if (miniChar != null)
            {
                visual = (GameObject)PrefabUtility.InstantiatePrefab(miniChar, player.transform);
                visual.name = "StandingVisual";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one * 0.78f;

                // Convert Standard shader material to URP/Lit so the character never renders pink
                Texture2D charTex = AssetDatabase.LoadAssetAtPath<Texture2D>(MiniSimpleCharTexPath);
                Material urpCharMat = CreateOrUpdateUrpLitMaterial("M_Dorm3D_MiniSimpleChar", Color.white, 0.18f, charTex);
                if (urpCharMat != null)
                {
                    foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
                    {
                        Material[] mats = new Material[r.sharedMaterials.Length];
                        for (int i = 0; i < mats.Length; i++) mats[i] = urpCharMat;
                        r.sharedMaterials = mats;
                    }
                }

                // Wire Idle / Walk AnimatorController driven by ClickToMoveController's IsMoving parameter
                Animator anim = visual.GetComponentInChildren<Animator>(true);
                if (anim != null)
                {
                    RuntimeAnimatorController ctrl = CreateOrUpdateMiniCharAnimator();
                    if (ctrl != null)
                        anim.runtimeAnimatorController = ctrl;
                    anim.applyRootMotion = false;
                }
            }
            else
            {
                visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.name = "StandingVisual";
                visual.transform.SetParent(player.transform, false);
                visual.transform.localPosition = new Vector3(0f, 0.6f, 0f);
                visual.transform.localScale = new Vector3(0.45f, 0.6f, 0.45f);
                Object.DestroyImmediate(visual.GetComponent<Collider>());
            }

            ClickToMoveController ctm = player.AddComponent<ClickToMoveController>();
            SerializedObject so = new SerializedObject(ctm);
            so.FindProperty("standingVisual").objectReferenceValue = visual;
            so.FindProperty("deskTarget").objectReferenceValue = deskTarget;
            so.FindProperty("seatedPosition").vector3Value = seatPos;
            so.FindProperty("standUpPosition").vector3Value = standPos;
            so.FindProperty("seatedFacingYaw").floatValue = 0f;
            so.FindProperty("startSeated").boolValue = false;
            if (clickMarker != null)
                so.FindProperty("clickMarker").objectReferenceValue = clickMarker;
            so.ApplyModifiedPropertiesWithoutUndo();

            SeatedPoseController sitPose = player.AddComponent<SeatedPoseController>();
            SerializedObject sitSo = new SerializedObject(sitPose);
            sitSo.FindProperty("playerController").objectReferenceValue = ctm;
            sitSo.FindProperty("targetAnimator").objectReferenceValue = visual != null ? visual.GetComponentInChildren<Animator>(true) : null;
            sitSo.ApplyModifiedPropertiesWithoutUndo();
            return ctm;
        }

        private static RuntimeAnimatorController CreateOrUpdateMiniCharAnimator()
        {
            string ctrlPath = $"{MaterialFolder}/DormPlayer_MiniSimple.controller";
            AnimationClip idleClip = null;
            AnimationClip walkClip = null;

            Object[] animAssets = AssetDatabase.LoadAllAssetsAtPath(MiniSimpleCharAnimFbxPath);
            if (animAssets != null)
            {
                foreach (Object obj in animAssets)
                {
                    if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    {
                        if (clip.name.EndsWith("|Idle") || clip.name == "Idle") idleClip = clip;
                        else if (clip.name.EndsWith("|Walk") || clip.name == "Walk") walkClip = clip;
                    }
                }
            }

            if (idleClip == null && walkClip == null)
                return null;

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            controller.AddParameter("IsMoving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsSeated", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsStudying", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState idleState = sm.AddState("Idle");
            idleState.motion = idleClip ?? walkClip;
            sm.defaultState = idleState;

            if (walkClip != null)
            {
                AnimatorState walkState = sm.AddState("Walk");
                walkState.motion = walkClip;

                AnimatorStateTransition toWalk = idleState.AddTransition(walkState);
                toWalk.hasExitTime = false;
                toWalk.duration = 0.14f;
                toWalk.AddCondition(AnimatorConditionMode.If, 0f, "IsMoving");

                AnimatorStateTransition toIdle = walkState.AddTransition(idleState);
                toIdle.hasExitTime = false;
                toIdle.duration = 0.16f;
                toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsMoving");
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        // Spacious 8x8 interior follow camera (~26° pitch, 32° yaw, comfortable roaming distance with zero outer void)
        private static Camera SetupFollowCamera(Transform parent, Vector3 focus)
        {
            const float pitch = 26f;
            const float yaw = 32f;
            const float distance = 5.75f;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 offset = rot * (Vector3.back * distance) + new Vector3(0f, 0.92f, 0f);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(parent, false);
            camGo.transform.position = focus + offset;
            camGo.transform.rotation = rot;

            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.09f, 0.12f, 0.19f, 1f);
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 60f;

            camGo.AddComponent<AudioListener>();
            UniversalAdditionalCameraData urp = camGo.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            urp.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            CameraFollow follow = camGo.AddComponent<CameraFollow>();
            SerializedObject so = new SerializedObject(follow);
            so.FindProperty("autoFindPlayer").boolValue = true;
            so.FindProperty("pitchAngle").floatValue = pitch;
            so.FindProperty("yawAngle").floatValue = yaw;
            so.FindProperty("offset").vector3Value = offset;
            so.FindProperty("smoothTime").floatValue = 0.25f;
            so.FindProperty("useBounds").boolValue = true;
            // Generous roam follow inside the 8x8 walls while keeping all 4 screen edges inside the room
            so.FindProperty("boundsMinXZ").vector2Value = new Vector2(offset.x - 0.95f, offset.z - 0.95f);
            so.FindProperty("boundsMaxXZ").vector2Value = new Vector2(offset.x + 1.25f, offset.z + 1.25f);
            so.ApplyModifiedPropertiesWithoutUndo();
            return cam;
        }

        // =====================================================================
        // Interactive Atmosphere (Morning/Sunset/NightRain), Focus Camera & HUD
        // =====================================================================

        private static void SetupAtmosphereAndFocusSystems(
            GameObject root,
            GameObject architecture,
            GameObject furniture,
            GameObject decor,
            Camera mainCam,
            ClickToMoveController playerCtm)
        {
            GameObject systems = CreateChild(root, "AtmosphereAndFocusSystems");

            // 1. Rain Particle System outside window (X = -0.5, Z = +3.35)
            ParticleSystem rainPs = CreateRainParticles(systems.transform);

            // 2. Warm Sun Dust Motes floating near window/desk
            ParticleSystem dustPs = CreateDustMotesParticles(systems.transform);

            // 3. Collect scene lights & emissive visual hooks
            Light sunLight = FindDeep(root.transform, "DirectionalLight_CozySun")?.GetComponent<Light>();
            Light fillLight = FindDeep(root.transform, "DirectionalLight_SoftFill")?.GetComponent<Light>();
            Light windowSpotLight = FindDeep(root.transform, "SpotLight_WindowBeam")?.GetComponent<Light>();
            Light deskLampLight = FindDeep(furniture.transform, "DeskLamp_PointLight")?.GetComponent<Light>();
            Renderer windowGlassRenderer = FindDeep(architecture.transform, "Exterior_SkyBackdrop")?.GetComponent<Renderer>();

            List<Light> fairyLights = new List<Light>();
            List<Renderer> fairyBulbRenderers = new List<Renderer>();
            GameObject fairyRoot = FindDeep(decor.transform, "FairyStringLights");
            if (fairyRoot != null)
            {
                foreach (Light l in fairyRoot.GetComponentsInChildren<Light>(true))
                    fairyLights.Add(l);
                foreach (Renderer r in fairyRoot.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.gameObject.name.StartsWith("Bulb_"))
                        fairyBulbRenderers.Add(r);
                }
            }

            // 4. Wire DormAtmosphereController
            DormAtmosphereController atmo = systems.AddComponent<DormAtmosphereController>();
            SerializedObject atmoSo = new SerializedObject(atmo);
            atmoSo.FindProperty("sunLight").objectReferenceValue = sunLight;
            atmoSo.FindProperty("fillLight").objectReferenceValue = fillLight;
            atmoSo.FindProperty("windowSpotLight").objectReferenceValue = windowSpotLight;
            atmoSo.FindProperty("deskLampLight").objectReferenceValue = deskLampLight;
            atmoSo.FindProperty("targetCamera").objectReferenceValue = mainCam;
            atmoSo.FindProperty("windowGlassRenderer").objectReferenceValue = windowGlassRenderer;
            atmoSo.FindProperty("rainParticles").objectReferenceValue = rainPs;
            atmoSo.FindProperty("dustMotesParticles").objectReferenceValue = dustPs;
            atmoSo.FindProperty("initialMood").enumValueIndex = (int)DormMood.NightRain;
            atmoSo.FindProperty("startLampOn").boolValue = true;

            SerializedProperty flProp = atmoSo.FindProperty("fairyLights");
            flProp.arraySize = fairyLights.Count;
            for (int i = 0; i < fairyLights.Count; i++)
                flProp.GetArrayElementAtIndex(i).objectReferenceValue = fairyLights[i];

            SerializedProperty fbProp = atmoSo.FindProperty("fairyBulbRenderers");
            fbProp.arraySize = fairyBulbRenderers.Count;
            for (int i = 0; i < fairyBulbRenderers.Count; i++)
                fbProp.GetArrayElementAtIndex(i).objectReferenceValue = fairyBulbRenderers[i];

            atmoSo.ApplyModifiedPropertiesWithoutUndo();

            // 5. Wire DormFocusCameraController (intimate eye-level framing matching concept)
            DormFocusCameraController focusCam = systems.AddComponent<DormFocusCameraController>();
            SerializedObject fcSo = new SerializedObject(focusCam);
            fcSo.FindProperty("targetCamera").objectReferenceValue = mainCam;
            fcSo.FindProperty("cameraFollow").objectReferenceValue = mainCam != null ? mainCam.GetComponent<CameraFollow>() : null;
            fcSo.FindProperty("playerController").objectReferenceValue = playerCtm;
            fcSo.FindProperty("focusPosition").vector3Value = new Vector3(-0.95f, 1.68f, 0.95f);
            fcSo.FindProperty("focusLookTarget").vector3Value = new Vector3(0.85f, 1.18f, 3.55f);
            fcSo.FindProperty("focusFov").floatValue = 42f;
            fcSo.FindProperty("roamFov").floatValue = 38f;
            fcSo.FindProperty("autoFocusOnSit").boolValue = true;
            fcSo.ApplyModifiedPropertiesWithoutUndo();

            // 6. Create UI Toolkit DormAtmosphereHUD (top-center mood pill + bottom-right 3 icon buttons incl. AudioManager music)
            GameObject hudGo = CreateChild(root, "DormAtmosphereHUD");
            UIDocument doc = hudGo.AddComponent<UIDocument>();
            PanelSettings panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            PanelSettings menuPanelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/SystemMenuMainPanelSetting.asset") ?? panelSettings;
            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/DormAtmosphereHUD.uxml");
            if (panelSettings != null) doc.panelSettings = panelSettings;
            if (uxml != null) doc.visualTreeAsset = uxml;
            // Keep below FocusSessionHUD (100) so centered modals always appear cleanly above the weather pill
            doc.sortingOrder = 95;

            DormAtmosphereHudController hudCtrl = hudGo.AddComponent<DormAtmosphereHudController>();
            SerializedObject hudSo = new SerializedObject(hudCtrl);
            hudSo.FindProperty("atmosphere").objectReferenceValue = atmo;
            hudSo.FindProperty("focusCamera").objectReferenceValue = focusCam;
            hudSo.FindProperty("playerController").objectReferenceValue = playerCtm;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            // 7. Integrate existing FocusSessionHUD (Pomodoro Setup, Live Timer, Reward Popup, DRL Badge, Account Profile)
            VisualTreeAsset focusUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/FocusSessionHUD.uxml");
            if (focusUxml != null)
            {
                GameObject focusHud = CreateChild(root, "FocusSessionHUD");
                UIDocument focusDoc = focusHud.AddComponent<UIDocument>();
                if (panelSettings != null) focusDoc.panelSettings = panelSettings;
                focusDoc.visualTreeAsset = focusUxml;
                focusDoc.sortingOrder = 100;

                SessionSetupController setup = focusHud.AddComponent<SessionSetupController>();
                SerializedObject setupSo = new SerializedObject(setup);
                setupSo.FindProperty("overrideRoomType").stringValue = "dorm";
                setupSo.ApplyModifiedPropertiesWithoutUndo();

                focusHud.AddComponent<FocusTimerController>();
                focusHud.AddComponent<RewardPopupController>();
                focusHud.AddComponent<TrainingPointsHudController>();
                focusHud.AddComponent<LogoutHudController>();
            }

            // 7.5. Integrate VNU Campus Map Modal (opened by clicking DormDoor_Right)
            VisualTreeAsset campusMapUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/CampusMapHUD.uxml");
            if (campusMapUxml != null)
            {
                GameObject mapHud = CreateChild(root, "CampusMapHUD");
                UIDocument mapDoc = mapHud.AddComponent<UIDocument>();
                if (panelSettings != null) mapDoc.panelSettings = panelSettings;
                mapDoc.visualTreeAsset = campusMapUxml;
                mapDoc.sortingOrder = 120;

                CampusMapHudController mapCtrl = mapHud.AddComponent<CampusMapHudController>();
                SerializedObject mapSo = new SerializedObject(mapCtrl);
                mapSo.FindProperty("playerController").objectReferenceValue = playerCtm;
                mapSo.FindProperty("dormThumbnail").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/CampusMap/thumb_campus_dorm.jpg");
                mapSo.FindProperty("libraryThumbnail").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/CampusMap/thumb_campus_library.jpg");
                mapSo.FindProperty("campThumbnail").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/CampusMap/thumb_campus_camp.jpg");
                mapSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 8. Integrate existing SystemMenuHUD (ESC -> Resume / Settings / Quit)
            VisualTreeAsset menuUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/SystemMenu.uxml");
            if (menuUxml != null)
            {
                GameObject menuHud = CreateChild(root, "SystemMenuHUD");
                UIDocument menuDoc = menuHud.AddComponent<UIDocument>();
                if (menuPanelSettings != null) menuDoc.panelSettings = menuPanelSettings;
                menuDoc.visualTreeAsset = menuUxml;
                menuDoc.sortingOrder = 500;
                menuHud.AddComponent<SystemMenuController>();
            }
        }

        private static void CreateSpawnPoint(Transform parent, string name, string spawnId, Vector3 pos, float yaw)
        {
            GameObject spGo = CreateChild(parent, name);
            spGo.transform.position = pos;
            spGo.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            SpawnPoint sp = spGo.AddComponent<SpawnPoint>();
            SerializedObject so = new SerializedObject(sp);
            so.FindProperty("spawnId").stringValue = spawnId;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static ParticleSystem CreateRainParticles(Transform parent)
        {
            GameObject go = CreateChild(parent, "Rain_OutsideWindow");
            go.transform.position = new Vector3(-1.10f, 2.80f, HalfRoom + 0.55f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, -10f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.65f;
            main.startSpeed = 4.2f;
            main.startSize = 0.024f;
            main.startColor = new Color(0.82f, 0.91f, 1.0f, 0.72f);
            main.maxParticles = 180;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 85f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.65f, 0.05f, 0.45f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = -4.5f;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 7.5f;
            psr.sharedMaterial = CreateOrUpdateUrpParticleMaterial("M_Dorm3D_RainStreak", new Color(0.84f, 0.92f, 1.0f, 0.72f));

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static ParticleSystem CreateDustMotesParticles(Transform parent)
        {
            GameObject go = CreateChild(parent, "SunDustMotes");
            go.transform.position = new Vector3(0.15f, 1.55f, 1.85f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.startLifetime = 5.5f;
            main.startSpeed = 0.06f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.038f);
            main.startColor = new Color(1.0f, 0.94f, 0.76f, 0.48f);
            main.maxParticles = 32;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.4f, 1.3f, 1.6f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.08f;
            noise.frequency = 0.45f;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = CreateOrUpdateUrpParticleMaterial("M_Dorm3D_DustMote", new Color(1.0f, 0.95f, 0.78f, 0.52f));

            return ps;
        }

        private static Material CreateOrUpdateUrpParticleMaterial(string matName, Color baseColor)
        {
            string path = $"{MaterialFolder}/{matName}.mat";
            Shader urpParticle = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                              ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (urpParticle == null) return null;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(urpParticle);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != urpParticle)
            {
                mat.shader = urpParticle;
            }

            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void SetupLighting(Transform parent)
        {
            // Warm sunlit Directional Light streaming in from the window side
            GameObject sunGo = CreateChild(parent, "DirectionalLight_CozySun");
            sunGo.transform.rotation = Quaternion.Euler(46f, 148f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.94f, 0.84f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.55f;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.35f;

            // Gentle warm fill light from camera side so shadows stay soft and cozy
            GameObject fillGo = CreateChild(parent, "DirectionalLight_SoftFill");
            fillGo.transform.rotation = Quaternion.Euler(35f, 32f, 0f);
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.95f, 0.92f, 0.88f);
            fill.intensity = 0.36f;
            fill.shadows = LightShadows.None;

            // Directional SpotLight streaming through the 3x3 window (cool moonlight at night, warm sunbeam in day)
            GameObject winSpotGo = CreateChild(parent, "SpotLight_WindowBeam");
            winSpotGo.transform.position = new Vector3(-1.10f, 2.35f, HalfRoom + 0.55f);
            winSpotGo.transform.LookAt(new Vector3(0.10f, 0.20f, 0.85f));
            Light winSpot = winSpotGo.AddComponent<Light>();
            winSpot.type = LightType.Spot;
            winSpot.color = new Color(0.42f, 0.62f, 1.0f);
            winSpot.intensity = 5.2f;
            winSpot.range = 8.5f;
            winSpot.spotAngle = 68f;
            winSpot.innerSpotAngle = 28f;
            winSpot.shadows = LightShadows.Soft;
            winSpot.shadowStrength = 0.65f;
            winSpot.shadowBias = 0.02f;
            winSpot.shadowNormalBias = 0.25f;

            // Ambient trilight for warm cream/wood bounce
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.96f, 0.92f, 0.84f);
            RenderSettings.ambientEquatorColor = new Color(0.84f, 0.77f, 0.67f);
            RenderSettings.ambientGroundColor = new Color(0.56f, 0.46f, 0.36f);
            RenderSettings.fog = false;

            // Filmic Global Post-Processing Volume (ACES tonemapping + soft Bloom + subtle Vignette)
            GameObject volGo = CreateChild(parent, "GlobalVolume_Cozy");
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;

            string profilePath = $"{MaterialFolder}/DormRoom3D_VolumeProfile.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            profile.components.RemoveAll(c => c == null);

            Bloom bloom = GetOrAddVolumeComponent<Bloom>(profile);
            bloom.threshold.Override(1.18f);
            bloom.intensity.Override(0.30f);
            bloom.scatter.Override(0.65f);
            bloom.highQualityFiltering.Override(true);

            Tonemapping tone = GetOrAddVolumeComponent<Tonemapping>(profile);
            tone.mode.Override(TonemappingMode.ACES);

            ColorAdjustments colorAdj = GetOrAddVolumeComponent<ColorAdjustments>(profile);
            colorAdj.postExposure.Override(0.06f);
            colorAdj.contrast.Override(10f);
            colorAdj.saturation.Override(8f);

            Vignette vignette = GetOrAddVolumeComponent<Vignette>(profile);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);

            EditorUtility.SetDirty(profile);
            vol.sharedProfile = profile;
        }

        private static T GetOrAddVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T comp))
                comp = profile.Add<T>(true);

            comp.hideFlags = HideFlags.HideInHierarchy | HideFlags.HideInInspector;
            if (!AssetDatabase.IsSubAsset(comp))
                AssetDatabase.AddObjectToAsset(comp, profile);

            return comp;
        }

        // =====================================================================
        // URP Material Palette & Automatic Shader Conversion (Zero Pink!)
        // =====================================================================

        private static Palette BuildPalette()
        {
            Palette p = new Palette();

            Texture2D kayKitTex = AssetDatabase.LoadAssetAtPath<Texture2D>(KayKitTexturePath);
            p.KayKitAtlas = CreateOrUpdateUrpLitMaterial("M_Dorm3D_KayKitAtlas", Color.white, 0.22f, kayKitTex);

            Texture2D tinyTex = AssetDatabase.LoadAssetAtPath<Texture2D>(TinyTreatsTexturePath);
            p.TinyTreatsAtlas = CreateOrUpdateUrpLitMaterial("M_Dorm3D_TinyTreatsAtlas", Color.white, 0.20f, tinyTex);

            Texture2D woodPlanksTex = CreateWoodPlanksTexture();
            p.FloorWood = CreateOrUpdateUrpLitMaterial("M_Dorm3D_FloorWood", Color.white, 0.32f, woodPlanksTex);
            if (p.FloorWood != null) p.FloorWood.mainTextureScale = new Vector2(4.5f, 4.5f);

            p.FloorEdge = CreateOrUpdateUrpLitMaterial("M_Dorm3D_FloorEdge", Hex("#E4D5BE"), 0.12f);
            p.WallCream = CreateOrUpdateUrpLitMaterial("M_Dorm3D_WallCream", Hex("#EFE3CB"), 0.08f);
            p.WallSage = CreateOrUpdateUrpLitMaterial("M_Dorm3D_WallSage", Hex("#A9BE99"), 0.10f);
            p.TrimCream = CreateOrUpdateUrpLitMaterial("M_Dorm3D_TrimCream", Hex("#FAF4E8"), 0.14f);
            p.WoodWarm = CreateOrUpdateUrpLitMaterial("M_Dorm3D_WoodWarm", Hex("#B87B49"), 0.24f);
            p.WoodDark = CreateOrUpdateUrpLitMaterial("M_Dorm3D_WoodDark", Hex("#8E5D35"), 0.22f);
            p.DoormatSage = CreateOrUpdateUrpLitMaterial("M_Dorm3D_DoormatSage", Hex("#86A176"), 0.08f);
            p.RugCream = CreateOrUpdateUrpLitMaterial("M_Dorm3D_RugCream", Hex("#F2EADB"), 0.05f);
            p.WallArt1 = CreateOrUpdateUrpLitMaterial("M_Dorm3D_WallArt1", Color.white, 0.08f, CreateWallArtTexture("T_Dorm3D_WallArt1", 0));
            p.WallArt2 = CreateOrUpdateUrpLitMaterial("M_Dorm3D_WallArt2", Color.white, 0.08f, CreateWallArtTexture("T_Dorm3D_WallArt2", 1));
            p.LaptopMetal = CreateOrUpdateUrpLitMaterial("M_Dorm3D_LaptopMetal", Hex("#D8D4CE"), 0.45f);
            p.LaptopScreen = CreateOrUpdateUrpLitMaterial("M_Dorm3D_LaptopScreen", Hex("#3D3A37"), 0.55f);
            p.BookCoral = CreateOrUpdateUrpLitMaterial("M_Dorm3D_BookCoral", Hex("#D88977"), 0.15f);
            p.BookSage = CreateOrUpdateUrpLitMaterial("M_Dorm3D_BookSage", Hex("#8EAD86"), 0.15f);
            p.BookMustard = CreateOrUpdateUrpLitMaterial("M_Dorm3D_BookMustard", Hex("#DFC178"), 0.15f);
            p.FairyCord = CreateOrUpdateUrpLitMaterial("M_Dorm3D_FairyCord", Hex("#5C4838"), 0.10f);

            p.WindowGlass = CreateOrUpdateUrpLitMaterial("M_Dorm3D_ExteriorSky", Hex("#22345C"), 0.0f, null, Hex("#2C457A"), 0.65f);
            p.FairyBulbEmissive = CreateOrUpdateUrpLitMaterial("M_Dorm3D_FairyBulb", Hex("#FFF2C2"), 0.2f, null, Hex("#FFD67A"), 3.2f);

            return p;
        }

        private static Material CreateOrUpdateUrpLitMaterial(
            string matName,
            Color baseColor,
            float smoothness,
            Texture2D baseMap = null,
            Color? emissionColor = null,
            float emissionMultiplier = 1f)
        {
            string path = $"{MaterialFolder}/{matName}.mat";
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[DormRoom3DSceneBuilder] Shader 'Universal Render Pipeline/Lit' not found.");
                return null;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);

            if (baseMap != null)
            {
                mat.SetTexture("_BaseMap", baseMap);
            }

            if (emissionColor.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionColor.Value * emissionMultiplier);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Converts any non-URP materials on Kenney / Ultimate House meshes into cached URP/Lit
        /// assets preserving original albedo color so nothing ever renders magenta/pink.
        /// </summary>
        private static void ConvertMaterialsToUrp(GameObject go, Palette p, Material fallbackMat)
        {
            foreach (MeshRenderer mr in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] mats = mr.sharedMaterials;
                bool changed = false;

                for (int i = 0; i < mats.Length; i++)
                {
                    Material src = mats[i];
                    if (src == null)
                    {
                        mats[i] = fallbackMat;
                        changed = true;
                        continue;
                    }

                    string shaderName = src.shader != null ? src.shader.name : string.Empty;
                    if (shaderName == "Universal Render Pipeline/Lit")
                        continue;

                    Color c = fallbackMat != null ? fallbackMat.GetColor("_BaseColor") : Color.white;
                    if (src.HasProperty("_BaseColor")) c = src.GetColor("_BaseColor");
                    else if (src.HasProperty("_Color")) c = src.GetColor("_Color");

                    // Tint near-white or default gray materials toward cozy fallback
                    if (c.r > 0.92f && c.g > 0.92f && c.b > 0.92f && fallbackMat != null)
                    {
                        mats[i] = fallbackMat;
                        changed = true;
                        continue;
                    }

                    string key = $"Conv_{ColorUtility.ToHtmlStringRGB(c)}";
                    if (!p.ConvertedCache.TryGetValue(key, out Material converted))
                    {
                        converted = CreateOrUpdateUrpLitMaterial($"M_Dorm3D_{key}", c, 0.22f);
                        p.ConvertedCache[key] = converted;
                    }

                    mats[i] = converted;
                    changed = true;
                }

                if (changed)
                {
                    mr.sharedMaterials = mats;
                }
            }
        }

        // =====================================================================
        // Wall & Bounds-Aware Placement Helpers
        // =====================================================================

        private static Vector3 ComputeWallSegmentScale(GameObject wallPrefab)
        {
            if (wallPrefab == null) return Vector3.one;
            GameObject temp = InstantiatePrefab(wallPrefab, null, "_TempWallMeasure");
            Bounds b = CalculateBounds(temp);
            Object.DestroyImmediate(temp);

            float sx = b.size.x > 0.001f ? 1.0f / b.size.x : 1.0f;
            float sy = b.size.y > 0.001f ? WallHeight / b.size.y : 1.0f;
            float sz = b.size.z > 0.001f ? WallThickness / b.size.z : 1.0f;
            return new Vector3(sx, sy, sz);
        }

        private static GameObject PlaceWallSegment(
            GameObject prefab,
            Transform parent,
            string name,
            Vector3 floorCenter,
            float yaw,
            Vector3 scale,
            Palette p,
            bool isWindow)
        {
            if (prefab == null) return null;
            GameObject seg = InstantiatePrefab(prefab, parent, name);
            seg.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            seg.transform.localScale = scale;
            PlaceOnFloor(seg, floorCenter);

            if (isWindow)
                ConvertMaterialsToUrp(seg, p, p.WallCream);
            else
                ApplyMaterialToAll(seg, p.WallCream);

            return seg;
        }

        private static void AddWainscotingPanel(Transform parent, string name, Vector3 pos, Vector3 scale, Palette p)
        {
            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = name;
            panel.transform.SetParent(parent, false);
            panel.transform.position = pos;
            panel.transform.localScale = scale;
            ApplyMaterial(panel, p.WallSage);

            // Chair-rail molding on top of wainscoting
            GameObject rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.name = $"{name}_Rail";
            rail.transform.SetParent(parent, false);
            rail.transform.position = new Vector3(pos.x, pos.y + scale.y * 0.5f + 0.02f, pos.z);
            rail.transform.localScale = new Vector3(
                scale.x > scale.z ? scale.x : scale.x + 0.025f,
                0.045f,
                scale.z > scale.x ? scale.z : scale.z + 0.025f);
            ApplyMaterial(rail, p.TrimCream);
        }

        private static void CreateTrimBar(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            bar.transform.SetParent(parent, false);
            bar.transform.position = pos;
            bar.transform.localScale = scale;
            ApplyMaterial(bar, mat);
        }

        private static void CreateFallbackWallSegment(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.position = pos;
            cube.transform.localScale = scale;
            ApplyMaterial(cube, mat);
        }

        private static GameObject LoadKayKit(string fileName)
        {
            return LoadAssetAtPath(KayKitFbxDir + fileName)
                ?? LoadAssetAtPath(KayKitFbxFallbackDir + fileName);
        }

        private static GameObject LoadAssetAtPath(string path)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null)
            {
                Debug.LogWarning($"[DormRoom3DSceneBuilder] Asset not found at: {path}");
            }
            return go;
        }

        private static GameObject InstantiatePrefab(GameObject prefab, Transform parent, string name)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = name;
            if (parent != null)
            {
                instance.transform.SetParent(parent, false);
            }
            return instance;
        }

        /// <summary>
        /// Computes exact world-space AABB directly from MeshFilter.sharedMesh.bounds transformed
        /// by localToWorldMatrix so bounds are always 100% accurate immediately after scaling/rotating in EditMode.
        /// </summary>
        private static Bounds CalculateBounds(GameObject go)
        {
            MeshFilter[] filters = go.GetComponentsInChildren<MeshFilter>(true);
            bool hasBounds = false;
            Bounds result = new Bounds(go.transform.position, Vector3.zero);

            foreach (MeshFilter mf in filters)
            {
                if (mf.sharedMesh == null) continue;
                Bounds local = mf.sharedMesh.bounds;
                Matrix4x4 m = mf.transform.localToWorldMatrix;

                Vector3 c = local.center;
                Vector3 e = local.extents;

                for (int ix = -1; ix <= 1; ix += 2)
                {
                    for (int iy = -1; iy <= 1; iy += 2)
                    {
                        for (int iz = -1; iz <= 1; iz += 2)
                        {
                            Vector3 worldCorner = m.MultiplyPoint3x4(c + new Vector3(e.x * ix, e.y * iy, e.z * iz));
                            if (!hasBounds)
                            {
                                result = new Bounds(worldCorner, Vector3.zero);
                                hasBounds = true;
                            }
                            else
                            {
                                result.Encapsulate(worldCorner);
                            }
                        }
                    }
                }
            }

            return result;
        }

        private static void ScaleToTargetWidthX(GameObject go, float targetX)
        {
            Bounds b = CalculateBounds(go);
            if (b.size.x <= 0.0001f) return;
            float factor = targetX / b.size.x;
            go.transform.localScale *= factor;
        }

        private static void ScaleToTargetLengthZ(GameObject go, float targetZ)
        {
            Bounds b = CalculateBounds(go);
            if (b.size.z <= 0.0001f) return;
            float factor = targetZ / b.size.z;
            go.transform.localScale *= factor;
        }

        private static void ScaleToTargetHeight(GameObject go, float targetY)
        {
            Bounds b = CalculateBounds(go);
            if (b.size.y <= 0.0001f) return;
            float factor = targetY / b.size.y;
            go.transform.localScale *= factor;
        }

        private static void PlaceOnFloor(GameObject go, Vector3 targetBottomCenter)
        {
            Bounds b = CalculateBounds(go);
            Vector3 currentBottomCenter = new Vector3(b.center.x, b.min.y, b.center.z);
            go.transform.position += (targetBottomCenter - currentBottomCenter);
        }

        private static void PlaceBoundsTopAt(GameObject go, Vector3 targetTopCenter)
        {
            Bounds b = CalculateBounds(go);
            Vector3 currentTopCenter = new Vector3(b.center.x, b.max.y, b.center.z);
            go.transform.position += (targetTopCenter - currentTopCenter);
        }

        private static void AlignBoundsMaxZ(GameObject go, float maxZ)
        {
            Bounds b = CalculateBounds(go);
            go.transform.position += new Vector3(0f, 0f, maxZ - b.max.z);
        }

        private static void AlignBoundsMinX(GameObject go, float minX)
        {
            Bounds b = CalculateBounds(go);
            go.transform.position += new Vector3(minX - b.min.x, 0f, 0f);
        }

        private static void AlignBoundsMaxX(GameObject go, float maxX)
        {
            Bounds b = CalculateBounds(go);
            go.transform.position += new Vector3(maxX - b.max.x, 0f, 0f);
        }

        private static void ApplyMaterial(GameObject go, Material mat)
        {
            if (mat == null) return;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private static void ApplyMaterialToAll(GameObject go, Material mat)
        {
            if (mat == null) return;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }
        }

        private static GameObject CreateChild(GameObject parent, string name)
        {
            return CreateChild(parent.transform, name);
        }

        private static GameObject CreateChild(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static Texture2D SaveProceduralTexture(string fileName, Texture2D tex)
        {
            string assetPath = $"{MaterialFolder}/{fileName}.png";
            string fullPath = Path.Combine(Application.dataPath.Substring(0, Application.dataPath.Length - "Assets".Length), assetPath);
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Texture2D CreateWoodPlanksTexture()
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            int plankCount = 8;
            int plankH = size / plankCount;
            Color baseWood = Hex("#BD8350");
            Color darkSeam = Hex("#8C5931");

            for (int y = 0; y < size; y++)
            {
                int row = y / plankH;
                int localY = y % plankH;
                float rowTint = 0.94f + ((row * 37) % 13) * 0.01f;
                int jointX = ((row * 97 + 41) % size);

                for (int x = 0; x < size; x++)
                {
                    bool isHorizSeam = localY == 0 || localY == 1;
                    bool isVertSeam = Mathf.Abs(x - jointX) <= 1;
                    if (isHorizSeam || isVertSeam)
                    {
                        tex.SetPixel(x, y, darkSeam);
                    }
                    else
                    {
                        float grain = Mathf.Sin(y * 0.65f + Mathf.Sin(x * 0.05f + row) * 2.5f) * 0.035f;
                        Color c = new Color(
                            Mathf.Clamp01(baseWood.r * rowTint + grain),
                            Mathf.Clamp01(baseWood.g * rowTint + grain * 0.85f),
                            Mathf.Clamp01(baseWood.b * rowTint + grain * 0.7f),
                            1f);
                        tex.SetPixel(x, y, c);
                    }
                }
            }
            tex.Apply();
            return SaveProceduralTexture("T_Dorm3D_WoodPlanks", tex);
        }

        private static Material CreateOrUpdateUrpGlassMaterial(string matName, Color tint)
        {
            string path = $"{MaterialFolder}/{matName}.mat";
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return null;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f);   // Alpha
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Smoothness", 0.85f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D CreateWallArtTexture(string name, int variant)
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color bg = Hex("#EFE7D6");
            Color terracotta = Hex("#C86D51");
            Color sage = Hex("#6D9472");
            Color mustard = Hex("#DCA03B");
            Color dustyBlue = Hex("#64829E");
            Color darkInk = Hex("#4B3A2E");

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)size;
                    float ny = y / (float)size;
                    Color px = bg;

                    if (variant == 0)
                    {
                        // Boho poster 1: Terracotta arch + mustard sun + sage pebble + subtle ink line
                        if (nx > 0.14f && nx < 0.56f && ny < 0.50f) px = sage;
                        if (Vector2.Distance(new Vector2(nx, ny), new Vector2(0.35f, 0.50f)) < 0.21f) px = sage;
                        if (Vector2.Distance(new Vector2(nx, ny), new Vector2(0.66f, 0.72f)) < 0.16f) px = terracotta;
                        if (Vector2.Distance(new Vector2(nx, ny), new Vector2(0.32f, 0.72f)) < 0.11f) px = mustard;
                        if (Vector2.Distance(new Vector2(nx, ny), new Vector2(0.68f, 0.34f)) < 0.14f) px = dustyBlue;
                        if (Mathf.Abs(Vector2.Distance(new Vector2(nx, ny), new Vector2(0.55f, 0.52f)) - 0.28f) < 0.012f && nx > 0.45f) px = darkInk;
                    }
                    else
                    {
                        // Boho poster 2: Overlapping mustard + terracotta arches + sage circle
                        if (Vector2.Distance(new Vector2(nx, ny), new Vector2(0.36f, 0.64f)) < 0.22f) px = sage;
                        if (Vector2.Distance(new Vector2(nx, ny), new Vector2(0.64f, 0.44f)) < 0.20f) px = mustard;
                        if (nx > 0.44f && nx < 0.84f && ny < 0.32f) px = terracotta;
                        if (Vector2.Distance(new Vector2(nx, ny), new Vector2(0.64f, 0.32f)) < 0.20f) px = terracotta;
                        if (Mathf.Abs(Vector2.Distance(new Vector2(nx, ny), new Vector2(0.64f, 0.24f)) - 0.11f) < 0.016f && ny > 0.24f) px = bg;
                    }

                    // Clean paper margin
                    if (nx < 0.07f || nx > 0.93f || ny < 0.07f || ny > 0.93f) px = bg;

                    tex.SetPixel(x, y, px);
                }
            }
            tex.Apply();
            return SaveProceduralTexture(name, tex);
        }

        private static Texture2D CreateWindowBackdropTexture()
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color skyTop = new Color(0.55f, 0.66f, 0.84f, 1f);
            Color skyBot = new Color(0.84f, 0.90f, 0.96f, 1f);
            Color treeFar = new Color(0.32f, 0.44f, 0.54f, 1f);
            Color treeNear = new Color(0.20f, 0.30f, 0.38f, 1f);

            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)size;
                Color sky = Color.Lerp(skyBot, skyTop, ny);
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)size;
                    float canopyFar = 0.32f + Mathf.Sin(nx * 14f) * 0.08f + Mathf.Cos(nx * 23f) * 0.05f;
                    float canopyNear = 0.20f + Mathf.Sin(nx * 19f + 1.4f) * 0.09f + Mathf.Cos(nx * 9f) * 0.04f;
                    Color px = sky;
                    if (ny < canopyFar) px = Color.Lerp(treeFar, sky, 0.18f);
                    if (ny < canopyNear) px = treeNear;
                    tex.SetPixel(x, y, px);
                }
            }
            tex.Apply();
            return SaveProceduralTexture("T_Dorm3D_WindowTrees", tex);
        }

        private static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
            string name = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
