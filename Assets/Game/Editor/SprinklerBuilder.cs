using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

//the sprinklers: the small and the medium sprinkler as low-poly models (brass and copper; the medium one taller, on a
//wider green-painted base, with a two-arm head), their icons, bag items, SprinklerData and prefabs, the lock icon of the
//locked shop rows, the placement and spray sounds (synthesized here), the hologram and spray materials, the trader's
//two rows on the Equipment tab (copies of the worms row, after the well) and the "Sprinklers" object in The Farm
//(SprinklerField + SprinklerPlacer, wired to the player). It also gives the well's workbench recipe its new description.
//Running it again updates everything in place (same GUIDs, nothing added twice).
public static class SprinklerBuilder
{
    private const string ArtDir = "Assets/Game/Art/Sprinklers";
    private const string SpriteDir = "Assets/Game/Art/Sprites";
    private const string DataDir = "Assets/Game/Data/Sprinklers";
    private const string ItemDir = "Assets/Game/Data/Items/Farm";
    private const string PrefabDir = "Assets/Game/Prefabs/Farm";
    private const string AudioDir = "Assets/Game/Audio";
    private const string HoeIconPath = SpriteDir + "/IconHoe.png";
    private const string LockIconPath = SpriteDir + "/IconLock.png";
    private const string PlaceSoundPath = AudioDir + "/Sprinkler Place.wav";
    private const string SpraySoundPath = AudioDir + "/Sprinkler Spray.wav";
    private const string ShopPrefabPath = "Assets/Game/Prefabs/Trader/TraderShopCanvas.prefab";
    private const string WellRecipePath = "Assets/Game/Data/Workbench/Well.asset";
    private const string FieldName = "Sprinklers";
    public const string WellDescription = "Water at home; unlocks sprinklers";

    //one kind of sprinkler and everything made for it
    private class Kind
    {
        public string name;//"Small Sprinkler"
        public string file;//"Small"
        public string description;
        public int price;
        public int reach;
    }

    private static readonly Kind[] Kinds =
    {
        new Kind { name = "Small Sprinkler", file = "Small", description = "Waters the 4 plots around it", price = 50, reach = 1 },
        new Kind { name = "Medium Sprinkler", file = "Medium", description = "Waters 16 plots: a whole 4×4 field", price = 150, reach = 2 },
    };

    private static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

    [MenuItem("Tools/Sprinklers/Build Everything")]
    public static void BuildAllMenu()
    {
        Debug.Log(BuildAll());
    }

    [MenuItem("Tools/Sprinklers/Verify")]
    public static void VerifyMenu()
    {
        string problems = Verify();
        Debug.Log(problems.Length == 0 ? "Sprinklers: verified" : "Sprinklers PROBLEMS: " + problems);
    }

    [MenuItem("Tools/Sprinklers/Build Icons")]
    public static void BuildIconsMenu()
    {
        EnsureFolder(ArtDir);
        mats.Clear();
        foreach (Kind kind in Kinds)
            BuildIcon(kind);
        BuildLockIcon();
        AssetDatabase.SaveAssets();
        Debug.Log("Sprinklers: icons rendered");
    }

