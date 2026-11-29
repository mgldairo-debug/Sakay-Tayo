#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SakayTayo.Passengers.EditorTools
{
    /// <summary>
    /// Creates the tiny white placeholder sprites used by the passenger test scene.
    /// It never overwrites an existing PNG.
    /// </summary>
    public static class PlaceholderSpriteGenerator
    {
        private const string PlaceholderFolder = "Assets/Art/Placeholders";
        private const int TextureSize = 64;
        private const int PixelsPerUnit = 32;

        [MenuItem("Tools/Sakay Tayo/Generate Passenger Placeholder Sprites")]
        public static void GeneratePassengerPlaceholderSprites()
        {
            EnsureFolder(PlaceholderFolder);
            CreateIfMissing("passenger_placeholder_square.png", false);
            CreateIfMissing("passenger_placeholder_circle.png", true);
            AssetDatabase.SaveAssets();
            Debug.Log("Passenger placeholder sprites are ready in Assets/Art/Placeholders/.");
        }

        private static void CreateIfMissing(string fileName, bool makeCircle)
        {
            string assetPath = PlaceholderFolder + "/" + fileName;
            string projectPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath);

            if (!File.Exists(projectPath))
            {
                Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
                Color32[] pixels = new Color32[TextureSize * TextureSize];
                float radius = (TextureSize - 1) * 0.5f;
                Vector2 centre = new Vector2(radius, radius);

                for (int y = 0; y < TextureSize; y++)
                {
                    for (int x = 0; x < TextureSize; x++)
                    {
                        bool opaque = !makeCircle || Vector2.Distance(new Vector2(x, y), centre) <= radius;
                        pixels[y * TextureSize + x] = opaque
                            ? new Color32(255, 255, 255, 255)
                            : new Color32(255, 255, 255, 0);
                    }
                }

                texture.SetPixels32(pixels);
                texture.Apply();
                File.WriteAllBytes(projectPath, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;

            string parent = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
