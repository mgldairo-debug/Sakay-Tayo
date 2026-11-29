#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace SakayTayo.Vehicle.EditorTools
{
    /// <summary>
    /// Tools > Sakay Tayo > Build Driving Test Setup
    /// Creates, in the open scene: a placeholder tricycle (primitive sprites, no art needed), a checkered
    /// ground so motion is visible, obstacles, flood puddles, a follow camera and on-screen touch controls.
    /// Also creates default stat + upgrade assets. Safe to run again: existing assets are reused.
    /// </summary>
    public static class TricycleSetupMenu
    {
        private const string ArtDir = "Assets/Art/Placeholders";
        private const string VehicleDir = "Assets/Data/Vehicles";
        private const string UpgradeDir = "Assets/Data/Upgrades";

        [MenuItem("Tools/Sakay Tayo/Build Driving Test Setup")]
        public static void Build()
        {
            EnsureFolder(ArtDir);
            EnsureFolder(VehicleDir);
            EnsureFolder(UpgradeDir);

            Sprite square = GetOrCreateSprite("ph_square.png", 4, 4, 4, false, (x, y) => Color.white);
            Sprite checker = GetOrCreateSprite("ph_checker.png", 32, 32, 4, true, (x, y) =>
                ((x / 16 + y / 16) % 2 == 0) ? new Color(0.30f, 0.34f, 0.30f) : new Color(0.36f, 0.40f, 0.36f));

            VehicleStatsData data = CreateVehicleData();
            VehicleUpgrade[] upgrades = CreateUpgrades();

            CreateGround(checker);
            CreateArena(square);
            TricycleController trike = CreateTricycle(square, data, upgrades);
            SetupCamera(trike);
            CreateTouchControls(square, trike);

            AssetDatabase.SaveAssets();
            UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();
            Selection.activeGameObject = trike.gameObject;
            Debug.Log("Sakay Tayo driving test setup created. Press Play, drive with WASD / arrow keys, or use the on-screen buttons.");
        }

        // ------------------------------------------------------------------ Data assets

        private static VehicleStatsData CreateVehicleData()
        {
            string path = VehicleDir + "/Vehicle_AlingBerta.asset";
            var data = AssetDatabase.LoadAssetAtPath<VehicleStatsData>(path);
            if (data != null) return data;

            data = ScriptableObject.CreateInstance<VehicleStatsData>();
            data.displayName = "Aling Berta";
            data.stats = VehicleStatBlock.Default;
            AssetDatabase.CreateAsset(data, path);
            return data;
        }

        private static VehicleUpgrade[] CreateUpgrades()
        {
            return new[]
            {
                CreateUpgrade("Upgrade_EngineTuneUp", "engine_tuneup", "Engine Tune-Up",
                    "A mechanic's touch. Faster top speed and pickup.", 800,
                    new StatModifier(VehicleStatType.MaxSpeed, ModifierOp.PercentAdd, 0.20f),
                    new StatModifier(VehicleStatType.Acceleration, ModifierOp.PercentAdd, 0.15f)),
                CreateUpgrade("Upgrade_GripTires", "grip_tires", "Fresh Tires",
                    "More grip, sharper turns, safer in the wet.", 600,
                    new StatModifier(VehicleStatType.LateralGrip, ModifierOp.PercentAdd, 0.30f),
                    new StatModifier(VehicleStatType.HighSpeedGripLoss, ModifierOp.PercentAdd, -0.30f),
                    new StatModifier(VehicleStatType.BrakingForce, ModifierOp.PercentAdd, 0.15f)),
                CreateUpgrade("Upgrade_FuelSaver", "fuel_saver", "Fuel-Saver Carburetor",
                    "Burns less fuel per kilometre and fits a bigger tank.", 700,
                    new StatModifier(VehicleStatType.FuelPerUnitDistance, ModifierOp.PercentAdd, -0.20f),
                    new StatModifier(VehicleStatType.FuelTankCapacity, ModifierOp.Additive, 2f))
            };
        }

        private static VehicleUpgrade CreateUpgrade(string file, string id, string displayName,
            string description, int cost, params StatModifier[] modifiers)
        {
            string path = UpgradeDir + "/" + file + ".asset";
            var upgrade = AssetDatabase.LoadAssetAtPath<VehicleUpgrade>(path);
            if (upgrade != null) return upgrade;

            upgrade = ScriptableObject.CreateInstance<VehicleUpgrade>();
            upgrade.id = id;
            upgrade.displayName = displayName;
            upgrade.description = description;
            upgrade.cost = cost;
            upgrade.SetModifiers(modifiers);
            AssetDatabase.CreateAsset(upgrade, path);
            return upgrade;
        }

        // ------------------------------------------------------------------ Scene objects

        private static void CreateGround(Sprite checker)
        {
            if (GameObject.Find("Ground_Placeholder") != null) return;

            var ground = new GameObject("Ground_Placeholder");
            Undo.RegisterCreatedObjectUndo(ground, "Create ground");
            var sr = ground.AddComponent<SpriteRenderer>();
            sr.sprite = checker;
            sr.drawMode = SpriteDrawMode.Tiled;
            sr.size = new Vector2(160f, 160f);
            sr.sortingOrder = -10;
        }

        private static void CreateArena(Sprite square)
        {
            if (GameObject.Find("TestArena") != null) return;

            var arena = new GameObject("TestArena");
            Undo.RegisterCreatedObjectUndo(arena, "Create arena");

            // Boundary walls
            CreateBlock(arena.transform, "Wall_N", square, new Vector2(0f, 60f), new Vector2(122f, 2f), new Color(0.25f, 0.2f, 0.2f));
            CreateBlock(arena.transform, "Wall_S", square, new Vector2(0f, -60f), new Vector2(122f, 2f), new Color(0.25f, 0.2f, 0.2f));
            CreateBlock(arena.transform, "Wall_E", square, new Vector2(60f, 0f), new Vector2(2f, 122f), new Color(0.25f, 0.2f, 0.2f));
            CreateBlock(arena.transform, "Wall_W", square, new Vector2(-60f, 0f), new Vector2(2f, 122f), new Color(0.25f, 0.2f, 0.2f));

            // Slalom cones (handling test)
            for (int i = 0; i < 8; i++)
            {
                float x = 8f + i * 6f;
                float y = (i % 2 == 0) ? 2.5f : -2.5f;
                CreateBlock(arena.transform, "Cone_" + i, square, new Vector2(x, y), new Vector2(0.9f, 0.9f), new Color(0.95f, 0.45f, 0.1f));
            }

            // Crates and buildings (collision test)
            CreateBlock(arena.transform, "Building_A", square, new Vector2(-14f, 10f), new Vector2(10f, 8f), new Color(0.55f, 0.45f, 0.4f));
            CreateBlock(arena.transform, "Building_B", square, new Vector2(-16f, -14f), new Vector2(8f, 12f), new Color(0.5f, 0.5f, 0.55f));
            CreateBlock(arena.transform, "Crate_A", square, new Vector2(10f, 18f), new Vector2(3f, 3f), new Color(0.6f, 0.45f, 0.25f));
            CreateBlock(arena.transform, "Crate_B", square, new Vector2(22f, -16f), new Vector2(4f, 2f), new Color(0.6f, 0.45f, 0.25f));

            // Flood puddles: slower, much less grip (Chapter 4 preview)
            CreatePuddle(arena.transform, square, new Vector2(0f, -18f), new Vector2(14f, 8f));
            CreatePuddle(arena.transform, square, new Vector2(32f, 14f), new Vector2(10f, 10f));
        }

        private static void CreateBlock(Transform parent, string name, Sprite sprite, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = 0;

            var col = go.AddComponent<BoxCollider2D>();
            col.size = Vector2.one; // sprite is 1x1 unit, scaled by the transform
        }

        private static void CreatePuddle(Transform parent, Sprite sprite, Vector2 pos, Vector2 size)
        {
            var go = new GameObject("FloodPuddle");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = new Color(0.2f, 0.45f, 0.8f, 0.55f);
            sr.sortingOrder = -5;

            var col = go.AddComponent<BoxCollider2D>();
            col.size = Vector2.one;
            col.isTrigger = true;

            var zone = go.AddComponent<SurfaceZone2D>();
            zone.Modifiers.Clear();
            zone.Modifiers.Add(new StatModifier(VehicleStatType.MaxSpeed, ModifierOp.PercentAdd, -0.40f));
            zone.Modifiers.Add(new StatModifier(VehicleStatType.Acceleration, ModifierOp.PercentAdd, -0.30f));
            zone.Modifiers.Add(new StatModifier(VehicleStatType.LateralGrip, ModifierOp.PercentAdd, -0.65f));
        }

        private static TricycleController CreateTricycle(Sprite square, VehicleStatsData data, VehicleUpgrade[] upgrades)
        {
            var existing = UnityEngine.Object.FindObjectsByType<TricycleController>(FindObjectsSortMode.None);
            if (existing.Length > 0) return existing[0];

            var go = new GameObject("Tricycle_Placeholder");
            Undo.RegisterCreatedObjectUndo(go, "Create tricycle");
            go.tag = "Player";
            go.transform.position = Vector3.zero;

            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(1.3f, 1.6f);

            // RequireComponent pulls in Rigidbody2D, TricycleInput and VehicleStatsRuntime.
            var controller = go.AddComponent<TricycleController>();

            var statsRuntime = go.GetComponent<VehicleStatsRuntime>();
            statsRuntime.SetBaseData(data);
            EditorUtility.SetDirty(statsRuntime);

            var hud = go.AddComponent<DrivingDebugHUD>();
            hud.SetTestUpgrades(upgrades);
            EditorUtility.SetDirty(hud);

            var rb = go.GetComponent<Rigidbody2D>();
            rb.gravityScale = 0f;

            // Placeholder look: motorbike strip (left), sidecar (right), yellow nose so heading is obvious.
            AddVisual(go.transform, "Bike", square, new Vector2(-0.45f, 0f), new Vector2(0.35f, 1.6f), new Color(0.2f, 0.2f, 0.22f), 5);
            AddVisual(go.transform, "Sidecar", square, new Vector2(0.2f, -0.1f), new Vector2(0.8f, 1.2f), new Color(0.95f, 0.55f, 0.1f), 5);
            AddVisual(go.transform, "Nose", square, new Vector2(-0.45f, 0.65f), new Vector2(0.3f, 0.3f), new Color(1f, 0.9f, 0.2f), 6);

            return controller;
        }

        private static void AddVisual(Transform parent, string name, Sprite sprite, Vector2 localPos, Vector2 size, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
        }

        private static void SetupCamera(TricycleController trike)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera");
                Undo.RegisterCreatedObjectUndo(camGo, "Create camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }

            cam.orthographic = true;
            cam.orthographicSize = 7f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.12f, 0.1f);
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.transform.rotation = Quaternion.identity;

            var follow = cam.GetComponent<TopDownCameraFollow>();
            if (follow == null) follow = cam.gameObject.AddComponent<TopDownCameraFollow>();
            follow.SetTarget(trike);
            EditorUtility.SetDirty(follow);
        }

        // ------------------------------------------------------------------ Touch controls (uGUI)

        private static void CreateTouchControls(Sprite square, TricycleController trike)
        {
            if (GameObject.Find("DriveControlsCanvas") != null) return;

            var canvasGo = new GameObject("DriveControlsCanvas");
            Undo.RegisterCreatedObjectUndo(canvasGo, "Create drive controls");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            EnsureEventSystem();

            // Left thumb: steering. Right thumb: brake + gas.
            HoldButton left = CreateButton(canvasGo.transform, "Btn_Left", "<", square, new Vector2(0f, 0f), new Vector2(50f, 50f), new Vector2(260f, 260f), new Color(1f, 1f, 1f, 0.35f));
            HoldButton right = CreateButton(canvasGo.transform, "Btn_Right", ">", square, new Vector2(0f, 0f), new Vector2(340f, 50f), new Vector2(260f, 260f), new Color(1f, 1f, 1f, 0.35f));
            HoldButton brake = CreateButton(canvasGo.transform, "Btn_Brake", "BRAKE", square, new Vector2(1f, 0f), new Vector2(-400f, 50f), new Vector2(240f, 240f), new Color(0.9f, 0.25f, 0.2f, 0.45f));
            HoldButton gas = CreateButton(canvasGo.transform, "Btn_Gas", "GAS", square, new Vector2(1f, 0f), new Vector2(-50f, 50f), new Vector2(300f, 300f), new Color(0.25f, 0.8f, 0.3f, 0.45f));

            var controls = canvasGo.AddComponent<MobileDriveControls>();
            controls.Bind(trike.GetComponent<TricycleInput>(), left, right, gas, brake);
            EditorUtility.SetDirty(controls);
        }

        private static HoldButton CreateButton(Transform parent, string name, string label, Sprite sprite,
            Vector2 anchor, Vector2 anchoredPos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;

            var button = go.AddComponent<HoldButton>();

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var textRt = (RectTransform)textGo.transform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;

            var text = textGo.AddComponent<Text>();
            text.text = label;
            text.alignment = TextAnchor.MiddleCenter;
            text.fontSize = label.Length > 1 ? 52 : 90;
            text.color = Color.white;
            text.raycastTarget = false;
#if UNITY_2022_2_OR_NEWER
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
#else
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
#endif
            return button;
        }

        private static void EnsureEventSystem()
        {
#if UNITY_2023_1_OR_NEWER
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
#else
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() != null) return;
#endif
            var es = new GameObject("EventSystem", typeof(EventSystem));
            Undo.RegisterCreatedObjectUndo(es, "Create EventSystem");
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        // ------------------------------------------------------------------ Asset helpers

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static Sprite GetOrCreateSprite(string fileName, int width, int height, int pixelsPerUnit,
            bool tiled, Func<int, int, Color> pixel)
        {
            string assetPath = ArtDir + "/" + fileName;
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
            if (existing != null) return existing;

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var colors = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    colors[y * width + x] = pixel(x, y);
            tex.SetPixels(colors);
            tex.Apply();

            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            File.WriteAllBytes(Path.Combine(projectRoot, assetPath), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = pixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = tiled ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect; // required for Tiled draw mode
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }
    }
}
#endif
