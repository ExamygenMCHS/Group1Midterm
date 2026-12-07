using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

//the farm's well as an upgrade (like the southwest field): its icon (rendered from the well model itself), the
//workbench recipe (10 stone + 5 wood, the bench's second row after the field deed), the trader's "Well" row on the
//Equipment tab (a copy of the field deed row) and the "Well Upgrade" object in The Farm that hides the well (model,
//collider and water source) until it is owned.
//Running it again updates everything in place (same GUIDs, nothing added twice).
public static class WellBuilder
{
    private const string SpriteDir = "Assets/Game/Art/Sprites";
    private const string IconPath = SpriteDir + "/IconWell.png";
    private const string HoeIconPath = SpriteDir + "/IconHoe.png";
    private const string WellMeshPath = "Assets/Game/Art/Meshes/Well.asset";
    private const string WellMaterialPath = "Assets/Game/Art/Materials/LowPoly.mat";
    private const string RecipePath = "Assets/Game/Data/Workbench/Well.asset";
    private const string DeedRecipePath = "Assets/Game/Data/Workbench/FieldDeed.asset";
    private const string WorkbenchPrefabPath = "Assets/Game/Prefabs/Farm/Workbench.prefab";
    private const string ShopPrefabPath = "Assets/Game/Prefabs/Trader/TraderShopCanvas.prefab";
    private const string FarmScenePath = "Assets/Game/Scenes/The Farm.unity";
    private const string WoodPath = "Assets/Game/Data/Harvesting/Wood.asset";
    private const string StonePath = "Assets/Game/Data/Harvesting/Stone.asset";
    private const string RowName = "Row - Well";
    private const string UpgradeName = "Well Upgrade";
    private const int WellWood = 5, WellStone = 10;

    [MenuItem("Tools/Well/Build Everything")]
    public static void BuildAllMenu()
    {
        Debug.Log(BuildAll());
    }

    [MenuItem("Tools/Well/Verify")]
    public static void VerifyMenu()
    {
        string problems = Verify();
        Debug.Log(problems.Length == 0 ? "Well: verified" : "Well PROBLEMS: " + problems);
    }

    [MenuItem("Tools/Well/Build Icon")]
    public static void BuildIconMenu()
    {
        BuildIcon();
        Debug.Log("Well: icon rendered");
    }

