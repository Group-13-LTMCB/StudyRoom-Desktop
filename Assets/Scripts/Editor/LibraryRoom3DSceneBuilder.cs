using System.Collections.Generic;
using CozyFocus.Core;
using CozyFocus.Gameplay;
using CozyFocus.UI;
using Unity.AI.Navigation;
using UnityEditor;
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
    /// Builds Assets/Scenes/LibraryRoom.unity in full 3D matching the warm VNU Library
    /// concept art (tall bookshelves, red runner rug, 5 long study tables with green
    /// banker's lamps, 20 clickable SeatHotspots ready for Task 4.1 Presence, Campus Map door,
    /// Atmosphere/Music HUD, FocusSessionHUD, and SystemMenuHUD).
    /// </summary>
    public static class LibraryRoom3DSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/LibraryRoom.unity";
        private const string MatDir = "Assets/Art/Materials/LibraryRoom3D";
        private const string DormMatDir = "Assets/Art/Materials/DormRoom3D";

        // Spacious 14m x 12m library hall centered at (0, 0, 0)
        private const float RoomWidth = 14.0f;  // X in [-7, +7]
        private const float RoomDepth = 12.0f;  // Z in [-6, +6]
        private const float HalfW = RoomWidth * 0.5f;
        private const float HalfD = RoomDepth * 0.5f;
        private const float WallHeight = 3.55f;
        private const float WallThickness = 0.24f;

        private const string KayKitFbxDir = "Assets/KayKit_Furniture_Bits_1.0_FREE/Assets/fbx (unity)/";
        private const string KayKitFbxFallbackDir = "Assets/KayKit_Furniture_Bits_1.0_FREE/Assets/fbx/";
        private const string KayKitTexPath = "Assets/KayKit_Furniture_Bits_1.0_FREE/Assets/texture/furniturebits_texture.png";
        private const string KenneyFbxDir = "Assets/kenney_furniture-kit/Models/FBX format/";
        private const string TinyTreatsFbxPath = "Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx(unity)/monstera_plant_medium_potted.fbx";
        private const string TinyTreatsFbxFallbackPath = "Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx/monstera_plant_medium_potted.fbx";
        private const string TinyTreatsTexPath = "Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/Textures/tiny_treats_texture_1.png";
        private const string UltimateFbxDir = "Assets/Ultimate House Interior Pack - June 2020/FBX/";
        private const string MiniSimpleCharPrefabPath = "Assets/Mini Simple Characters Demo/Prefabs/mini simple demo_01.prefab";
        private const string MiniSimpleCharTexPath = "Assets/Mini Simple Characters Demo/Materials/Mini Simple Characters_texture.png";
        private const string MiniCharCtrlPath = "Assets/Art/Materials/DormRoom3D/DormPlayer_MiniSimple.controller";

        private sealed class LibraryPalette
        {
            public Material FloorWood;
            public Material WallCream;
            public Material WainscotWood;
            public Material BeamWood;
            public Material TrimCream;
            public Material TableWood;
            public Material BookcaseWood;
            public Material RunnerRed;
            public Material RunnerGoldTrim;
            public Material BankerShadeGreen;
            public Material BankerBrass;
            public Material BankerBulb;
            public Material ClearGlass;
            public Material SkyBackdrop;
            public Material KayKitAtlas;
            public Material TinyTreatsAtlas;
            public Material BookCoral;
            public Material BookSage;
            public Material BookMustard;
            public Material BookNavy;
        }

        [MenuItem("Tools/CozyFocus/Build LibraryRoom 3D (From Concept)")]
        public static void BuildLibraryRoom3D()
        {
            EnsureFolder("Assets/Scenes");
            EnsureFolder("Assets/Art");
            EnsureFolder("Assets/Art/Materials");
            EnsureFolder(MatDir);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            scene.name = "LibraryRoom";

            LibraryPalette pal = BuildPalette();

            GameObject root = new GameObject("LibraryRoom_3D");
            GameObject architecture = CreateChild(root, "Architecture");
            GameObject furniture = CreateChild(root, "Furniture");
            GameObject decor = CreateChild(root, "Decor");
            GameObject interaction = CreateChild(root, "Interaction");
            GameObject spawns = CreateChild(root, "SpawnPoints");

            // 1. Hall Architecture (Floor, Red Runner Rug, Back/Right Walls with 2 Tall Windows & Exit Door, Enclosed One-Sided West/South/Ceiling)
            BuildFloorAndRunner(architecture.transform, pal);
            BuildWallsAndWindows(architecture.transform, pal);

            // 2. Tall Bookshelves along Back & Right walls + Potted Plants + Exit Door
            BuildPerimeterBookshelvesAndDoor(furniture.transform, interaction.transform, pal);

            // 3. 5 Long Study Tables with Green Banker's Lamps + 20 Clickable Seats (Seat_01..Seat_20)
            List<Light> bankerLights = new List<Light>();
            List<Renderer> bankerBulbs = new List<Renderer>();
            BuildTablesAnd20Seats(furniture.transform, pal, bankerLights, bankerBulbs);

            // 4. NavMesh, SpawnPoints, ClickMarker & Playable Mini Simple Character
            BakeNavigation(architecture, furniture, decor);
            Vector3 defaultSpawn = new Vector3(0f, 0f, -3.85f);
            CreateSpawnPoint(spawns.transform, "SpawnPoint_Default", "default", defaultSpawn, 0f);
            CreateSpawnPoint(spawns.transform, "SpawnPoint_FromDorm", "from_dorm", new Vector3(HalfW - 1.55f, 0f, -2.20f), -90f);
            ClickMarkerEffect clickMarker = CreateClickMarker(root.transform);
            ClickToMoveController playerCtm = CreatePlayer(root.transform, defaultSpawn, clickMarker);

            // 5. Camera & Warm Cozy Lighting + PostFX
            Camera mainCam = SetupFollowCamera(root.transform, defaultSpawn);
            SetupLightingAndPostFX(root.transform);

            // 6. Atmosphere, Rain/Dust VFX & All 4 Integrated HUDs (Atmosphere, FocusSession, CampusMap, SystemMenu)
            SetupSystemsAndHuds(root, architecture, mainCam, playerCtm, bankerLights, bankerBulbs);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[LibraryRoom3DSceneBuilder] Built 3D LibraryRoom with 20 SeatHotspots at {ScenePath}");
        }

        // =====================================================================
        // 1. Architecture
        // =====================================================================

        private static void BuildFloorAndRunner(Transform parent, LibraryPalette p)
        {
            GameObject floor = CreateBox(parent, "Floor_WoodPlanks", new Vector3(0f, -0.02f, 0f), new Vector3(RoomWidth, 0.04f, RoomDepth), p.FloorWood, keepCollider: true);
            floor.name = "Floor_WoodPlanks";

            // Iconic Red Patterned Runner Rug down the center aisle (matches concept thumbnail)
            CreateBox(parent, "RunnerRug_Border", new Vector3(0f, 0.004f, -0.35f), new Vector3(2.26f, 0.008f, 9.60f), p.RunnerGoldTrim, keepCollider: false);
            CreateBox(parent, "RunnerRug_Center", new Vector3(0f, 0.007f, -0.35f), new Vector3(2.04f, 0.008f, 9.38f), p.RunnerRed, keepCollider: false);
        }

        private static void BuildWallsAndWindows(Transform parent, LibraryPalette p)
        {
            GameObject walls = CreateChild(parent, "Walls_And_Beams");

            // --- BACK WALL (Z = +6) with 2 tall sunlit library windows at X in [-4.5, -2.9] and [+2.9, +4.5] ---
            float backZ = HalfD + WallThickness * 0.5f;
            float winBotY = 1.05f;
            float winTopY = 2.95f;
            float winH = winTopY - winBotY;
            float winCy = (winBotY + winTopY) * 0.5f;

            // Solid Back Wall sections around the two windows
            CreateWallSegmentWithWainscot(walls.transform, "BackWall_FarLeft", -7.0f, -4.5f, backZ, HalfD, p);
            CreateWallSegmentWithWainscot(walls.transform, "BackWall_Center", -2.9f, 2.9f, backZ, HalfD, p);
            CreateWallSegmentWithWainscot(walls.transform, "BackWall_FarRight", 4.5f, 7.0f, backZ, HalfD, p);

            BuildLibraryWindow(walls.transform, "LibraryWindow_Left", -3.70f, 1.60f, winBotY, winTopY, backZ, p);
            BuildLibraryWindow(walls.transform, "LibraryWindow_Right", 3.70f, 1.60f, winBotY, winTopY, backZ, p);

            // Exposed timber columns & horizontal ceiling beam along Back Wall
            float[] beamXs = { -6.85f, -4.65f, -2.75f, 0f, 2.75f, 4.65f, 6.85f };
            for (int i = 0; i < beamXs.Length; i++)
                CreateBox(walls.transform, $"TimberPost_Back_{i}", new Vector3(beamXs[i], WallHeight * 0.5f, HalfD - 0.06f), new Vector3(0.16f, WallHeight, 0.16f), p.BeamWood, false);
            CreateBox(walls.transform, "TimberBeam_BackTop", new Vector3(0f, WallHeight - 0.10f, HalfD - 0.06f), new Vector3(RoomWidth, 0.20f, 0.18f), p.BeamWood, false);

            // --- RIGHT WALL (X = +7) with Exit Door cutout at Z in [-2.75, -1.65] ---
            float rightX = HalfW + WallThickness * 0.5f;
            float doorMinZ = -2.75f;
            float doorMaxZ = -1.65f;
            float doorCz = (doorMinZ + doorMaxZ) * 0.5f;
            float doorW = doorMaxZ - doorMinZ;
            float doorTopY = 2.25f;

            // Back section [doorMaxZ, +6]
            float rBackLen = HalfD - doorMaxZ;
            float rBackCz = doorMaxZ + rBackLen * 0.5f;
            CreateBox(walls.transform, "RightWall_Back", new Vector3(rightX, WallHeight * 0.5f, rBackCz), new Vector3(WallThickness, WallHeight, rBackLen), p.WallCream, false);
            CreateBox(walls.transform, "RightWainscot_Back", new Vector3(HalfW - 0.015f, 0.48f, rBackCz), new Vector3(0.03f, 0.96f, rBackLen), p.WainscotWood, false);

            // Front section [-6, doorMinZ]
            float rFrontLen = doorMinZ - (-HalfD);
            float rFrontCz = -HalfD + rFrontLen * 0.5f;
            CreateBox(walls.transform, "RightWall_Front", new Vector3(rightX, WallHeight * 0.5f, rFrontCz), new Vector3(WallThickness, WallHeight, rFrontLen), p.WallCream, false);
            CreateBox(walls.transform, "RightWainscot_Front", new Vector3(HalfW - 0.015f, 0.48f, rFrontCz), new Vector3(0.03f, 0.96f, rFrontLen), p.WainscotWood, false);

            // Header above door
            CreateBox(walls.transform, "RightWall_DoorHeader", new Vector3(rightX, doorTopY + (WallHeight - doorTopY) * 0.5f, doorCz), new Vector3(WallThickness, WallHeight - doorTopY, doorW), p.WallCream, false);
            CreateBox(walls.transform, "TimberBeam_RightTop", new Vector3(HalfW - 0.06f, WallHeight - 0.10f, 0f), new Vector3(0.18f, 0.20f, RoomDepth), p.BeamWood, false);

            // --- ENCLOSED ONE-SIDED WEST WALL, SOUTH WALL & CEILING ---
            GameObject enclosed = CreateChild(walls, "EnclosedWalls_OneSided");
            float upperH = WallHeight - 0.96f;
            float upperCy = 0.96f + upperH * 0.5f;

            CreateOneSidedQuad(enclosed.transform, "WestWall_Upper", new Vector3(-HalfW, upperCy, 0f), Quaternion.Euler(0f, -90f, 0f), new Vector3(RoomDepth, upperH, 1f), p.WallCream);
            CreateOneSidedQuad(enclosed.transform, "WestWall_Wainscot", new Vector3(-HalfW, 0.48f, 0f), Quaternion.Euler(0f, -90f, 0f), new Vector3(RoomDepth, 0.96f, 1f), p.WainscotWood);

            CreateOneSidedQuad(enclosed.transform, "SouthWall_Upper", new Vector3(0f, upperCy, -HalfD), Quaternion.Euler(0f, 180f, 0f), new Vector3(RoomWidth, upperH, 1f), p.WallCream);
            CreateOneSidedQuad(enclosed.transform, "SouthWall_Wainscot", new Vector3(0f, 0.48f, -HalfD), Quaternion.Euler(0f, 180f, 0f), new Vector3(RoomWidth, 0.96f, 1f), p.WainscotWood);

            CreateOneSidedQuad(enclosed.transform, "Ceiling_OneSided", new Vector3(0f, WallHeight, 0f), Quaternion.Euler(-90f, 0f, 0f), new Vector3(RoomWidth, RoomDepth, 1f), p.TrimCream);

            // --- EXTERIOR SKY & TREES OUTSIDE NORTH WINDOWS ---
            GameObject ext = CreateChild(walls, "Exterior_OutsideWindows");
            GameObject sky = GameObject.CreatePrimitive(PrimitiveType.Quad);
            sky.name = "Exterior_SkyBackdrop";
            sky.transform.SetParent(ext.transform, false);
            sky.transform.position = new Vector3(0f, 2.6f, HalfD + 8.5f);
            sky.transform.rotation = Quaternion.identity;
            sky.transform.localScale = new Vector3(24f, 10f, 1f);
            Object.DestroyImmediate(sky.GetComponent<Collider>());
            ApplyMat(sky, p.SkyBackdrop);

            Material trunkMat = LoadOrCreateDormMat("M_Dorm3D_ExtTrunk", Hex("#4C392C"), 0.08f);
            Material leafA = CreateOrUpdateUrpMat("M_Lib3D_ExtLeafA", Hex("#3D664B"), 0.10f);
            Material leafB = CreateOrUpdateUrpMat("M_Lib3D_ExtLeafB", Hex("#527E5A"), 0.12f);
            CreateExteriorTree(ext.transform, "ExtTree_1", new Vector3(-4.6f, 0.1f, HalfD + 2.5f), 1.35f, trunkMat, leafA, leafB);
            CreateExteriorTree(ext.transform, "ExtTree_2", new Vector3(-2.6f, 0.0f, HalfD + 3.8f), 1.50f, trunkMat, leafB, leafA);
            CreateExteriorTree(ext.transform, "ExtTree_3", new Vector3(3.1f, 0.1f, HalfD + 2.6f), 1.38f, trunkMat, leafA, leafB);
            CreateExteriorTree(ext.transform, "ExtTree_4", new Vector3(4.9f, 0.0f, HalfD + 4.0f), 1.55f, trunkMat, leafB, leafA);
        }

        private static void CreateWallSegmentWithWainscot(Transform parent, string name, float minX, float maxX, float wallZ, float innerZ, LibraryPalette p)
        {
            float w = maxX - minX;
            float cx = (minX + maxX) * 0.5f;
            CreateBox(parent, name, new Vector3(cx, WallHeight * 0.5f, wallZ), new Vector3(w, WallHeight, WallThickness), p.WallCream, false);
            CreateBox(parent, name + "_Wainscot", new Vector3(cx, 0.48f, innerZ - 0.015f), new Vector3(w + 0.005f, 0.96f, 0.03f), p.WainscotWood, false);
        }

        private static void BuildLibraryWindow(Transform parent, string name, float cx, float winW, float botY, float topY, float backZ, LibraryPalette p)
        {
            float winH = topY - botY;
            float winCy = (botY + topY) * 0.5f;

            CreateBox(parent, name + "_Header", new Vector3(cx, topY + (WallHeight - topY) * 0.5f, backZ), new Vector3(winW, WallHeight - topY, WallThickness), p.WallCream, false);
            CreateBox(parent, name + "_Lower", new Vector3(cx, botY * 0.5f, backZ), new Vector3(winW, botY, WallThickness), p.WallCream, false);
            CreateBox(parent, name + "_Wainscot", new Vector3(cx, 0.48f, HalfD - 0.015f), new Vector3(winW + 0.005f, 0.96f, 0.03f), p.WainscotWood, false);

            GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = name + "_Glass";
            glass.transform.SetParent(parent, false);
            glass.transform.position = new Vector3(cx, winCy, HalfD + WallThickness * 0.52f);
            glass.transform.rotation = Quaternion.identity;
            glass.transform.localScale = new Vector3(winW - 0.08f, winH - 0.08f, 1f);
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            ApplyMat(glass, p.ClearGlass);

            // Warm wooden window frame + mullions
            float halfWinW = winW * 0.5f;
            CreateBox(parent, name + "_FrameTop", new Vector3(cx, topY + 0.03f, HalfD + 0.02f), new Vector3(winW + 0.14f, 0.08f, 0.14f), p.BeamWood, false);
            CreateBox(parent, name + "_FrameBot", new Vector3(cx, botY - 0.02f, HalfD - 0.03f), new Vector3(winW + 0.20f, 0.07f, 0.22f), p.BeamWood, false);
            CreateBox(parent, name + "_FrameL", new Vector3(cx - halfWinW - 0.03f, winCy, HalfD + 0.02f), new Vector3(0.08f, winH + 0.06f, 0.14f), p.BeamWood, false);
            CreateBox(parent, name + "_FrameR", new Vector3(cx + halfWinW + 0.03f, winCy, HalfD + 0.02f), new Vector3(0.08f, winH + 0.06f, 0.14f), p.BeamWood, false);

            float mullZ = HalfD + 0.08f;
            CreateBox(parent, name + "_MullV", new Vector3(cx, winCy, mullZ), new Vector3(0.036f, winH - 0.06f, 0.05f), p.TrimCream, false);
            CreateBox(parent, name + "_MullH1", new Vector3(cx, botY + winH * 0.33f, mullZ), new Vector3(winW - 0.06f, 0.036f, 0.05f), p.TrimCream, false);
            CreateBox(parent, name + "_MullH2", new Vector3(cx, botY + winH * 0.67f, mullZ), new Vector3(winW - 0.06f, 0.036f, 0.05f), p.TrimCream, false);
        }

        // =====================================================================
        // 2. Perimeter Tall Bookshelves, Potted Plants & Exit Door (Campus Map)
        // =====================================================================

        private static void BuildPerimeterBookshelvesAndDoor(Transform furnParent, Transform interactionParent, LibraryPalette p)
        {
            GameObject shelves = CreateChild(furnParent, "Bookshelves_Tall");

            // Back Wall tall bookshelves (between windows & corners)
            BuildTallBookcase(shelves.transform, "Bookcase_Back_LeftCorner", new Vector3(-5.75f, 0f, HalfD - 0.30f), 0f, 1.85f, 2.55f, p);
            BuildTallBookcase(shelves.transform, "Bookcase_Back_CenterL", new Vector3(-1.35f, 0f, HalfD - 0.30f), 0f, 2.10f, 2.55f, p);
            BuildTallBookcase(shelves.transform, "Bookcase_Back_CenterR", new Vector3(1.35f, 0f, HalfD - 0.30f), 0f, 2.10f, 2.55f, p);
            BuildTallBookcase(shelves.transform, "Bookcase_Back_RightCorner", new Vector3(5.75f, 0f, HalfD - 0.30f), 0f, 1.85f, 2.55f, p);

            // Right Wall tall bookshelves (north of the exit door)
            BuildTallBookcase(shelves.transform, "Bookcase_Right_1", new Vector3(HalfW - 0.30f, 0f, 3.85f), -90f, 2.05f, 2.55f, p);
            BuildTallBookcase(shelves.transform, "Bookcase_Right_2", new Vector3(HalfW - 0.30f, 0f, 1.45f), -90f, 2.05f, 2.55f, p);
            BuildTallBookcase(shelves.transform, "Bookcase_Right_3", new Vector3(HalfW - 0.30f, 0f, -0.55f), -90f, 1.55f, 2.55f, p);

            // Potted Monstera plants in corners & beside exit door
            GameObject plantPrefab = LoadAssetAtPath(TinyTreatsFbxPath) ?? LoadAssetAtPath(TinyTreatsFbxFallbackPath);
            if (plantPrefab != null)
            {
                PlacePlant(plantPrefab, furnParent, "LibraryPlant_NW", new Vector3(-6.25f, 0f, 4.65f), 1.20f, p.TinyTreatsAtlas);
                PlacePlant(plantPrefab, furnParent, "LibraryPlant_NE", new Vector3(6.15f, 0f, 5.15f), 1.15f, p.TinyTreatsAtlas);
                PlacePlant(plantPrefab, furnParent, "LibraryPlant_Door", new Vector3(HalfW - 0.65f, 0f, -3.55f), 1.10f, p.TinyTreatsAtlas);
            }

            // Cozy reading corner accents (KayKit armchair & Tiny Treats pothos)
            GameObject armchairPrefab = LoadKayKit("armchair_pillows.fbx");
            if (armchairPrefab != null)
            {
                GameObject chair = InstantiatePrefab(armchairPrefab, furnParent, "LibraryReading_Armchair");
                chair.transform.rotation = Quaternion.Euler(0f, 138f, 0f);
                ScaleToTargetHeight(chair, 0.92f);
                PlaceOnFloor(chair, new Vector3(-5.95f, 0f, -3.95f));
                ApplyMatAll(chair, p.KayKitAtlas);
            }

            GameObject pothosPrefab = LoadAssetAtPath("Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx(unity)/pothos_plant_medium_potted.fbx")
                                   ?? LoadAssetAtPath("Assets/Tiny_Treats_House_Plants_1.0_FREE/Assets/fbx/pothos_plant_medium_potted.fbx");
            if (pothosPrefab != null)
            {
                PlacePlant(pothosPrefab, furnParent, "LibraryPlant_ReadingCorner", new Vector3(-6.20f, 0f, -4.95f), 0.90f, p.TinyTreatsAtlas);
            }

            // Exit Door on Right Wall (Z = -2.20) -> opens Campus Map to return to DormRoom
            GameObject doorPrefab = LoadAssetAtPath(UltimateFbxDir + "Door_1.fbx") ?? LoadAssetAtPath(KenneyFbxDir + "doorwayFront.fbx");
            if (doorPrefab != null)
            {
                GameObject door = CreateChild(furnParent, "LibraryDoor_Exit");
                InstantiatePrefab(doorPrefab, door.transform, "LibraryDoor_Model");
                door.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                ScaleToTargetHeight(door, 2.22f);
                PlaceOnFloor(door, new Vector3(HalfW + 0.08f, 0f, -2.20f));
                ApplyMatAll(door, p.BookcaseWood);

                CreateBox(furnParent, "ExitDoorFrame_Top", new Vector3(HalfW + 0.01f, 2.26f, -2.20f), new Vector3(0.10f, 0.08f, 1.18f), p.BeamWood, false);
                CreateBox(furnParent, "ExitDoorFrame_L", new Vector3(HalfW + 0.01f, 1.13f, -1.63f), new Vector3(0.10f, 2.26f, 0.07f), p.BeamWood, false);
                CreateBox(furnParent, "ExitDoorFrame_R", new Vector3(HalfW + 0.01f, 1.13f, -2.77f), new Vector3(0.10f, 2.26f, 0.07f), p.BeamWood, false);

                Bounds doorB = CalcBounds(door);
                GameObject doorHotspot = CreateChild(interactionParent, "LibraryDoor_CampusMapHotspot");
                doorHotspot.transform.position = new Vector3(doorB.center.x - 0.10f, doorB.center.y, doorB.center.z);
                BoxCollider dc = doorHotspot.AddComponent<BoxCollider>();
                dc.size = new Vector3(Mathf.Max(doorB.size.x, 0.32f), doorB.size.y, Mathf.Max(doorB.size.z, 1.15f));
                doorHotspot.AddComponent<CampusMapDoorHotspot>();
            }
        }

        private static void BuildTallBookcase(Transform parent, string name, Vector3 pos, float yaw, float width, float height, LibraryPalette p)
        {
            GameObject bc = CreateChild(parent, name);
            bc.transform.position = pos;
            bc.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            const float depth = 0.42f;
            // Back panel, sides, top, bottom
            CreateLocalBox(bc.transform, "Back", new Vector3(0f, height * 0.5f, depth * 0.5f - 0.02f), new Vector3(width, height, 0.04f), p.BookcaseWood);
            CreateLocalBox(bc.transform, "SideL", new Vector3(-width * 0.5f + 0.03f, height * 0.5f, 0f), new Vector3(0.06f, height, depth), p.BookcaseWood);
            CreateLocalBox(bc.transform, "SideR", new Vector3(width * 0.5f - 0.03f, height * 0.5f, 0f), new Vector3(0.06f, height, depth), p.BookcaseWood);
            CreateLocalBox(bc.transform, "Top", new Vector3(0f, height - 0.03f, 0f), new Vector3(width + 0.06f, 0.06f, depth + 0.04f), p.BeamWood);
            CreateLocalBox(bc.transform, "Base", new Vector3(0f, 0.05f, 0f), new Vector3(width, 0.10f, depth), p.BeamWood);

            // 5 shelves filled with real 3D book models (KayKit book_set / book_single + Kenney books)
            GameObject kayKitBookSet = LoadKayKit("book_set.fbx");
            GameObject kayKitBookSingle = LoadKayKit("book_single.fbx");
            GameObject kenneyBooks = LoadAssetAtPath(KenneyFbxDir + "books.fbx");
            Material[] kenneyMats = { p.BookCoral, p.BookSage, p.BookMustard, p.BookNavy };

            int shelfCount = 5;
            float usableH = height - 0.24f;
            float stepY = usableH / shelfCount;
            float innerW = width - 0.16f;

            for (int s = 0; s < shelfCount; s++)
            {
                float shelfY = 0.12f + s * stepY;
                float surfaceY = s == 0 ? 0.10f : shelfY + 0.018f;
                if (s > 0)
                    CreateLocalBox(bc.transform, $"Shelf_{s}", new Vector3(0f, shelfY, 0f), new Vector3(innerW + 0.04f, 0.035f, depth - 0.04f), p.BookcaseWood);

                int slots = Mathf.Max(3, Mathf.RoundToInt(innerW / 0.42f));
                float slotW = (innerW - 0.08f) / slots;

                for (int c = 0; c < slots; c++)
                {
                    float localX = -innerW * 0.5f + 0.04f + (c + 0.5f) * slotW;
                    int pattern = (s * 5 + c * 3) % 4;
                    bool useKayKit = (pattern != 2 && kayKitBookSet != null) || kenneyBooks == null;
                    GameObject chosenPrefab = useKayKit ? (kayKitBookSet ?? kenneyBooks) : kenneyBooks;
                    if (chosenPrefab == null) continue;

                    GameObject books = InstantiatePrefab(chosenPrefab, bc.transform, $"Books_{s}_{c}");
                    float yawJitter = ((s + c) % 2 == 0 ? 180f : 0f) + (((s * 7 + c * 11) % 5) - 2) * 3.5f;
                    books.transform.localRotation = Quaternion.Euler(0f, yawJitter, 0f);

                    float targetW = Mathf.Min(slotW * 0.86f, 0.36f);
                    float targetH = Mathf.Min(stepY * 0.68f, 0.27f + ((s + c) % 3) * 0.025f);
                    FitBookClusterToSlot(books, targetW, targetH, depth - 0.10f);

                    // Sit flush on the wooden shelf board
                    Bounds b = CalcBounds(books);
                    Vector3 worldSlotCenter = bc.transform.TransformPoint(new Vector3(localX, surfaceY, -0.02f));
                    books.transform.position += new Vector3(
                        worldSlotCenter.x - b.center.x,
                        worldSlotCenter.y - b.min.y,
                        worldSlotCenter.z - b.center.z);

                    if (useKayKit)
                        ApplyMatAll(books, p.KayKitAtlas);
                    else
                        ApplyMatAll(books, kenneyMats[(s * 2 + c) % kenneyMats.Length]);

                    // Occasional flat accent book next to a cluster for natural library feel
                    if (kayKitBookSingle != null && (s + c) % 5 == 0 && slotW > 0.40f)
                    {
                        GameObject single = InstantiatePrefab(kayKitBookSingle, bc.transform, $"BookFlat_{s}_{c}");
                        single.transform.localRotation = Quaternion.Euler(0f, 15f * ((s % 2 == 0) ? 1 : -1), 0f);
                        FitBookClusterToSlot(single, 0.18f, 0.08f, 0.24f);
                        Bounds sb = CalcBounds(single);
                        Vector3 flatWorld = bc.transform.TransformPoint(new Vector3(localX + slotW * 0.24f, surfaceY, -0.05f));
                        single.transform.position += new Vector3(
                            flatWorld.x - sb.center.x,
                            flatWorld.y - sb.min.y,
                            flatWorld.z - sb.center.z);
                        ApplyMatAll(single, p.KayKitAtlas);
                    }
                }
            }
        }

        private static void FitBookClusterToSlot(GameObject go, float maxW, float maxH, float maxD)
        {
            Bounds b = CalcBounds(go);
            if (b.size.x < 0.0001f || b.size.y < 0.0001f || b.size.z < 0.0001f) return;
            float scale = Mathf.Min(maxW / b.size.x, Mathf.Min(maxH / b.size.y, maxD / b.size.z));
            go.transform.localScale *= scale;
        }

        // =====================================================================
        // 3. 5 Long Study Tables + Green Banker's Lamps + 20 SeatHotspots
        // =====================================================================

        private static void BuildTablesAnd20Seats(
            Transform furnParent,
            LibraryPalette p,
            List<Light> bankerLights,
            List<Renderer> bankerBulbs)
        {
            GameObject tablesRoot = CreateChild(furnParent, "StudyTables");
            GameObject seatsRoot = CreateChild(furnParent, "Seats");

            GameObject chairPrefab = LoadKayKit("chair_A_wood.fbx");
            GameObject booksPrefab = LoadAssetAtPath(KenneyFbxDir + "books.fbx");

            // 5 spacious tables (4 seats each = 20 seats total, matching Task 4.1 20-CCU limit)
            Vector3[] tableCenters =
            {
                new Vector3(-3.85f, 0f,  2.35f), // Table 1 -> Seats 01..04
                new Vector3(-3.85f, 0f, -1.75f), // Table 2 -> Seats 05..08
                new Vector3( 3.85f, 0f,  2.35f), // Table 3 -> Seats 09..12
                new Vector3( 3.85f, 0f, -1.75f), // Table 4 -> Seats 13..16
                new Vector3( 0.00f, 0f,  3.10f)  // Table 5 -> Seats 17..20 (center north)
            };

            const float tableW = 2.45f;
            const float tableD = 1.12f;
            const float tableH = 0.78f;

            int seatCounter = 1;
            for (int t = 0; t < tableCenters.Length; t++)
            {
                Vector3 tc = tableCenters[t];
                GameObject table = BuildLongLibraryTable(tablesRoot.transform, $"StudyTable_{t + 1:00}", tc, tableW, tableD, tableH, p);

                // Two iconic Green Banker's Lamps down the centerline of each table
                BuildBankerLamp(table.transform, $"BankerLamp_{t + 1}_L", new Vector3(-0.58f, tableH, 0f), p, bankerLights, bankerBulbs);
                BuildBankerLamp(table.transform, $"BankerLamp_{t + 1}_R", new Vector3( 0.58f, tableH, 0f), p, bankerLights, bankerBulbs);

                if (booksPrefab != null)
                {
                    GameObject b = InstantiatePrefab(booksPrefab, table.transform, $"TableBooks_{t + 1}");
                    b.transform.localRotation = Quaternion.Euler(0f, t % 2 == 0 ? 12f : -16f, 0f);
                    ScaleToTargetWidthX(b, 0.26f);
                    PlaceOnFloor(b, new Vector3(tc.x, tableH, tc.z));
                    ApplyMatAll(b, t % 2 == 0 ? p.BookSage : p.BookCoral);
                }

                // 4 Seats around each table: 2 on South side facing +Z (yaw 0), 2 on North side facing -Z (yaw 180)
                float[] seatOffsetXs = { -0.62f, 0.62f };

                // South side (facing table +Z -> yaw = 0)
                for (int s = 0; s < 2; s++)
                {
                    Vector3 chairPos = new Vector3(tc.x + seatOffsetXs[s], 0f, tc.z - (tableD * 0.5f + 0.34f));
                    CreateLibrarySeat(seatsRoot.transform, chairPrefab, seatCounter++, chairPos, 0f, new Vector3(0f, 0f, -0.78f), p.KayKitAtlas);
                }

                // North side (facing table -Z -> yaw = 180)
                for (int s = 0; s < 2; s++)
                {
                    Vector3 chairPos = new Vector3(tc.x + seatOffsetXs[s], 0f, tc.z + (tableD * 0.5f + 0.34f));
                    CreateLibrarySeat(seatsRoot.transform, chairPrefab, seatCounter++, chairPos, 180f, new Vector3(0f, 0f, 0.78f), p.KayKitAtlas);
                }
            }
        }

        private static GameObject BuildLongLibraryTable(Transform parent, string name, Vector3 center, float w, float d, float h, LibraryPalette p)
        {
            GameObject table = CreateChild(parent, name);
            table.transform.position = center;

            // Tabletop
            CreateLocalBox(table.transform, "TableTop", new Vector3(0f, h - 0.035f, 0f), new Vector3(w, 0.07f, d), p.TableWood);
            // Apron skirt
            CreateLocalBox(table.transform, "Apron", new Vector3(0f, h - 0.11f, 0f), new Vector3(w - 0.18f, 0.08f, d - 0.18f), p.BeamWood);
            // 4 sturdy wooden legs
            float lx = w * 0.5f - 0.12f;
            float lz = d * 0.5f - 0.12f;
            float legH = h - 0.07f;
            CreateLocalBox(table.transform, "Leg_FL", new Vector3(-lx, legH * 0.5f, -lz), new Vector3(0.09f, legH, 0.09f), p.BeamWood);
            CreateLocalBox(table.transform, "Leg_FR", new Vector3( lx, legH * 0.5f, -lz), new Vector3(0.09f, legH, 0.09f), p.BeamWood);
            CreateLocalBox(table.transform, "Leg_BL", new Vector3(-lx, legH * 0.5f,  lz), new Vector3(0.09f, legH, 0.09f), p.BeamWood);
            CreateLocalBox(table.transform, "Leg_BR", new Vector3( lx, legH * 0.5f,  lz), new Vector3(0.09f, legH, 0.09f), p.BeamWood);

            // NavMesh obstacle volume so players walk neatly around the tables
            BoxCollider navBlock = table.AddComponent<BoxCollider>();
            navBlock.center = new Vector3(0f, h * 0.5f, 0f);
            navBlock.size = new Vector3(w + 0.08f, h, d + 0.08f);
            return table;
        }

        private static void BuildBankerLamp(
            Transform parent, string name, Vector3 localPos,
            LibraryPalette p, List<Light> outLights, List<Renderer> outBulbs)
        {
            GameObject lamp = CreateChild(parent, name);
            lamp.transform.localPosition = localPos;

            // Brass base + stem
            CreateLocalCyl(lamp.transform, "Base", new Vector3(0f, 0.015f, 0f), new Vector3(0.14f, 0.015f, 0.14f), p.BankerBrass);
            CreateLocalCyl(lamp.transform, "Stem", new Vector3(0f, 0.15f, 0f), new Vector3(0.025f, 0.14f, 0.025f), p.BankerBrass);

            // Classic emerald green glass shade
            CreateLocalBox(lamp.transform, "GreenShade", new Vector3(0f, 0.29f, 0f), new Vector3(0.24f, 0.09f, 0.13f), p.BankerShadeGreen);

            // Emissive warm bulb underneath
            GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "Bulb";
            bulb.transform.SetParent(lamp.transform, false);
            bulb.transform.localPosition = new Vector3(0f, 0.245f, 0f);
            bulb.transform.localScale = Vector3.one * 0.055f;
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            ApplyMat(bulb, p.BankerBulb);
            outBulbs.Add(bulb.GetComponent<Renderer>());

            // Soft warm point light (one per pair of seats, no shadow cost for 10 lamps)
            GameObject lightGo = CreateChild(lamp, "BankerLamp_Light");
            lightGo.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1.0f, 0.84f, 0.52f);
            l.intensity = 0.95f;
            l.range = 3.2f;
            l.shadows = LightShadows.None;
            outLights.Add(l);
        }

        private static void CreateLibrarySeat(
            Transform parent, GameObject chairPrefab, int seatId,
            Vector3 worldPos, float facingYaw, Vector3 standOffset, Material chairMat)
        {
            GameObject seatGo = CreateChild(parent, $"Seat_{seatId:00}");
            seatGo.transform.position = worldPos;
            seatGo.transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);

            if (chairPrefab != null)
            {
                GameObject chair = InstantiatePrefab(chairPrefab, seatGo.transform, "ChairVisual");
                chair.transform.localPosition = Vector3.zero;
                chair.transform.localRotation = Quaternion.identity;
                ScaleToTargetHeight(chair, 0.90f);
                PlaceOnFloor(chair, worldPos);
                ApplyMatAll(chair, chairMat);
            }

            // SitAnchor raised onto chair seat surface (y = 0.14 matches SeatedPoseController)
            GameObject anchor = CreateChild(seatGo, "SitAnchor");
            anchor.transform.position = new Vector3(worldPos.x, 0.14f, worldPos.z);
            anchor.transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);

            BoxCollider col = seatGo.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.45f, 0f);
            col.size = new Vector3(0.56f, 0.90f, 0.56f);

            SeatHotspot hotspot = seatGo.AddComponent<SeatHotspot>();
            SerializedObject so = new SerializedObject(hotspot);
            so.FindProperty("seatId").intValue = seatId;
            so.FindProperty("sitAnchor").objectReferenceValue = anchor.transform;
            so.FindProperty("standOffset").vector3Value = standOffset;
            so.FindProperty("sitFacingYaw").floatValue = facingYaw;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Floor presence ring (Free = green, Occupied = warm amber, Mine = blue)
            GameObject ringGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringGo.name = "PresenceRing";
            ringGo.transform.SetParent(seatGo.transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 0.012f, 0f);
            ringGo.transform.localScale = new Vector3(0.68f, 0.006f, 0.68f);
            Object.DestroyImmediate(ringGo.GetComponent<Collider>());
            Material ringMat = CreateOrUpdateUrpMat("M_Lib3D_SeatRing", new Color(0.40f, 0.73f, 0.42f, 1f), 0.15f, null, new Color(0.40f, 0.73f, 0.42f, 1f), 0.25f);
            ApplyMat(ringGo, ringMat);

            // Pooled remote seated avatar + floating nameplate (inactive until occupied by another student)
            RemoteSeatOccupant remoteOcc = CreateRemoteOccupantSlot(seatGo.transform, seatId, anchor.transform.position, facingYaw);

            LibrarySeat libSeat = seatGo.AddComponent<LibrarySeat>();
            SerializedObject seatSo = new SerializedObject(libSeat);
            seatSo.FindProperty("hotspot").objectReferenceValue = hotspot;
            seatSo.FindProperty("floorRingRenderer").objectReferenceValue = ringGo.GetComponent<Renderer>();
            seatSo.FindProperty("remoteOccupant").objectReferenceValue = remoteOcc;
            seatSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static RemoteSeatOccupant CreateRemoteOccupantSlot(Transform parent, int seatId, Vector3 sitPos, float facingYaw)
        {
            GameObject occGo = CreateChild(parent, $"RemoteOccupant_{seatId:00}");
            occGo.transform.position = sitPos;
            occGo.transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);

            Transform avatarTf = occGo.transform;
            Animator anim = null;
            int variantIndex = ((seatId - 1) % 7) + 1;
            string variantPath = $"Assets/Mini Simple Characters Demo/Prefabs/mini simple demo_{variantIndex:00}.prefab";
            GameObject miniChar = AssetDatabase.LoadAssetAtPath<GameObject>(variantPath)
                               ?? AssetDatabase.LoadAssetAtPath<GameObject>(MiniSimpleCharPrefabPath);
            if (miniChar != null)
            {
                GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(miniChar, occGo.transform);
                visual.name = "RemoteAvatar";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one * 0.78f;

                Material charMat = LoadOrCreateTexturedMat("M_Dorm3D_MiniSimpleChar", MiniSimpleCharTexPath, 0.18f);
                if (charMat != null) ApplyMatAll(visual, charMat);

                anim = visual.GetComponentInChildren<Animator>(true);
                if (anim != null)
                {
                    RuntimeAnimatorController ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(MiniCharCtrlPath);
                    if (ctrl != null) anim.runtimeAnimatorController = ctrl;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                avatarTf = visual.transform;
            }

            // Procedural seated pose (alwaysSeated = true)
            SeatedPoseController seatedPose = occGo.AddComponent<SeatedPoseController>();
            SerializedObject poseSo = new SerializedObject(seatedPose);
            poseSo.FindProperty("targetAnimator").objectReferenceValue = anim;
            poseSo.FindProperty("alwaysSeated").boolValue = true;
            poseSo.ApplyModifiedPropertiesWithoutUndo();

            // World-space floating nameplate (faces camera in RemoteSeatOccupant.LateUpdate)
            GameObject platePivot = CreateChild(occGo, "NameplatePivot");
            platePivot.transform.localPosition = new Vector3(0f, 1.38f, 0f);

            GameObject plateBg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            plateBg.name = "NameplateBg";
            plateBg.transform.SetParent(platePivot.transform, false);
            plateBg.transform.localPosition = new Vector3(0f, 0f, 0.01f);
            plateBg.transform.localScale = new Vector3(0.95f, 0.22f, 1f);
            Object.DestroyImmediate(plateBg.GetComponent<Collider>());
            Material plateMat = CreateOrUpdateUrpMat("M_Lib3D_NameplateCream", new Color(0.99f, 0.96f, 0.91f, 1f), 0.05f, null, new Color(0.99f, 0.96f, 0.91f, 1f), 0.35f);
            ApplyMat(plateBg, plateMat);

            GameObject textGo = CreateChild(platePivot, "NameplateText");
            textGo.transform.localPosition = Vector3.zero;
            textGo.transform.localScale = Vector3.one * 0.018f;
            TextMesh tm = textGo.AddComponent<TextMesh>();
            tm.text = "Sinh viên";
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 68;
            tm.fontStyle = FontStyle.Bold;
            tm.color = new Color(0.29f, 0.20f, 0.14f, 1f);

            RemoteSeatOccupant remoteOcc = occGo.AddComponent<RemoteSeatOccupant>();
            SerializedObject occSo = new SerializedObject(remoteOcc);
            occSo.FindProperty("avatarRoot").objectReferenceValue = avatarTf;
            occSo.FindProperty("nameplatePivot").objectReferenceValue = platePivot.transform;
            occSo.FindProperty("nameplateText").objectReferenceValue = tm;
            occSo.ApplyModifiedPropertiesWithoutUndo();

            occGo.SetActive(false);
            return remoteOcc;
        }

        // =====================================================================
        // 4. NavMesh, SpawnPoints & Player
        // =====================================================================

        private static void BakeNavigation(GameObject architecture, GameObject furniture, GameObject decor)
        {
            MarkNavIgnored(FindDeep(architecture.transform, "Walls_And_Beams"));
            MarkNavIgnored(decor);

            Transform tables = FindDeep(furniture.transform, "StudyTables")?.transform;
            if (tables != null)
            {
                foreach (Transform t in tables)
                    MarkNavBlocker(t.gameObject);
            }

            MarkNavBlocker(FindDeep(furniture.transform, "Bookshelves_Tall"));
            MarkNavBlocker(FindDeep(furniture.transform, "LibraryDoor_Exit"));
            foreach (string plantName in new[] { "LibraryPlant_NW", "LibraryPlant_NE", "LibraryPlant_Door" })
                MarkNavBlocker(FindDeep(furniture.transform, plantName));

            NavMeshSurface surface = architecture.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.BuildNavMesh();
        }

        private static ClickMarkerEffect CreateClickMarker(Transform parent)
        {
            GameObject markerGo = CreateChild(parent, "LibraryClickMarker");
            markerGo.transform.position = Vector3.zero;

            // Build & persist a smooth 24-segment flat ring mesh so ClickMarkerEffect fades the whole ring cleanly
            string meshPath = $"{MatDir}/LibraryClickMarkerRing.asset";
            Mesh ringMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (ringMesh == null)
            {
                ringMesh = BuildFlatRingMesh(innerRadius: 0.36f, outerRadius: 0.50f, segments: 28);
                AssetDatabase.CreateAsset(ringMesh, meshPath);
            }

            MeshFilter mf = markerGo.AddComponent<MeshFilter>();
            mf.sharedMesh = ringMesh;

            MeshRenderer mr = markerGo.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sharedMaterial = CreateOrUpdateTransparentRingMat("M_Lib3D_ClickMarker", new Color(1.0f, 0.96f, 0.72f, 0.92f));

            ClickMarkerEffect effect = markerGo.AddComponent<ClickMarkerEffect>();
            SerializedObject so = new SerializedObject(effect);
            so.FindProperty("duration").floatValue = 0.85f;
            so.FindProperty("startScale").floatValue = 0.24f;
            so.FindProperty("endScale").floatValue = 0.56f;
            so.FindProperty("yOffset").floatValue = 0.03f;
            so.ApplyModifiedPropertiesWithoutUndo();

            markerGo.SetActive(false);
            return effect;
        }

        private static Mesh BuildFlatRingMesh(float innerRadius, float outerRadius, int segments)
        {
            Mesh mesh = new Mesh { name = "ClickMarkerRing" };
            Vector3[] verts = new Vector3[segments * 2];
            Vector3[] norms = new Vector3[segments * 2];
            Vector2[] uvs = new Vector2[segments * 2];
            int[] tris = new int[segments * 6];

            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                float cos = Mathf.Cos(a);
                float sin = Mathf.Sin(a);

                verts[i * 2] = new Vector3(cos * innerRadius, 0f, sin * innerRadius);
                verts[i * 2 + 1] = new Vector3(cos * outerRadius, 0f, sin * outerRadius);
                norms[i * 2] = Vector3.up;
                norms[i * 2 + 1] = Vector3.up;
                uvs[i * 2] = new Vector2(i / (float)segments, 0f);
                uvs[i * 2 + 1] = new Vector2(i / (float)segments, 1f);

                int next = (i + 1) % segments;
                int t = i * 6;
                tris[t] = i * 2;
                tris[t + 1] = i * 2 + 1;
                tris[t + 2] = next * 2 + 1;
                tris[t + 3] = i * 2;
                tris[t + 4] = next * 2 + 1;
                tris[t + 5] = next * 2;
            }

            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material CreateOrUpdateTransparentRingMat(string matName, Color baseColor)
        {
            string path = $"{MatDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (sh != null && mat.shader != sh)
            {
                mat.shader = sh;
            }

            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f);   // Alpha
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static ClickToMoveController CreatePlayer(Transform parent, Vector3 startPos, ClickMarkerEffect clickMarker)
        {
            GameObject player = new GameObject("Player");
            player.tag = "Player";
            player.transform.SetParent(parent, false);
            player.transform.position = startPos;
            player.transform.rotation = Quaternion.identity;

            NavMeshAgent agent = player.AddComponent<NavMeshAgent>();
            agent.radius = 0.22f;
            agent.height = 1.3f;
            agent.speed = 2.6f;

            CapsuleCollider cap = player.AddComponent<CapsuleCollider>();
            cap.radius = 0.22f;
            cap.height = 1.3f;
            cap.center = new Vector3(0f, 0.65f, 0f);
            cap.isTrigger = true;

            Rigidbody rb = player.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            GameObject visual = null;
            GameObject miniChar = AssetDatabase.LoadAssetAtPath<GameObject>(MiniSimpleCharPrefabPath);
            if (miniChar != null)
            {
                visual = (GameObject)PrefabUtility.InstantiatePrefab(miniChar, player.transform);
                visual.name = "StandingVisual";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one * 0.78f;

                Material charMat = LoadOrCreateTexturedMat("M_Dorm3D_MiniSimpleChar", MiniSimpleCharTexPath, 0.18f);
                if (charMat != null) ApplyMatAll(visual, charMat);

                Animator anim = visual.GetComponentInChildren<Animator>(true);
                if (anim != null)
                {
                    RuntimeAnimatorController ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(MiniCharCtrlPath);
                    if (ctrl != null) anim.runtimeAnimatorController = ctrl;
                    anim.applyRootMotion = false;
                }
            }

            ClickToMoveController ctm = player.AddComponent<ClickToMoveController>();
            SerializedObject so = new SerializedObject(ctm);
            so.FindProperty("standingVisual").objectReferenceValue = visual;
            so.FindProperty("startSeated").boolValue = false;
            so.FindProperty("clickMarker").objectReferenceValue = clickMarker;
            so.ApplyModifiedPropertiesWithoutUndo();

            SeatedPoseController sit = player.AddComponent<SeatedPoseController>();
            SerializedObject sitSo = new SerializedObject(sit);
            sitSo.FindProperty("playerController").objectReferenceValue = ctm;
            sitSo.FindProperty("targetAnimator").objectReferenceValue = visual != null ? visual.GetComponentInChildren<Animator>(true) : null;
            sitSo.ApplyModifiedPropertiesWithoutUndo();

            return ctm;
        }

        // =====================================================================
        // 5. Camera, Lighting & PostFX
        // =====================================================================

        private static Camera SetupFollowCamera(Transform parent, Vector3 focus)
        {
            const float pitch = 30f;
            const float yaw = 22f;
            const float distance = 7.8f;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 offset = rot * (Vector3.back * distance) + new Vector3(0f, 1.05f, 0f);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(parent, false);
            camGo.transform.position = focus + offset;
            camGo.transform.rotation = rot;

            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex("#EADBC4");
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 65f;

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
            so.FindProperty("boundsMinXZ").vector2Value = new Vector2(offset.x - 2.4f, offset.z - 2.2f);
            so.FindProperty("boundsMaxXZ").vector2Value = new Vector2(offset.x + 2.6f, offset.z + 2.4f);
            so.ApplyModifiedPropertiesWithoutUndo();
            return cam;
        }

        private static void SetupLightingAndPostFX(Transform parent)
        {
            GameObject lights = CreateChild(parent, "Lighting");

            GameObject sunGo = CreateChild(lights, "DirectionalLight_CozySun");
            sunGo.transform.rotation = Quaternion.Euler(44f, 148f, 0f);
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.94f, 0.84f);
            sun.intensity = 1.32f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.45f;

            GameObject fillGo = CreateChild(lights, "DirectionalLight_SoftFill");
            fillGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.95f, 0.90f, 0.84f);
            fill.intensity = 0.42f;
            fill.shadows = LightShadows.None;

            GameObject spotGo = CreateChild(lights, "SpotLight_WindowBeam");
            spotGo.transform.position = new Vector3(-3.70f, 2.85f, HalfD + 1.25f);
            spotGo.transform.LookAt(new Vector3(-1.2f, 0.4f, 1.5f));
            Light spot = spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.color = new Color(1.0f, 0.93f, 0.78f);
            spot.intensity = 6.2f;
            spot.range = 10.5f;
            spot.spotAngle = 68f;
            spot.innerSpotAngle = 24f;
            spot.shadows = LightShadows.Soft;
            spot.shadowStrength = 0.48f;

            // Symmetrical soft light beam from the right window (no extra shadow cost)
            GameObject spotRightGo = CreateChild(lights, "SpotLight_WindowBeam_Right");
            spotRightGo.transform.position = new Vector3(3.70f, 2.85f, HalfD + 1.25f);
            spotRightGo.transform.LookAt(new Vector3(1.2f, 0.4f, 1.5f));
            Light spotRight = spotRightGo.AddComponent<Light>();
            spotRight.type = LightType.Spot;
            spotRight.color = new Color(1.0f, 0.93f, 0.78f);
            spotRight.intensity = 5.4f;
            spotRight.range = 10.5f;
            spotRight.spotAngle = 68f;
            spotRight.innerSpotAngle = 24f;
            spotRight.shadows = LightShadows.None;

            // Global Post-Processing (reuses cozy ACES Filmic profile)
            GameObject volGo = CreateChild(lights, "GlobalVolume_PostFX");
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            string profilePath = $"{MatDir}/Library3D_PostFX.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }
            profile.components.RemoveAll(c => c == null);

            Tonemapping tm = GetOrAddVolumeComponent<Tonemapping>(profile);
            tm.mode.Override(TonemappingMode.ACES);

            Bloom bloom = GetOrAddVolumeComponent<Bloom>(profile);
            bloom.threshold.Override(1.18f);
            bloom.intensity.Override(0.26f);
            bloom.scatter.Override(0.60f);
            bloom.highQualityFiltering.Override(true);

            Vignette vig = GetOrAddVolumeComponent<Vignette>(profile);
            vig.intensity.Override(0.18f);
            vig.smoothness.Override(0.55f);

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
        // 6. Atmosphere, VFX & Integrated HUDs
        // =====================================================================

        private static void SetupSystemsAndHuds(
            GameObject root, GameObject architecture, Camera mainCam, ClickToMoveController playerCtm,
            List<Light> bankerLights, List<Renderer> bankerBulbs)
        {
            GameObject systems = CreateChild(root, "LibrarySystems");
            ParticleSystem rainPs = CreateRainParticles(systems.transform);
            ParticleSystem dustPs = CreateDustParticles(systems.transform);

            DormAtmosphereController atmo = systems.AddComponent<DormAtmosphereController>();
            SerializedObject atmoSo = new SerializedObject(atmo);
            atmoSo.FindProperty("sunLight").objectReferenceValue = FindDeep(root.transform, "DirectionalLight_CozySun")?.GetComponent<Light>();
            atmoSo.FindProperty("fillLight").objectReferenceValue = FindDeep(root.transform, "DirectionalLight_SoftFill")?.GetComponent<Light>();
            atmoSo.FindProperty("windowSpotLight").objectReferenceValue = FindDeep(root.transform, "SpotLight_WindowBeam")?.GetComponent<Light>();
            atmoSo.FindProperty("targetCamera").objectReferenceValue = mainCam;
            atmoSo.FindProperty("windowGlassRenderer").objectReferenceValue = FindDeep(architecture.transform, "Exterior_SkyBackdrop")?.GetComponent<Renderer>();
            atmoSo.FindProperty("rainParticles").objectReferenceValue = rainPs;
            atmoSo.FindProperty("dustMotesParticles").objectReferenceValue = dustPs;
            atmoSo.FindProperty("initialMood").enumValueIndex = (int)DormMood.Morning;
            atmoSo.FindProperty("startLampOn").boolValue = true;

            SerializedProperty flProp = atmoSo.FindProperty("fairyLights");
            flProp.arraySize = bankerLights.Count;
            for (int i = 0; i < bankerLights.Count; i++)
                flProp.GetArrayElementAtIndex(i).objectReferenceValue = bankerLights[i];

            SerializedProperty fbProp = atmoSo.FindProperty("fairyBulbRenderers");
            fbProp.arraySize = bankerBulbs.Count;
            for (int i = 0; i < bankerBulbs.Count; i++)
                fbProp.GetArrayElementAtIndex(i).objectReferenceValue = bankerBulbs[i];

            atmoSo.ApplyModifiedPropertiesWithoutUndo();

            PanelSettings panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/MainPanelSetting.asset");
            PanelSettings menuPanelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/SystemMenuMainPanelSetting.asset") ?? panelSettings;

            // 1. Atmosphere + Music HUD (sortingOrder 95)
            VisualTreeAsset atmoUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/DormAtmosphereHUD.uxml");
            if (atmoUxml != null)
            {
                GameObject hudGo = CreateChild(root, "LibraryAtmosphereHUD");
                UIDocument doc = hudGo.AddComponent<UIDocument>();
                if (panelSettings != null) doc.panelSettings = panelSettings;
                doc.visualTreeAsset = atmoUxml;
                doc.sortingOrder = 95;

                DormAtmosphereHudController hudCtrl = hudGo.AddComponent<DormAtmosphereHudController>();
                SerializedObject hudSo = new SerializedObject(hudCtrl);
                hudSo.FindProperty("atmosphere").objectReferenceValue = atmo;
                hudSo.FindProperty("playerController").objectReferenceValue = playerCtm;
                hudSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 2. FocusSessionHUD (sortingOrder 100, overrideRoomType = "library")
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
                setupSo.FindProperty("overrideRoomType").stringValue = "library";
                setupSo.ApplyModifiedPropertiesWithoutUndo();

                focusHud.AddComponent<FocusTimerController>();
                focusHud.AddComponent<RewardPopupController>();
                focusHud.AddComponent<TrainingPointsHudController>();
                focusHud.AddComponent<LogoutHudController>();
            }

            // 3. CampusMapHUD (sortingOrder 120, opened by clicking LibraryDoor_Exit)
            VisualTreeAsset campusUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/CampusMapHUD.uxml");
            if (campusUxml != null)
            {
                GameObject mapHud = CreateChild(root, "CampusMapHUD");
                UIDocument mapDoc = mapHud.AddComponent<UIDocument>();
                if (panelSettings != null) mapDoc.panelSettings = panelSettings;
                mapDoc.visualTreeAsset = campusUxml;
                mapDoc.sortingOrder = 120;

                CampusMapHudController mapCtrl = mapHud.AddComponent<CampusMapHudController>();
                SerializedObject mapSo = new SerializedObject(mapCtrl);
                mapSo.FindProperty("playerController").objectReferenceValue = playerCtm;
                mapSo.FindProperty("dormThumbnail").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/CampusMap/thumb_campus_dorm.jpg");
                mapSo.FindProperty("libraryThumbnail").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/CampusMap/thumb_campus_library.jpg");
                mapSo.FindProperty("campThumbnail").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/CampusMap/thumb_campus_camp.jpg");
                mapSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 5. Task 4.1 Presence Manager + Player Bridge + Occupancy/Toast/Tooltip HUD
            GameObject presenceGo = CreateChild(root, "LibraryPresenceSystem");
            LibraryPresenceManager presenceMgr = presenceGo.AddComponent<LibraryPresenceManager>();
            LibraryPresencePlayerBridge bridge = presenceGo.AddComponent<LibraryPresencePlayerBridge>();
            SerializedObject bridgeSo = new SerializedObject(bridge);
            bridgeSo.FindProperty("playerController").objectReferenceValue = playerCtm;
            bridgeSo.FindProperty("presenceManager").objectReferenceValue = presenceMgr;
            bridgeSo.ApplyModifiedPropertiesWithoutUndo();

            VisualTreeAsset occUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LibraryOccupancyHUD.uxml");
            if (occUxml != null)
            {
                GameObject occHud = CreateChild(root, "LibraryOccupancyHUD");
                UIDocument occDoc = occHud.AddComponent<UIDocument>();
                if (panelSettings != null) occDoc.panelSettings = panelSettings;
                occDoc.visualTreeAsset = occUxml;
                occDoc.sortingOrder = 102;
                occHud.AddComponent<LibraryOccupancyHudController>();
            }

            // 5b. LibraryChatUI inherited from CozyCampScene (shares room:library_1 via LibraryRealtimeChannel)
            VisualTreeAsset chatUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/LibraryChat.uxml");
            if (chatUxml != null)
            {
                GameObject chatHud = CreateChild(root, "LibraryChatUI");
                UIDocument chatDoc = chatHud.AddComponent<UIDocument>();
                if (panelSettings != null) chatDoc.panelSettings = panelSettings;
                chatDoc.visualTreeAsset = chatUxml;
                chatDoc.sortingOrder = 105;

                chatHud.AddComponent<RuntimeLibraryChatContextProvider>();
                LibraryChatController chatCtrl = chatHud.AddComponent<LibraryChatController>();
                SerializedObject chatSo = new SerializedObject(chatCtrl);
                chatSo.FindProperty("_standaloneTestMode").boolValue = false;
                chatSo.FindProperty("_useMockTransport").boolValue = false;
                chatSo.FindProperty("_defaultRoomChannel").stringValue = "room:library_1";
                chatSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 4. SystemMenuHUD (sortingOrder 500)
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

        private static ParticleSystem CreateRainParticles(Transform parent)
        {
            GameObject go = CreateChild(parent, "Rain_OutsideWindows");
            go.transform.position = new Vector3(0f, 3.4f, HalfD + 0.7f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, -10f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.72f;
            main.startSpeed = 4.5f;
            main.startSize = 0.025f;
            main.startColor = new Color(0.82f, 0.91f, 1.0f, 0.70f);
            main.maxParticles = 240;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 110f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(9.5f, 0.05f, 0.5f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.y = -4.5f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 7.5f;
            psr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{DormMatDir}/M_Dorm3D_RainStreak.mat")
                              ?? CreateOrUpdateParticleMat("M_Lib3D_RainStreak", new Color(0.84f, 0.92f, 1.0f, 0.70f));

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static ParticleSystem CreateDustParticles(Transform parent)
        {
            GameObject go = CreateChild(parent, "SunDustMotes");
            go.transform.position = new Vector3(0f, 1.85f, 1.8f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.030f);
            main.startColor = new Color(1.0f, 0.95f, 0.74f, 0.45f);
            main.maxParticles = 55;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 8f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(8.5f, 1.8f, 5.5f);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = CreateOrUpdateParticleMat("M_Lib3D_DustMote", new Color(1.0f, 0.95f, 0.78f, 0.50f));
            return ps;
        }

        // =====================================================================
        // Palette & Utility Helpers
        // =====================================================================

        private static LibraryPalette BuildPalette()
        {
            Texture2D woodTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{DormMatDir}/T_Dorm3D_WoodPlanks.png");
            Material floorMat = CreateOrUpdateUrpMat("M_Lib3D_FloorWood", Color.white, 0.30f, woodTex);
            if (floorMat != null && woodTex != null)
            {
                floorMat.SetTextureScale("_BaseMap", new Vector2(7.5f, 6.5f));
                EditorUtility.SetDirty(floorMat);
            }

            return new LibraryPalette
            {
                FloorWood = floorMat,
                WallCream = CreateOrUpdateUrpMat("M_Lib3D_WallCream", Hex("#F2E6CE"), 0.08f),
                WainscotWood = CreateOrUpdateUrpMat("M_Lib3D_WainscotWood", Hex("#9B6B43"), 0.18f),
                BeamWood = CreateOrUpdateUrpMat("M_Lib3D_BeamWood", Hex("#7A4E2D"), 0.16f),
                TrimCream = CreateOrUpdateUrpMat("M_Lib3D_TrimCream", Hex("#F6EFE0"), 0.12f),
                TableWood = CreateOrUpdateUrpMat("M_Lib3D_TableWood", Hex("#B87B48"), 0.24f),
                BookcaseWood = CreateOrUpdateUrpMat("M_Lib3D_BookcaseWood", Hex("#8E5D38"), 0.18f),
                RunnerRed = CreateOrUpdateUrpMat("M_Lib3D_RunnerRed", Hex("#A34034"), 0.06f),
                RunnerGoldTrim = CreateOrUpdateUrpMat("M_Lib3D_RunnerGold", Hex("#C89B58"), 0.10f),
                BankerShadeGreen = CreateOrUpdateUrpMat("M_Lib3D_BankerGreen", Hex("#2F8A4D"), 0.38f, null, Hex("#3FB866"), 0.35f),
                BankerBrass = CreateOrUpdateUrpMat("M_Lib3D_BankerBrass", Hex("#C9A04F"), 0.55f),
                BankerBulb = CreateOrUpdateUrpMat("M_Lib3D_BankerBulb", Hex("#FFF7D6"), 0.20f, null, Hex("#FFD98A"), 2.0f),
                ClearGlass = AssetDatabase.LoadAssetAtPath<Material>($"{DormMatDir}/M_Dorm3D_ClearGlass.mat")
                          ?? CreateOrUpdateUrpMat("M_Lib3D_Glass", new Color(0.80f, 0.90f, 1.0f, 1f), 0.5f),
                SkyBackdrop = CreateOrUpdateUrpMat("M_Lib3D_SkyBackdrop", Hex("#9BC4E8"), 0.0f, null, Hex("#AED4F4"), 0.6f),
                KayKitAtlas = LoadOrCreateTexturedMat("M_Dorm3D_KayKitAtlas", KayKitTexPath, 0.18f),
                TinyTreatsAtlas = LoadOrCreateTexturedMat("M_Dorm3D_TinyTreatsAtlas", TinyTreatsTexPath, 0.20f),
                BookCoral = CreateOrUpdateUrpMat("M_Lib3D_BookCoral", Hex("#C86D5B"), 0.14f),
                BookSage = CreateOrUpdateUrpMat("M_Lib3D_BookSage", Hex("#6F9470"), 0.14f),
                BookMustard = CreateOrUpdateUrpMat("M_Lib3D_BookMustard", Hex("#D4A650"), 0.14f),
                BookNavy = CreateOrUpdateUrpMat("M_Lib3D_BookNavy", Hex("#4C6686"), 0.14f)
            };
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace("\\", "/");
            string leaf = System.IO.Path.GetFileName(path);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static GameObject CreateChild(GameObject parent, string name) => CreateChild(parent.transform, name);
        private static GameObject CreateChild(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            ApplyMat(go, mat);
            return go;
        }

        private static void CreateLocalBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            ApplyMat(go, mat);
        }

        private static void CreateLocalCyl(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            ApplyMat(go, mat);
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
            ApplyMat(q, mat);
        }

        private static void CreateExteriorTree(Transform parent, string name, Vector3 basePos, float scale, Material trunkMat, Material leafA, Material leafB)
        {
            GameObject tree = CreateChild(parent, name);
            tree.transform.position = basePos;
            CreateLocalCyl(tree.transform, "Trunk", new Vector3(0f, 0.85f * scale, 0f), new Vector3(0.22f * scale, 0.85f * scale, 0.22f * scale), trunkMat);

            Vector3[] puffs = { new Vector3(0f, 1.75f, 0f), new Vector3(-0.42f, 1.48f, 0.15f), new Vector3(0.42f, 1.52f, -0.10f), new Vector3(0.10f, 2.18f, 0.05f) };
            float[] radii = { 0.82f, 0.62f, 0.65f, 0.58f };
            for (int i = 0; i < puffs.Length; i++)
            {
                GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                puff.name = $"Canopy_{i}";
                puff.transform.SetParent(tree.transform, false);
                puff.transform.localPosition = puffs[i] * scale;
                puff.transform.localScale = Vector3.one * (radii[i] * scale);
                Object.DestroyImmediate(puff.GetComponent<Collider>());
                ApplyMat(puff, i % 2 == 0 ? leafA : leafB);
            }
        }

        private static void PlacePlant(GameObject prefab, Transform parent, string name, Vector3 pos, float height, Material mat)
        {
            GameObject plant = InstantiatePrefab(prefab, parent, name);
            plant.transform.rotation = Quaternion.Euler(0f, -30f, 0f);
            ScaleToTargetHeight(plant, height);
            PlaceOnFloor(plant, pos);
            ApplyMatAll(plant, mat);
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

        private static void MarkNavBlocker(GameObject go)
        {
            if (go == null) return;
            NavMeshModifier m = go.AddComponent<NavMeshModifier>();
            m.overrideArea = true;
            m.area = 1;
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

        private static GameObject LoadKayKit(string fileName) =>
            LoadAssetAtPath(KayKitFbxDir + fileName) ?? LoadAssetAtPath(KayKitFbxFallbackDir + fileName);

        private static GameObject LoadAssetAtPath(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

        private static GameObject InstantiatePrefab(GameObject asset, Transform parent, string name)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            if (inst == null) inst = Object.Instantiate(asset, parent);
            inst.name = name;
            return inst;
        }

        private static Bounds CalcBounds(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.5f);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        private static void ScaleToTargetHeight(GameObject go, float targetH)
        {
            Bounds b = CalcBounds(go);
            if (b.size.y > 0.001f) go.transform.localScale *= targetH / b.size.y;
        }

        private static void ScaleToTargetWidthX(GameObject go, float targetX)
        {
            Bounds b = CalcBounds(go);
            if (b.size.x > 0.001f) go.transform.localScale *= targetX / b.size.x;
        }

        private static void PlaceOnFloor(GameObject go, Vector3 targetPos)
        {
            go.transform.position = targetPos;
            Bounds b = CalcBounds(go);
            go.transform.position += new Vector3(targetPos.x - b.center.x, targetPos.y - b.min.y, targetPos.z - b.center.z);
        }

        private static void ApplyMat(GameObject go, Material mat)
        {
            if (go == null || mat == null) return;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
        }

        private static void ApplyMatAll(GameObject go, Material mat)
        {
            if (go == null || mat == null) return;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                Material[] arr = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < arr.Length; i++) arr[i] = mat;
                r.sharedMaterials = arr;
            }
        }

        private static Material LoadOrCreateDormMat(string name, Color color, float smoothness)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>($"{DormMatDir}/{name}.mat");
            return m != null ? m : CreateOrUpdateUrpMat(name, color, smoothness);
        }

        private static Material LoadOrCreateTexturedMat(string name, string texPath, float smoothness)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>($"{DormMatDir}/{name}.mat");
            if (m != null) return m;
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            return CreateOrUpdateUrpMat(name, Color.white, smoothness, tex);
        }

        private static Material CreateOrUpdateUrpMat(string name, Color color, float smoothness, Texture2D baseMap = null, Color? emission = null, float emissionStrength = 0f)
        {
            string path = $"{MatDir}/{name}.mat";
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            if (baseMap != null) mat.SetTexture("_BaseMap", baseMap);

            if (emission.HasValue && emissionStrength > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value * emissionStrength);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateParticleMat(string name, Color color)
        {
            string path = $"{MatDir}/{name}.mat";
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
    }
}
