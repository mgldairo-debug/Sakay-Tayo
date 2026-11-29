#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SakayTayo.Passengers;
 
namespace SakayTayo.Passengers.EditorTools
{
    /// <summary>
    /// Creates a connected grid of RoadNodes for visually comparing A* and Dijkstra.
    /// The tool intentionally only edits the dedicated Passengers_Miguel scene.
    /// </summary>
    public class RoadNodeGridGenerator : EditorWindow
    {
        private const string RequiredSceneName = "Passengers_Miguel";
        // The scene utility's starter graph uses the same root, so generating a larger benchmark
        // graph replaces it instead of leaving disconnected node islands in the benchmark sample.
        private const string RootName = "PassengerRoadNodes";
 
        private int columns = 20;
        private int rows = 20;
        private float spacing = 1f;
        private Vector2 origin = new Vector2(-9.5f, -9.5f);
 
        [MenuItem("Tools/Sakay Tayo/Passengers/Road Node Grid Generator")]
        private static void ShowWindow()
        {
            GetWindow<RoadNodeGridGenerator>("Road Node Grid");
        }
 
        private void OnGUI()
        {
            EditorGUILayout.LabelField("Passengers_Miguel Road Graph", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Creates a bidirectionally linked grid under PassengerRoadNodes. Use a larger grid to make A*'s lower search work easy to see in the benchmark.",
                MessageType.Info);
 
            columns = Mathf.Max(2, EditorGUILayout.IntField("Columns", columns));
            rows = Mathf.Max(2, EditorGUILayout.IntField("Rows", rows));
            spacing = Mathf.Max(0.1f, EditorGUILayout.FloatField("Spacing", spacing));
            origin = EditorGUILayout.Vector2Field("Bottom-left Origin", origin);
 
            using (new EditorGUI.DisabledScope(!Passenger.IsPassengersMiguelScene))
            {
                if (GUILayout.Button("Generate / Replace Grid")) GenerateGrid();
            }
 
            if (!Passenger.IsPassengersMiguelScene)
                EditorGUILayout.HelpBox("Open Passengers_Miguel before generating a grid.", MessageType.Warning);
        }
 
        private void GenerateGrid()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!Passenger.IsPassengersMiguelScene)
            {
                Debug.LogError("Road node grids can only be generated in Passengers_Miguel.");
                return;
            }
 
            GameObject existingRoot = GameObject.Find(RootName);
            if (existingRoot != null)
            {
                bool replace = EditorUtility.DisplayDialog(
                    "Replace Road Node Grid?",
                    "This removes the current PassengerRoadNodes graph and replaces it with the requested grid.",
                    "Replace",
                    "Cancel");
                if (!replace) return;
                Undo.DestroyObjectImmediate(existingRoot);
            }
 
            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Create road node grid");
 
            RoadNode[,] grid = new RoadNode[columns, rows];
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    GameObject nodeObject = new GameObject($"RoadNode_{x:D2}_{y:D2}");
                    Undo.RegisterCreatedObjectUndo(nodeObject, "Create road node");
                    nodeObject.transform.SetParent(root.transform);
                    nodeObject.transform.position = origin + new Vector2(x * spacing, y * spacing);
                    grid[x, y] = nodeObject.AddComponent<RoadNode>();
                }
            }
 
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    RoadNode node = grid[x, y];
                    if (x > 0) node.AddBidirectionalNeighbor(grid[x - 1, y]);
                    if (y > 0) node.AddBidirectionalNeighbor(grid[x, y - 1]);
                }
            }
 
            RoadGraph graph = Object.FindFirstObjectByType<RoadGraph>();
            if (graph != null)
            {
                graph.findNodesInScene = true;
                EditorUtility.SetDirty(graph);
            }
 
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            Debug.Log($"Generated {columns * rows} RoadNodes for Passengers_Miguel.", root);
        }
    }
}
#endif