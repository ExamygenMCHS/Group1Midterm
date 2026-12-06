using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

//where the watering can lies on a new farm: on the ground inside the north-east corner of the field fence, the corner
//nearest the pond (the well is an upgrade now, so the can no longer waits by it). Only The Farm's pickup moves; the
//prefab and the intro's copy keep their values. Running it again changes nothing.
public static class WateringCanSpawn
{
    private const string FarmScenePath = "Assets/Game/Scenes/The Farm.unity";
    //inside the corner where the east fence (x 4.98) meets the north fence (z 8.9): clear of both fences, the scarecrow, the field's
    //last row of tiles (z up to 6.8) and of the path through the east gap to the pond
    public static readonly Vector3 Spot = new Vector3(4.15f, 0f, 8.45f);
    public const string WhereText = "in the corner of the field nearest the pond";

    [MenuItem("Tools/Well/Place Watering Can")]
    public static void PlaceMenu()
    {
        Debug.Log(Place());
    }

    public static string Place()
    {
        var scene = SceneManagerFarm();
        ToolPickup can = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ToolPickup>(true))
            .FirstOrDefault(p => p.name == "Watering Can Pickup");
        if (can == null)
            return "watering can: NOT FOUND in The Farm";
        Vector3 spot = Spot;
        spot.y = can.transform.position.y;
        bool moved = (can.transform.position - spot).sqrMagnitude > 1e-6f;
        if (moved)
            can.transform.position = spot;
        var so = new SerializedObject(can);
        SerializedProperty where = so.FindProperty("whereText");
        if (where.stringValue != WhereText)
        {
            where.stringValue = WhereText;
            so.ApplyModifiedPropertiesWithoutUndo();
            moved = true;
        }
        if (moved)
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(can.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(can);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "watering can: placed at " + can.transform.position;
        }
        return "watering can: checked at " + can.transform.position;
    }

    private static UnityEngine.SceneManagement.Scene SceneManagerFarm()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(FarmScenePath);
        if (!scene.IsValid() || !scene.isLoaded)
            scene = EditorSceneManager.OpenScene(FarmScenePath, OpenSceneMode.Single);
        return scene;
    }
}
