#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SakayTayo.Passengers.Editor
{
    /// <summary>One-click scene wiring for the existing drop-off marker art.</summary>
    public static class DropOffMarkerSetupUtility
    {
        private const string SpritePath = "Assets/Art/Sprites/Environment/Houses Buildings/dropoff_marker_rotating_4_frames.png";
        private const string ControllerPath = "Assets/Art/Sprites/Environment/Houses Buildings/DropOff.controller";
        private const string PrefabPath = "Assets/Prefabs/System/DropOffMarker.prefab";

        [MenuItem("SakayTayo/Passengers/Set Up Drop-off Markers In Open Scene")]
        private static void SetUpOpenScene()
        {
            Sprite sprite = FindFirstSprite();
            if (sprite == null)
            {
                Debug.LogError("Drop-off marker setup could not find the existing marker sprite at: " + SpritePath);
                return;
            }

            GameObject markerPrefab = CreateOrUpdatePrefab(sprite);
            TricyclePassengerHandler[] handlers = Object.FindObjectsByType<TricyclePassengerHandler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (handlers.Length == 0)
            {
                Debug.LogError("Drop-off marker setup found no TricyclePassengerHandler in the open scene.");
                return;
            }

            foreach (TricyclePassengerHandler handler in handlers)
            {
                DropOffMarkerSystem markers = handler.GetComponent<DropOffMarkerSystem>();
                if (markers == null) markers = Undo.AddComponent<DropOffMarkerSystem>(handler.gameObject);

                SerializedObject serialized = new SerializedObject(markers);
                serialized.FindProperty("markerPrefab").objectReferenceValue = markerPrefab;
                serialized.FindProperty("sortingLayerName").stringValue = "Default";
                serialized.FindProperty("sortingOrder").intValue = 100;
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(markers);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"Drop-off marker setup complete: assigned '{markerPrefab.name}' to {handlers.Length} tricycle handler(s). Save the scene.");
        }

        private static Sprite FindFirstSprite()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(SpritePath);
            for (int i = 0; i < assets.Length; i++)
                if (assets[i] is Sprite sprite) return sprite;
            return null;
        }

        private static GameObject CreateOrUpdatePrefab(Sprite sprite)
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;

            var marker = new GameObject("DropOffMarker");
            var renderer = marker.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingLayerName = "Default";
            renderer.sortingOrder = 100;

            RuntimeAnimatorController controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            if (controller != null) marker.AddComponent<Animator>().runtimeAnimatorController = controller;
            else Debug.LogWarning("Drop-off marker setup could not find its Animator Controller; it will still pulse.");

            marker.AddComponent<DropOffMarkerPulse>();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(marker, PrefabPath);
            Object.DestroyImmediate(marker);
            AssetDatabase.SaveAssets();
            return prefab;
        }
    }
}
#endif