    public static string BuildAll()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("Leave Play Mode first.");
        var log = new List<string>();
        EnsureFolder(ArtDir);
        EnsureFolder(DataDir);
        mats.Clear();
        AudioClip place = BuildPlaceSound();
        AudioClip spray = BuildSpraySound();
        log.Add("sounds");
        Material spraySurface = BuildSprayMaterial();
        var data = new List<SprinklerData>();
        foreach (Kind kind in Kinds)
        {
            Sprite icon = BuildIcon(kind);
            InventoryItemData item = BuildItem(kind, icon, BuildHandleSound(kind));//every item has its own handling sound
            SprinklerData d = BuildData(kind, item);
            d.prefab = BuildPrefab(kind, spraySurface);
            EditorUtility.SetDirty(d);
            data.Add(d);
        }
        log.Add("2 kinds (icon, item, data, prefab)");
        Sprite lockIcon = BuildLockIcon();
        log.Add("lock icon");
        BuildHologramMaterials();
        log.Add("hologram");
        AssetDatabase.SaveAssets();
        log.Add(WireShop(data, lockIcon));
        log.Add(UpdateWellRecipe());
        AssetDatabase.SaveAssets();
        log.Add(InstallInFarm(data, place, spray));
        string problems = Verify();
        log.Add(problems.Length == 0 ? "verified" : "PROBLEMS: " + problems);
        return "Sprinkler build: " + string.Join(" | ", log);
    }

    private static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
            throw new Exception("missing asset " + path);
        return asset;
    }

    private static string IconPath(Kind kind) { return SpriteDir + "/IconSprinkler" + kind.file + ".png"; }
    private static string ItemPath(Kind kind) { return ItemDir + "/" + kind.name + ".asset"; }
    private static string DataPath(Kind kind) { return DataDir + "/" + kind.name + ".asset"; }
    private static string PrefabPath(Kind kind) { return PrefabDir + "/" + kind.name + ".prefab"; }
    private static string RowName(Kind kind) { return "Row - " + kind.name; }

    // ================================================================== materials and meshes

    private static Material M(string name, string hex, float smoothness = 0.2f, float metallic = 0f)
    {
        if (mats.TryGetValue(name, out Material cached))
            return cached;
        string path = ArtDir + "/Sprinkler" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        ColorUtility.TryParseHtmlString(hex, out Color color);
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        EditorUtility.SetDirty(mat);
        mats[name] = mat;
        return mat;
    }

    //the game's warm palette: brass and copper fittings, a dark wooden stake, the medium one's green paint
    private static Material Brass => M("Brass", "#C8963E", 0.45f, 0.45f);
    private static Material BrassDark => M("BrassDark", "#9A6E2C", 0.4f, 0.4f);
    private static Material Copper => M("Copper", "#B8703A", 0.45f, 0.45f);
    private static Material Stake => M("Stake", "#6A4630");
    private static Material Green => M("Green", "#4E8A3A", 0.3f);
    private static Material GreenDark => M("GreenDark", "#3A6A2C", 0.3f);
    private static Material Rubber => M("Rubber", "#2E2A28", 0.15f);
    private static Material Iron => M("Iron", "#3A3A3C", 0.45f, 0.5f);
    private static Material LockGold => M("LockGold", "#D4A640", 0.5f, 0.5f);

    //transparent unlit, configured like the game's particle materials (the fishing ghost's)
    private static Material Transparent(string name, Texture2D tex, Color tint)
    {
        string path = ArtDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    //a small texture written as a PNG next to the materials (same bytes every run)
    private static Texture2D SaveTexture(string name, int size, Func<float, float, Color> pixel)
    {
        string path = ArtDir + "/" + name + ".png";
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, pixel((x + 0.5f) / size, (y + 0.5f) / size));
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer.alphaIsTransparency != true || importer.wrapMode != TextureWrapMode.Clamp || importer.mipmapEnabled)
        {
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
        return Load<Texture2D>(path);
    }

    //a soft round droplet for the spray
    private static Material BuildSprayMaterial()
    {
        Texture2D dot = SaveTexture("SprinklerDroplet", 32, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
            return new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d) * 1.4f);
        });
        return Transparent("SprinklerSpray", dot, new Color(0.72f, 0.88f, 1f, 0.85f));
    }

    //the see-through sprinkler (tinted green or red by the placer) and its footprint: a square with a bright rim
    private static void BuildHologramMaterials()
    {
        Texture2D white = SaveTexture("SprinklerHologram", 4, (u, v) => Color.white);
        Transparent("SprinklerHologram", white, new Color(0.35f, 1f, 0.45f, 0.55f));
        Texture2D rim = SaveTexture("SprinklerFootprint", 64, (u, v) =>
        {
            float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
            return new Color(1f, 1f, 1f, edge < 0.035f ? 1f : 0.35f);
        });
        Transparent("SprinklerFootprint", rim, Color.white);
        FootprintMesh();
    }

    private static Mesh SavedMesh(string name)
    {
        string path = ArtDir + "/" + name + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null)
        {
            mesh = new Mesh { name = name };
            AssetDatabase.CreateAsset(mesh, path);
        }
        return mesh;
    }

    //a flat square one unit across in x/z, facing up
    private static Mesh FootprintMesh()
    {
        Mesh mesh = SavedMesh("SprinklerFootprint");
        mesh.Clear();
        mesh.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    //an eight-sided prism one unit across and one unit high, centred, flat shaded
    private static Mesh Cylinder8()
    {
        Mesh mesh = SavedMesh("SprinklerCylinder8");
        const int n = 8;
        var v = new List<Vector3>();
        var tris = new List<int>();
        void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        }
        for (int k = 0; k < n; k++)
        {
            float a0 = (k + 0.5f) * Mathf.PI * 2f / n, a1 = (k + 1.5f) * Mathf.PI * 2f / n;
            var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
            var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);
            Vector3 up = Vector3.up * 0.5f, down = Vector3.down * 0.5f;
            Tri(p0 + down, p0 + up, p1 + up);
            Tri(p0 + down, p1 + up, p1 + down);
            Tri(up, p1 + up, p0 + up);
            Tri(down, p0 + down, p1 + down);
        }
        mesh.Clear();
        mesh.SetVertices(v);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }

    private static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    private static GameObject Part(Transform parent, string name, Mesh mesh, Vector3 pos, Vector3 size, Material mat, Quaternion? rot = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    private static Transform Group(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    // ================================================================== the models

    //the farm plots' tops are at 0.05 m and the gap between them is 0.1 m wide: the stake stands in the gap, a wider
    //base sits on the plots' corners. The head turns (its own child), so the placed sprinkler can spin it.
    private static void BuildModel(Kind kind, Transform model)
    {
        Mesh cyl = Cylinder8();
        if (kind.reach <= 1)
        {
            // ---- small: a wooden stake, a short brass riser and one copper nozzle arm on a turning head
            Box(model, "Stake", new Vector3(0f, 0.05f, 0f), new Vector3(0.06f, 0.1f, 0.06f), Stake);
            Box(model, "Stake Cap", new Vector3(0f, 0.105f, 0f), new Vector3(0.065f, 0.012f, 0.065f), Stake);
            Part(model, "Clamp", cyl, new Vector3(0f, 0.12f, 0f), new Vector3(0.055f, 0.03f, 0.055f), Iron);
            Part(model, "Riser", cyl, new Vector3(0f, 0.2f, 0f), new Vector3(0.028f, 0.16f, 0.028f), Brass);
            Part(model, "Collar", cyl, new Vector3(0f, 0.275f, 0f), new Vector3(0.045f, 0.02f, 0.045f), BrassDark);
            Transform head = Group(model, "Head");
            head.localPosition = new Vector3(0f, 0.29f, 0f);
            Part(head, "Hub", cyl, new Vector3(0f, 0.022f, 0f), new Vector3(0.06f, 0.044f, 0.06f), Copper);
            Part(head, "Cap", cyl, new Vector3(0f, 0.05f, 0f), new Vector3(0.036f, 0.014f, 0.036f), Brass);
            Box(head, "Arm", new Vector3(0.05f, 0.03f, 0f), new Vector3(0.07f, 0.018f, 0.018f), Copper, Quaternion.Euler(0f, 0f, 18f));
            Box(head, "Nozzle", new Vector3(0.088f, 0.044f, 0f), new Vector3(0.022f, 0.024f, 0.024f), Rubber, Quaternion.Euler(0f, 0f, 18f));
            Box(head, "Deflector", new Vector3(-0.035f, 0.035f, 0f), new Vector3(0.012f, 0.03f, 0.03f), BrassDark);
        }
        else
        {
            // ---- medium: a wider green base on the plots' corners, a taller riser with a green band and a two-arm head
            Part(model, "Spike", cyl, new Vector3(0f, 0.03f, 0f), new Vector3(0.04f, 0.06f, 0.04f), Iron);
            Part(model, "Base", cyl, new Vector3(0f, 0.075f, 0f), new Vector3(0.24f, 0.03f, 0.24f), Green);
            Part(model, "Base Rim", cyl, new Vector3(0f, 0.093f, 0f), new Vector3(0.2f, 0.01f, 0.2f), GreenDark);
            for (int i = 0; i < 4; i++)
                Box(model, "Base Bolt", Quaternion.Euler(0f, 45f + i * 90f, 0f) * new Vector3(0.085f, 0.095f, 0f), new Vector3(0.022f, 0.012f, 0.022f), Brass);
            Part(model, "Riser Foot", cyl, new Vector3(0f, 0.115f, 0f), new Vector3(0.07f, 0.035f, 0.07f), BrassDark);
            Part(model, "Riser", cyl, new Vector3(0f, 0.27f, 0f), new Vector3(0.036f, 0.29f, 0.036f), Brass);
            Part(model, "Band", cyl, new Vector3(0f, 0.25f, 0f), new Vector3(0.046f, 0.04f, 0.046f), Green);
            Part(model, "Collar", cyl, new Vector3(0f, 0.42f, 0f), new Vector3(0.06f, 0.025f, 0.06f), BrassDark);
            Transform head = Group(model, "Head");
            head.localPosition = new Vector3(0f, 0.435f, 0f);
            Part(head, "Hub", cyl, new Vector3(0f, 0.03f, 0f), new Vector3(0.08f, 0.06f, 0.08f), Green);
            Part(head, "Cap", cyl, new Vector3(0f, 0.068f, 0f), new Vector3(0.05f, 0.018f, 0.05f), Brass);
            foreach (int s in new[] { -1, 1 })
            {
                Box(head, "Arm", new Vector3(s * 0.09f, 0.035f, 0f), new Vector3(0.12f, 0.02f, 0.02f), Brass, Quaternion.Euler(0f, 0f, s * 10f));
                Box(head, "Elbow", new Vector3(s * 0.152f, 0.046f, 0f), new Vector3(0.026f, 0.026f, 0.026f), BrassDark);
                Box(head, "Nozzle", new Vector3(s * 0.158f, 0.05f, s * 0.018f), new Vector3(0.02f, 0.02f, 0.04f), Rubber, Quaternion.Euler(-15f, s * 20f, 0f));
            }
        }
    }

    // ================================================================== icons

    private static int IconSize()
    {
        byte[] header = File.ReadAllBytes(HoeIconPath);
        return (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
    }

    //rendered like the other item icons (ToolShopBuilder's camera, warm light, dark brown rim, size and import)
    private static Sprite RenderIcon(GameObject go, string path, Quaternion view, float fill)
    {
        int size = IconSize();
        Color[] px;
        int outSize;
        try
        {
            px = ToolShopBuilder.RenderModel(go, view, size, fill, out outSize);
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
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        ToolShopBuilder.CopyImportSettings(HoeIconPath, path);
        return Load<Sprite>(path);
    }

    private static Sprite BuildIcon(Kind kind)
    {
        var go = new GameObject("sprinkler icon") { hideFlags = HideFlags.HideAndDontSave };
        BuildModel(kind, go.transform);
        go.transform.rotation = Quaternion.Euler(0f, 25f, 0f);
        return RenderIcon(go, IconPath(kind), Quaternion.Euler(18f, 0f, 0f), 0.86f);
    }

    //a chunky padlock: a gold body with a keyhole and an iron shackle (an arch of short boxes)
    private static Sprite BuildLockIcon()
    {
        var go = new GameObject("lock icon") { hideFlags = HideFlags.HideAndDontSave };
        Transform t = go.transform;
        Mesh cyl = Cylinder8();
        Box(t, "Body", new Vector3(0f, 0f, 0f), new Vector3(0.8f, 0.62f, 0.32f), LockGold);
        Box(t, "Body Band", new Vector3(0f, 0.26f, 0f), new Vector3(0.84f, 0.08f, 0.34f), BrassDark);
        Part(t, "Keyhole", cyl, new Vector3(0f, 0.04f, -0.165f), new Vector3(0.14f, 0.02f, 0.14f), Rubber, Quaternion.Euler(90f, 0f, 0f));
        Box(t, "Keyhole Slot", new Vector3(0f, -0.07f, -0.165f), new Vector3(0.06f, 0.16f, 0.02f), Rubber);
        const int segments = 9;
        const float radius = 0.27f;
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.PI * i / segments;
            Vector3 p = new Vector3(Mathf.Cos(a) * radius, 0.31f + 0.14f + Mathf.Sin(a) * radius, 0f);
            Box(t, "Shackle", p, new Vector3(0.11f, 0.11f, 0.11f), Iron, Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg));
        }
        foreach (int s in new[] { -1, 1 })
            Box(t, "Shackle Leg", new Vector3(s * radius, 0.38f, 0f), new Vector3(0.11f, 0.16f, 0.11f), Iron);
        go.transform.rotation = Quaternion.Euler(0f, -15f, 0f);
        return RenderIcon(go, LockIconPath, Quaternion.Euler(10f, 0f, 0f), 0.88f);
    }

    // ================================================================== items, data, prefabs

    private static InventoryItemData BuildItem(Kind kind, Sprite icon, AudioClip sound)
    {
        string path = ItemPath(kind);
        var item = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<InventoryItemData>();
            AssetDatabase.CreateAsset(item, path);
        }
        item.itemName = kind.name;
        item.buyPrice = kind.price;
        item.sellPrice = 0;
        item.itemType = ItemType.tool;
        item.interactionType = InteractionType.usetool;
        item.handlingSound = sound;
        item.itemSprite = icon;
        item.stackable = true;
        item.maxStack = 0;
        EditorUtility.SetDirty(item);
        return item;
    }

    private static SprinklerData BuildData(Kind kind, InventoryItemData item)
    {
        string path = DataPath(kind);
        var data = AssetDatabase.LoadAssetAtPath<SprinklerData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<SprinklerData>();
            AssetDatabase.CreateAsset(data, path);
        }
        data.displayName = kind.name;
        data.description = kind.description;
        data.item = item;
        data.price = kind.price;
        data.reach = kind.reach;
        EditorUtility.SetDirty(data);
        return data;
    }

    //made once with its root (PlacedSprinkler, a small trigger); later runs rebuild the "Model" and "Spray" children
    private static GameObject BuildPrefab(Kind kind, Material spraySurface)
    {
        string path = PrefabPath(kind);
        bool existed = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = existed ? PrefabUtility.LoadPrefabContents(path) : new GameObject(kind.name);
        try
        {
            foreach (string child in new[] { "Model", "Spray" })
            {
                Transform old = root.transform.Find(child);
                if (old != null)
                    Object.DestroyImmediate(old.gameObject);
            }
            Transform model = Group(root.transform, "Model");
            BuildModel(kind, model);
            Transform head = model.Find("Head");
            foreach (MeshRenderer r in model.GetComponentsInChildren<MeshRenderer>(true))
                r.shadowCastingMode = ShadowCastingMode.On;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);//the head turns

            //no solid collider: it stands in the gap between the plots and never blocks the farmer
            CapsuleCollider capsule = root.GetComponent<CapsuleCollider>();
            if (capsule == null)
                capsule = root.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.radius = kind.reach <= 1 ? 0.06f : 0.12f;
            capsule.height = kind.reach <= 1 ? 0.36f : 0.52f;
            capsule.center = new Vector3(0f, capsule.height / 2f, 0f);

            ParticleSystem spray = BuildSpray(root.transform, head.localPosition + Vector3.up * 0.05f, kind.reach, spraySurface);

            PlacedSprinkler placed = root.GetComponent<PlacedSprinkler>();
            if (placed == null)
                placed = root.AddComponent<PlacedSprinkler>();
            var so = new SerializedObject(placed);
            so.FindProperty("head").objectReferenceValue = head;
            so.FindProperty("spray").objectReferenceValue = spray;
            so.FindProperty("sprayParticles").intValue = kind.reach <= 1 ? 40 : 90;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            if (existed)
                PrefabUtility.UnloadPrefabContents(root);
            else
                Object.DestroyImmediate(root);
        }
        return Load<GameObject>(path);
    }

    //droplets thrown up and out in a ring, falling over the plots the sprinkler waters; emitted in bursts by the
    //PlacedSprinkler (no emission of its own)
    private static ParticleSystem BuildSpray(Transform parent, Vector3 at, int reach, Material surface)
    {
        var go = new GameObject("Spray");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);//the cone opens upward
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, reach <= 1 ? 0.8f : 1.05f);
        main.startSpeed = reach <= 1 ? new ParticleSystem.MinMaxCurve(1.8f, 2.6f) : new ParticleSystem.MinMaxCurve(3.2f, 4.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.07f);
        main.startColor = new Color(0.78f, 0.9f, 1f, 0.85f);
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = reach <= 1 ? 50f : 55f;
        shape.radius = 0.02f;
        ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = surface;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }

    // ================================================================== sounds

    private static void WriteWav(string path, float[] samples, int rate)
    {
        float peak = Mathf.Max(1e-4f, samples.Max(Mathf.Abs));
        int fade = rate / 50;
        for (int i = 0; i < fade && i < samples.Length; i++)
            samples[samples.Length - 1 - i] *= i / (float)fade;
        using (var stream = new FileStream(path, FileMode.Create))
        using (var w = new BinaryWriter(stream))
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + samples.Length * 2);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(samples.Length * 2);
            foreach (float v in samples)
                w.Write((short)Mathf.RoundToInt(Mathf.Clamp(v / peak * 0.8f, -1f, 1f) * 32767f));
        }
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
    }

    //the sprinkler pushed into the ground: a soft earthy thud and a short brass click (fixed seed: the same file every run)
    private static AudioClip BuildPlaceSound()
    {
        const int rate = 44100;
        int count = (int)(rate * 0.45f);
        var s = new float[count];
        var random = new System.Random(6107);
        float low = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate;
            float noise = (float)random.NextDouble() * 2f - 1f;
            low += (noise - low) * 0.08f;
            float thud = Mathf.Sin(2f * Mathf.PI * (95f - 40f * t) * t) * Mathf.Exp(-22f * t) * 0.9f + low * Mathf.Exp(-30f * t) * 2.2f;
            float ct = t - 0.07f;
            float click = ct < 0f ? 0f : (Mathf.Sin(2f * Mathf.PI * 2350f * ct) * 0.6f + Mathf.Sin(2f * Mathf.PI * 3720f * ct) * 0.35f) * Mathf.Exp(-60f * ct);
            s[i] = thud + click * 0.55f;
        }
        WriteWav(PlaceSoundPath, s, rate);
        return Load<AudioClip>(PlaceSoundPath);
    }

    //a short spray: a hiss of filtered noise with the ticking of a turning head, swelling up and fading out
    private static AudioClip BuildSpraySound()
    {
        const int rate = 44100;
        float length = 1.3f;
        int count = (int)(rate * length);
        var s = new float[count];
        var random = new System.Random(9241);
        float lp = 0f, lp2 = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate;
            float noise = (float)random.NextDouble() * 2f - 1f;
            lp += (noise - lp) * 0.55f;
            lp2 += (lp - lp2) * 0.3f;
            float hiss = lp - lp2;//a band of the noise, no rumble and no fizz
            float envelope = Mathf.Clamp01(t / 0.08f) * Mathf.Clamp01((length - t) / 0.5f);
            float tickPhase = (t * 9f) % 1f;
            float tick = Mathf.Exp(-tickPhase * 40f) * Mathf.Sin(2f * Mathf.PI * 1800f * t) * 0.25f;
            float flutter = 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 9f * t);
            s[i] = envelope * (hiss * 1.6f * flutter + tick);
        }
        WriteWav(SpraySoundPath, s, rate);
        return Load<AudioClip>(SpraySoundPath);
    }

    private static string HandleSoundPath(Kind kind)
    {
        return AudioDir + "/" + kind.name + " Handle.wav";
    }

    //picking a sprinkler up in the hotbar: two brass clinks and a little water sloshing in the riser; the medium one is
    //lower and heavier (fixed seed: the same file every run)
    private static AudioClip BuildHandleSound(Kind kind)
    {
        const int rate = 44100;
        bool small = kind.reach <= 1;
        float pitch = small ? 1f : 0.72f;
        float length = 0.42f;
        int count = (int)(rate * length);
        var s = new float[count];
        var random = new System.Random(small ? 3301 : 3307);
        float lp = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate;
            float clink = 0f;
            foreach (float start in new[] { 0f, 0.11f })
            {
                float ct = t - start;
                if (ct >= 0f)
                    clink += (Mathf.Sin(2f * Mathf.PI * 1650f * pitch * ct) * 0.6f + Mathf.Sin(2f * Mathf.PI * 2780f * pitch * ct) * 0.4f
                        + Mathf.Sin(2f * Mathf.PI * 4410f * pitch * ct) * 0.2f) * Mathf.Exp(-38f * ct) * (start > 0f ? 0.7f : 1f);
            }
            float noise = (float)random.NextDouble() * 2f - 1f;
            lp += (noise - lp) * 0.12f;
            float slosh = lp * Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - 0.05f) / 0.3f)) * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 11f * t));
            s[i] = clink * 0.7f + slosh * 0.9f;
        }
        string path = HandleSoundPath(kind);
        WriteWav(path, s, rate);
        return Load<AudioClip>(path);
    }

    // ================================================================== the trader's rows

    //copies of the worms row (buy by quantity), right after the well on the Equipment tab
    private static string WireShop(List<SprinklerData> data, Sprite lockSprite)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ShopPrefabPath);
        try
        {
            var log = new List<string>();
            StoreControl store = root.GetComponentInChildren<StoreControl>(true);
            Transform rows = root.transform.Find("Scroll View/Viewport/StoreRows");
            Transform worms = rows.Find("Row - Worms");
            Transform after = rows.Find("Row - Well");
            for (int k = 0; k < Kinds.Length; k++)
            {
                Kind kind = Kinds[k];
                Transform t = rows.Find(RowName(kind));
                if (t == null)
                {
                    t = Object.Instantiate(worms.gameObject, rows).transform;
                    t.name = RowName(kind);
                    log.Add(kind.name + " row added");
                }
                t.SetSiblingIndex(after.GetSiblingIndex() + 1);
                after = t;
                StoreItemRow row = t.GetComponent<StoreItemRow>();
                Image icon = t.Find("Icon").GetComponent<Image>();
                icon.sprite = data[k].item.itemSprite;
                t.Find("Name").GetComponent<TMP_Text>().text = kind.name;

                //the lock: a small padlock over the icon's bottom right, kept bright while the row fades
                Transform lockT = icon.transform.Find("Lock");
                if (lockT == null)
                {
                    lockT = new GameObject("Lock", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup)).transform;
                    lockT.SetParent(icon.transform, false);
                }
                var lockRect = (RectTransform)lockT;
                lockRect.anchorMin = lockRect.anchorMax = new Vector2(1f, 0f);
                lockRect.pivot = new Vector2(0.5f, 0.5f);
                lockRect.anchoredPosition = new Vector2(-4f, 6f);
                lockRect.sizeDelta = new Vector2(26f, 26f);
                Image lockImage = lockT.GetComponent<Image>();
                lockImage.sprite = lockSprite;
                lockImage.preserveAspect = true;
                lockImage.raycastTarget = false;
                lockT.GetComponent<CanvasGroup>().ignoreParentGroups = true;
                lockT.GetComponent<CanvasGroup>().blocksRaycasts = false;
                lockT.gameObject.SetActive(true);

                CanvasGroup group = t.GetComponent<CanvasGroup>();
                if (group == null)
                    group = t.gameObject.AddComponent<CanvasGroup>();

                var so = new SerializedObject(row);
                so.FindProperty("kind").enumValueIndex = (int)StoreItemRow.RowKind.BuySprinkler;
                so.FindProperty("store").objectReferenceValue = store;
                so.FindProperty("bait").objectReferenceValue = null;
                so.FindProperty("sprinkler").objectReferenceValue = data[k];
                so.FindProperty("lockIcon").objectReferenceValue = lockT.gameObject;
                so.FindProperty("rowGroup").objectReferenceValue = group;
                so.ApplyModifiedPropertiesWithoutUndo();

                var action = (Button)so.FindProperty("actionButton").objectReferenceValue;
                action.gameObject.name = "Buy " + kind.name;
                TMP_Text actionLabel = action.GetComponentInChildren<TMP_Text>(true);
                actionLabel.gameObject.name = "Buy " + kind.name + "Text";
                actionLabel.text = "Buy";
                //every button calls this row only, never the worms row it was copied from
                Rewire(action, row, row.Apply);
                Rewire((Button)so.FindProperty("minusButton").objectReferenceValue, row, row.DecreaseQuantity);
                Rewire((Button)so.FindProperty("plusButton").objectReferenceValue, row, row.IncreaseQuantity);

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
                    log.Add(kind.name + " row in StoreControl.rows");
                }
            }
            PrefabUtility.SaveAsPrefabAsset(root, ShopPrefabPath);
            return "shop: " + (log.Count > 0 ? string.Join(", ", log) : "rows checked");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void Rewire(Button button, StoreItemRow row, UnityEngine.Events.UnityAction call)
    {
        if (button == null)
            return;
        var ev = button.onClick;
        string method = call.Method.Name;
        if (ev.GetPersistentEventCount() == 1 && ev.GetPersistentTarget(0) == row && ev.GetPersistentMethodName(0) == method)
            return;
        while (ev.GetPersistentEventCount() > 0)
            UnityEventTools.RemovePersistentListener(ev, 0);
        UnityEventTools.AddPersistentListener(ev, call);
        ev.SetPersistentListenerState(0, UnityEngine.Events.UnityEventCallState.RuntimeOnly);
    }

    //the workbench's well recipe tells that it unlocks sprinklers (the trader's well row says the same in code)
    private static string UpdateWellRecipe()
    {
        var recipe = AssetDatabase.LoadAssetAtPath<CraftingRecipe>(WellRecipePath);
        if (recipe == null)
            return "WELL RECIPE MISSING";
        if (recipe.description == WellDescription)
            return "well recipe checked";
        recipe.description = WellDescription;
        EditorUtility.SetDirty(recipe);
        return "well recipe mentions sprinklers";
    }

    // ================================================================== The Farm

    //the "Sprinklers" object at the scene's root: SprinklerField + SprinklerPlacer wired to the tiles, the day and the
    //player, the hologram's footprint as a child; The Farm is opened if needed and saved
    private static string InstallInFarm(List<SprinklerData> data, AudioClip place, AudioClip spray)
    {
        var scene = WellBuilder.OpenFarm();
        GameObject player = WellBuilder.FindPath(scene, "Player");
        GameObject tiles = WellBuilder.FindPath(scene, "Farm Tile Manager");
        GameObject day = WellBuilder.FindPath(scene, "DayNightController");
        if (player == null || tiles == null || day == null)
            return "farm: PLAYER, TILES OR DAY NOT FOUND";
        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == FieldName);
        string note = "farm: sprinklers checked";
        if (root == null)
        {
            root = new GameObject(FieldName);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            note = "farm: sprinklers added";
        }
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        AudioSource audio = Comp<AudioSource>(root);
        audio.playOnAwake = false;
        audio.spatialBlend = 0f;
        audio.volume = 0.7f;
        SprinklerField field = Comp<SprinklerField>(root);
        SprinklerPlacer placer = Comp<SprinklerPlacer>(root);

        Transform footprint = root.transform.Find("Footprint");
        if (footprint == null)
        {
            footprint = new GameObject("Footprint").transform;
            footprint.SetParent(root.transform, false);
        }
        MeshFilter mf = Comp<MeshFilter>(footprint);
        mf.sharedMesh = Load<Mesh>(ArtDir + "/SprinklerFootprint.asset");
        MeshRenderer mr = Comp<MeshRenderer>(footprint);
        mr.sharedMaterial = Load<Material>(ArtDir + "/SprinklerFootprint.mat");
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        footprint.gameObject.SetActive(false);

        var fso = new SerializedObject(field);
        fso.FindProperty("tileManager").objectReferenceValue = tiles.GetComponent<FarmTIleManager>();
        fso.FindProperty("dayNight").objectReferenceValue = day.GetComponent<DayNightControl>();
        SerializedProperty kinds = fso.FindProperty("kinds");
        kinds.arraySize = data.Count;
        for (int i = 0; i < data.Count; i++)
            kinds.GetArrayElementAtIndex(i).objectReferenceValue = data[i];
        fso.FindProperty("sprayAudio").objectReferenceValue = audio;
        fso.FindProperty("spraySound").objectReferenceValue = spray;
        fso.ApplyModifiedPropertiesWithoutUndo();

        var pso = new SerializedObject(placer);
        pso.FindProperty("field").objectReferenceValue = field;
        pso.FindProperty("hotbar").objectReferenceValue = player.GetComponent<Hotbar>();
        pso.FindProperty("playerStateControl").objectReferenceValue = player.GetComponent<PlayerStateControl>();
        pso.FindProperty("playerMove").objectReferenceValue = player.GetComponent<PlayerMove>();
        pso.FindProperty("hologramMaterial").objectReferenceValue = Load<Material>(ArtDir + "/SprinklerHologram.mat");
        pso.FindProperty("footprint").objectReferenceValue = footprint;
        pso.FindProperty("footprintRenderer").objectReferenceValue = mr;
        pso.FindProperty("placeAudio").objectReferenceValue = audio;
        pso.FindProperty("placeSound").objectReferenceValue = place;
        pso.ApplyModifiedPropertiesWithoutUndo();
        AddControlsLine(scene);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return note;
    }

    public const string PickupKeys = "X";
    public const string PickupAction = "pick up a sprinkler";

    //the L controls window of The Farm lists X for picking a sprinkler up (after the F fast-forward line;
    //an older "F (tap)" line from an earlier build is renamed)
    private static void AddControlsLine(UnityEngine.SceneManagement.Scene scene)
    {
        foreach (GameObject top in scene.GetRootGameObjects())
            foreach (ControlsPanel panel in top.GetComponentsInChildren<ControlsPanel>(true))
            {
                var so = new SerializedObject(panel);
                SerializedProperty list = so.FindProperty("controls");
                int after = list.arraySize - 1;
                bool present = false;
                for (int i = 0; i < list.arraySize; i++)
                {
                    string keys = list.GetArrayElementAtIndex(i).FindPropertyRelative("keys").stringValue;
                    if (keys == "F (tap)")
                        list.GetArrayElementAtIndex(i).FindPropertyRelative("keys").stringValue = keys = PickupKeys;
                    if (keys == PickupKeys)
                        present = true;
                    if (keys.StartsWith("F") && keys != PickupKeys)
                        after = i;
                }
                if (present)
                {
                    so.ApplyModifiedPropertiesWithoutUndo();
                    continue;
                }
                list.InsertArrayElementAtIndex(after);
                SerializedProperty line = list.GetArrayElementAtIndex(after + 1);
                line.FindPropertyRelative("keys").stringValue = PickupKeys;
                line.FindPropertyRelative("action").stringValue = PickupAction;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
    }

    // ================================================================== a check of everything above

    public static string Verify()
    {
        var problems = new List<string>();
        void Need(bool ok, string what) { if (!ok) problems.Add(what); }
        Need(AssetDatabase.LoadAssetAtPath<Sprite>(LockIconPath) != null, "IconLock sprite");
        foreach (Kind kind in Kinds)
            Need(AssetDatabase.LoadAssetAtPath<AudioClip>(HandleSoundPath(kind)) != null, kind.name + " handling sound");
        Need(AssetDatabase.LoadAssetAtPath<AudioClip>(PlaceSoundPath) != null && AssetDatabase.LoadAssetAtPath<AudioClip>(SpraySoundPath) != null, "sounds");
        Need(AssetDatabase.LoadAssetAtPath<Material>(ArtDir + "/SprinklerHologram.mat") != null, "hologram material");
        var names = new HashSet<string>();
        foreach (Kind kind in Kinds)
        {
            var data = AssetDatabase.LoadAssetAtPath<SprinklerData>(DataPath(kind));
            Need(data != null, kind.name + " data");
            if (data == null)
                continue;
            Need(data.price == kind.price && data.reach == kind.reach, kind.name + " price and reach");
            Need(data.item != null && data.item.itemName == kind.name && data.item.itemSprite != null
                && data.item.itemSprite == AssetDatabase.LoadAssetAtPath<Sprite>(IconPath(kind)), kind.name + " item and icon");
            Need(data.prefab != null && data.prefab.GetComponent<PlacedSprinkler>() != null && data.prefab.transform.Find("Model/Head") != null
                && data.prefab.GetComponentInChildren<ParticleSystem>(true) != null, kind.name + " prefab");
            if (data.prefab != null)
                Need(data.prefab.GetComponentsInChildren<Collider>(true).All(c => c.isTrigger), kind.name + " prefab has no solid collider");
            if (data.item != null)
                Need(names.Add(data.item.itemName), "unique item names");
        }
        var shop = AssetDatabase.LoadAssetAtPath<GameObject>(ShopPrefabPath);
        StoreControl store = shop != null ? shop.GetComponentInChildren<StoreControl>(true) : null;
        foreach (Kind kind in Kinds)
        {
            StoreItemRow row = store != null ? store.Rows.FirstOrDefault(r => r != null && r.name == RowName(kind)) : null;
            Need(row != null && row.GetKind() == StoreItemRow.RowKind.BuySprinkler && row.GetSprinkler() != null, kind.name + " shop row");
            if (row != null)
                Need(row.transform.Find("Icon/Lock") != null, kind.name + " row lock");
        }
        var recipe = AssetDatabase.LoadAssetAtPath<CraftingRecipe>(WellRecipePath);
        Need(recipe != null && recipe.description.Contains("sprinklers"), "the well recipe mentions sprinklers");
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath("Assets/Game/Scenes/The Farm.unity");
        if (scene.IsValid() && scene.isLoaded)
        {
            GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == FieldName);
            Need(root != null && root.GetComponent<SprinklerField>() != null && root.GetComponent<SprinklerPlacer>() != null, "The Farm has the Sprinklers object");
            if (root != null && root.GetComponent<SprinklerField>() != null)
                Need(root.GetComponent<SprinklerField>().Kinds != null && root.GetComponent<SprinklerField>().Kinds.Length == Kinds.Length, "field lists both kinds");
        }
        return string.Join(", ", problems);
    }

    private static T Comp<T>(GameObject go) where T : Component
    {
        T found = go.GetComponent<T>();
        return found != null ? found : go.AddComponent<T>();
    }

    private static T Comp<T>(Component on) where T : Component
    {
        return Comp<T>(on.gameObject);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