    public static string BuildAll()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("Leave Play Mode first.");
        var log = new List<string>();
        Sprite icon = BuildIcon();
        log.Add("icon");
        CraftingRecipe recipe = BuildRecipe(icon);
        log.Add("recipe");
        AssetDatabase.SaveAssets();
        log.Add(AddToWorkbench(recipe));
        log.Add(WireShop(icon));
        AssetDatabase.SaveAssets();
        log.Add(InstallInFarm());
        string problems = Verify();
        log.Add(problems.Length == 0 ? "verified" : "PROBLEMS: " + problems);
        return "Well build: " + string.Join(" | ", log);
    }

    private static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
            throw new Exception("missing asset " + path);
        return asset;
    }

    // ================================================================== the icon

    //the farm's own well model, turned three-quarters toward the viewer, rendered like the other item icons
    //(ToolShopBuilder's camera, warm light, dark brown rim, size and import settings)
    private static Sprite BuildIcon()
    {
        byte[] header = File.ReadAllBytes(HoeIconPath);
        int size = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        var go = new GameObject("well icon") { hideFlags = HideFlags.HideAndDontSave };
        go.AddComponent<MeshFilter>().sharedMesh = Load<Mesh>(WellMeshPath);
        go.AddComponent<MeshRenderer>().sharedMaterial = Load<Material>(WellMaterialPath);
        go.transform.rotation = Quaternion.Euler(0f, 205f, 0f);
        Color[] px;
        int outSize;
        try
        {
            px = ToolShopBuilder.RenderModel(go, Quaternion.Euler(16f, 0f, 0f), size, 0.88f, out outSize);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
        px = ToolShopBuilder.WarmShade(px, outSize);
        px = ToolShopBuilder.AddOutline(px, outSize, outSize / 130f, new Color(0.22f, 0.13f, 0.07f, 1f));
        var tex = new Texture2D(outSize, outSize, TextureFormat.RGBA32, false, false);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(IconPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceUpdate);
        ToolShopBuilder.CopyImportSettings(HoeIconPath, IconPath);
        return Load<Sprite>(IconPath);
    }

    // ================================================================== the recipe

    private static CraftingRecipe BuildRecipe(Sprite icon)
    {
        var recipe = AssetDatabase.LoadAssetAtPath<CraftingRecipe>(RecipePath);
        if (recipe == null)
        {
            recipe = ScriptableObject.CreateInstance<CraftingRecipe>();
            AssetDatabase.CreateAsset(recipe, RecipePath);
        }
        recipe.displayName = "Well";
        recipe.description = SprinklerBuilder.WellDescription;//the sprinklers need the well
        recipe.icon = icon;
        //wood first, like the field deed, so the cost columns line up in the window
        recipe.ingredients = new List<CraftingRecipe.Ingredient>
        {
            new CraftingRecipe.Ingredient { resource = Load<ResourceData>(WoodPath), amount = WellWood },
            new CraftingRecipe.Ingredient { resource = Load<ResourceData>(StonePath), amount = WellStone },
        };
        recipe.result = CraftingRecipe.Result.Well;
        recipe.craftedMessage = "Well built! Fill your watering can by the cabin.";
        EditorUtility.SetDirty(recipe);
        return recipe;
    }

    //the bench lists the field deed first and the well second; recipes added by hand later stay after them
    private static string AddToWorkbench(CraftingRecipe well)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(WorkbenchPrefabPath);
        try
        {
            var so = new SerializedObject(root.GetComponent<Workbench>());
            SerializedProperty list = so.FindProperty("recipes");
            var current = new List<Object>();
            for (int i = 0; i < list.arraySize; i++)
                current.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
            var wanted = new List<Object> { Load<CraftingRecipe>(DeedRecipePath), well };
            foreach (Object r in current)
                if (r != null && !wanted.Contains(r))
                    wanted.Add(r);
            if (current.SequenceEqual(wanted))
                return "workbench: recipes checked";
            list.arraySize = wanted.Count;
            for (int i = 0; i < wanted.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = wanted[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, WorkbenchPrefabPath);
            return "workbench: well recipe listed second";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ================================================================== the trader's row

    //a copy of the field deed row, right after it (the Equipment tab picks it up from its kind)
    private static string WireShop(Sprite icon)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ShopPrefabPath);
        try
        {
            var log = new List<string>();
            StoreControl store = root.GetComponentInChildren<StoreControl>(true);
            Transform rows = root.transform.Find("Scroll View/Viewport/StoreRows");
            Transform deed = rows.Find("Row - Field Deed");
            Transform t = rows.Find(RowName);
            if (t == null)
            {
                t = Object.Instantiate(deed.gameObject, rows).transform;
                t.name = RowName;
                log.Add("row added");
            }
            t.SetSiblingIndex(deed.GetSiblingIndex() + 1);
            StoreItemRow row = t.GetComponent<StoreItemRow>();
            var so = new SerializedObject(row);
            so.FindProperty("kind").enumValueIndex = (int)StoreItemRow.RowKind.BuyWell;
            so.FindProperty("store").objectReferenceValue = store;
            so.ApplyModifiedPropertiesWithoutUndo();
            t.Find("Icon").GetComponent<Image>().sprite = icon;
            t.Find("Name").GetComponent<TMP_Text>().text = "Well";
            var action = (Button)so.FindProperty("actionButton").objectReferenceValue;
            action.gameObject.name = "Buy Well";
            TMP_Text actionLabel = action.GetComponentInChildren<TMP_Text>(true);
            actionLabel.gameObject.name = "Buy WellText";
            actionLabel.text = "Buy";
            //the button calls this row only, never the deed row it was copied from
            var ev = action.onClick;
            if (!(ev.GetPersistentEventCount() == 1 && ev.GetPersistentTarget(0) == row && ev.GetPersistentMethodName(0) == "Apply"))
            {
                while (ev.GetPersistentEventCount() > 0)
                    UnityEventTools.RemovePersistentListener(ev, 0);
                UnityEventTools.AddPersistentListener(ev, row.Apply);
                ev.SetPersistentListenerState(0, UnityEngine.Events.UnityEventCallState.RuntimeOnly);
            }
            var storeSo = new SerializedObject(store);
            SerializedProperty list = storeSo.FindProperty("rows");
            bool listed = false;
            for (int i = 0; i < list.arraySize; i++)
                listed |= list.GetArrayElementAtIndex(i).objectReferenceValue == row;
            if (!listed)
            {
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = row;
                storeSo.ApplyModifiedPropertiesWithoutUndo();
                log.Add("row in StoreControl.rows");
            }
            PrefabUtility.SaveAsPrefabAsset(root, ShopPrefabPath);
            return "shop: " + (log.Count > 0 ? string.Join(", ", log) : "row checked");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ================================================================== The Farm

    //the "Well Upgrade" object at the scene's root, wired to the well model (FarmScenery/Props/Well, with its collider)
    //and its water source (WaterSources/Well Water); The Farm is opened if needed and saved
    private static string InstallInFarm()
    {
        var scene = OpenFarm();
        GameObject well = FindPath(scene, "FarmScenery/Props/Well");
        GameObject water = FindPath(scene, "WaterSources/Well Water");
        if (well == null || water == null)
            return "farm: WELL PARTS NOT FOUND";
        GameObject upgrade = scene.GetRootGameObjects().FirstOrDefault(g => g.name == UpgradeName);
        string note = "farm: well upgrade checked";
        bool changed = false;
        if (upgrade == null)
        {
            upgrade = new GameObject(UpgradeName);
            SceneManager_Move(upgrade, scene);
            note = "farm: well upgrade added";
            changed = true;
        }
        WellUpgrade component = upgrade.GetComponent<WellUpgrade>();
        if (component == null)
        {
            component = upgrade.AddComponent<WellUpgrade>();
            changed = true;
        }
        var so = new SerializedObject(component);
        SerializedProperty parts = so.FindProperty("wellParts");
        bool same = parts.arraySize == 2 && parts.GetArrayElementAtIndex(0).objectReferenceValue == well
                    && parts.GetArrayElementAtIndex(1).objectReferenceValue == water;
        if (!same)
        {
            parts.arraySize = 2;
            parts.GetArrayElementAtIndex(0).objectReferenceValue = well;
            parts.GetArrayElementAtIndex(1).objectReferenceValue = water;
            so.ApplyModifiedPropertiesWithoutUndo();
            changed = true;
        }
        //objects made from code do not mark the scene dirty by themselves
        if (changed)
            EditorSceneManager.MarkSceneDirty(scene);
        if (scene.isDirty)
            EditorSceneManager.SaveScene(scene);
        return note;
    }

    internal static UnityEngine.SceneManagement.Scene OpenFarm()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(FarmScenePath);
        if (!scene.IsValid() || !scene.isLoaded)
            scene = EditorSceneManager.OpenScene(FarmScenePath, OpenSceneMode.Single);
        return scene;
    }

    private static void SceneManager_Move(GameObject go, UnityEngine.SceneManagement.Scene scene)
    {
        if (go.scene != scene)
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
    }

    internal static GameObject FindPath(UnityEngine.SceneManagement.Scene scene, string path)
    {
        string[] parts = path.Split(new[] { '/' }, 2);
        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == parts[0]);
        if (root == null)
            return null;
        if (parts.Length == 1)
            return root;
        Transform t = root.transform.Find(parts[1]);
        return t != null ? t.gameObject : null;
    }

    // ================================================================== a check of everything above

    public static string Verify()
    {
        var problems = new List<string>();
        void Need(bool ok, string what) { if (!ok) problems.Add(what); }
        Need(AssetDatabase.LoadAssetAtPath<Sprite>(IconPath) != null, "IconWell sprite");
        var recipe = AssetDatabase.LoadAssetAtPath<CraftingRecipe>(RecipePath);
        Need(recipe != null, "Well recipe");
        if (recipe != null)
        {
            Need(recipe.result == CraftingRecipe.Result.Well && recipe.icon != null, "recipe result and icon");
            Need(recipe.ingredients.Count == 2
                && recipe.ingredients.Any(i => i.resource == AssetDatabase.LoadAssetAtPath<ResourceData>(WoodPath) && i.amount == WellWood)
                && recipe.ingredients.Any(i => i.resource == AssetDatabase.LoadAssetAtPath<ResourceData>(StonePath) && i.amount == WellStone),
                "recipe costs 5 wood + 10 stone");
        }
        var bench = AssetDatabase.LoadAssetAtPath<GameObject>(WorkbenchPrefabPath)?.GetComponent<Workbench>();
        Need(bench != null && bench.Recipes.Length > 1 && bench.Recipes[1] == recipe, "the well is the workbench's second recipe");
        var shop = AssetDatabase.LoadAssetAtPath<GameObject>(ShopPrefabPath);
        StoreControl store = shop != null ? shop.GetComponentInChildren<StoreControl>(true) : null;
        StoreItemRow row = store != null ? store.Rows.FirstOrDefault(r => r != null && r.GetKind() == StoreItemRow.RowKind.BuyWell) : null;
        Need(row != null, "StoreControl.rows has a BuyWell row");
        if (row != null)
            Need(row.transform.Find("Icon").GetComponent<Image>().sprite == AssetDatabase.LoadAssetAtPath<Sprite>(IconPath), "the well row shows IconWell");
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(FarmScenePath);
        if (scene.IsValid() && scene.isLoaded)
        {
            GameObject upgrade = scene.GetRootGameObjects().FirstOrDefault(g => g.name == UpgradeName);
            Need(upgrade != null && upgrade.GetComponent<WellUpgrade>() != null, "The Farm has the Well Upgrade object");
        }
        return string.Join(", ", problems);
    }
}
