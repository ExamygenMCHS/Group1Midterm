using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

//the trees, rocks and bushes of The Farm made harvestable: the wood log and stone meshes (low-poly, coloured through
//LowPoly.mat's palette like the tools), their item icons (rendered from the meshes like the pickaxe and axe icons), the
//Wood and Stone bag items and resources, the shared HarvestableSettings, a Harvestable on every tree, bush and rock
//(sorted small / medium / large by its size), the bag's resource list and the trader's "Sell Wood" / "Sell Stone" rows.
//Running it again updates everything in place (same GUIDs, nothing added twice).
public static class HarvestingBuilder
{
    private const string MeshDir = "Assets/Game/Art/Meshes";
    private const string SpriteDir = "Assets/Game/Art/Sprites";
    private const string ItemDir = "Assets/Game/Data/Items/Farm";
    private const string DataDir = "Assets/Game/Data/Harvesting";
    private const string PlantDir = "Assets/Game/Data/Plants";
    private const string SettingsPath = DataDir + "/HarvestableSettings.asset";
    private const string LowPolyMatPath = "Assets/Game/Art/Materials/LowPoly.mat";
    private const string HoeIconPath = SpriteDir + "/IconHoe.png";
    private const string BagPrefabPath = "Assets/Game/Prefabs/Inventory/Bag.prefab";
    private const string ShopPrefabPath = "Assets/Game/Prefabs/Trader/TraderShopCanvas.prefab";
    private const string FarmScenePath = "Assets/Game/Scenes/The Farm.unity";

    //one raw material: its mesh Resource<name>, icon Icon<name>, bag item <name> and ResourceData <name>
    private class Resource
    {
        public string name;
        public int sellPrice;
        public Func<Mesh> mesh;
        public Quaternion iconRotation;//how the model lies in the icon
        public Vector3 iconScale;
        public float knockHz, knockDecay, knockNoise;//its handling sound: two knocks, wood low and dull, stone high and clacky
    }

    private static readonly Resource Wood = new Resource
    {
        name = "Wood", sellPrice = 2, mesh = LogMesh, knockHz = 190f, knockDecay = 22f, knockNoise = 0.35f,
        iconRotation = Quaternion.Euler(0f, 0f, 38f) * Quaternion.Euler(0f, 40f, 0f), iconScale = Vector3.one,
    };
    private static readonly Resource Stone = new Resource
    {
        name = "Stone", sellPrice = 3, mesh = StoneMesh, knockHz = 820f, knockDecay = 38f, knockNoise = 0.6f,
        iconRotation = Quaternion.Euler(-22f, 24f, 0f), iconScale = Vector3.one,
    };
    private static readonly Resource[] Resources = { Wood, Stone };

    //the size classes: score = max(footprint x, z) x height of the object's renderers; below the first number it is
    //small, below the second medium, else large (the thirds of each group in the 2026-12-05 scan)
    private class Group
    {
        public string path;
        public Harvestable.Kind kind;
        public float small, medium;
    }

    private static readonly Group[] Groups =
    {
        new Group { path = "FarmScenery/Trees", kind = Harvestable.Kind.Tree, small = 10.23f, medium = 13.76f },
        new Group { path = "FarmScenery/Bushes", kind = Harvestable.Kind.Bush, small = 0.72f, medium = 1.12f },
        new Group { path = "FarmScenery/Rocks", kind = Harvestable.Kind.Rock, small = 0.30f, medium = 0.65f },
    };

    [MenuItem("Tools/Harvesting/Build Everything")]
    public static void BuildAllMenu()
    {
        Debug.Log(BuildAll());
    }

    [MenuItem("Tools/Harvesting/Verify")]
    public static void VerifyMenu()
    {
        string problems = Verify();
        Debug.Log(problems.Length == 0 ? "Harvesting: verified" : "Harvesting PROBLEMS: " + problems);
    }

    //only the meshes and icons (to judge the icons without touching the scene)
    [MenuItem("Tools/Harvesting/Build Icons")]
    public static void BuildIconsMenu()
    {
        foreach (Resource resource in Resources)
            BuildIcon(resource, SaveMesh(resource.mesh(), "Resource" + resource.name));
        AssetDatabase.SaveAssets();
        Debug.Log("Harvesting: icons rendered");
    }

    public static string BuildAll()
    {
        var log = new List<string>();
        if (!AssetDatabase.IsValidFolder(DataDir))
            AssetDatabase.CreateFolder("Assets/Game/Data", "Harvesting");
        var data = new Dictionary<Resource, ResourceData>();
        foreach (Resource resource in Resources)
        {
            Mesh mesh = SaveMesh(resource.mesh(), "Resource" + resource.name);
            Sprite icon = BuildIcon(resource, mesh);
            InventoryItemData item = BuildItem(resource, icon, BuildSound(resource));
            data[resource] = BuildResource(resource, item);
            log.Add(resource.name + ": mesh, icon, item, resource");
        }
        HarvestableSettings settings = BuildSettings(data[Wood], data[Stone]);
        log.Add("settings");
        log.Add(WireBag(data[Wood], data[Stone]));
        log.Add(WireShop(data[Wood], data[Stone]));
        AssetDatabase.SaveAssets();
        log.Add(InstallInFarm(settings));
        string problems = Verify();
        log.Add(problems.Length == 0 ? "verified" : "PROBLEMS: " + problems);
        return "Harvesting build: " + string.Join(" | ", log);
    }

    private static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
            throw new Exception("missing asset " + path);
        return asset;
    }

    // ================================================================== meshes

    //UVs into Palette.png (16 px cells, row 0 at the bottom)
    private static readonly Vector2 Bark = Cell(11, 0);
    private static readonly Vector2 BarkDark = Cell(6, 1);
    private static readonly Vector2 BarkRim = Cell(9, 0);
    private static readonly Vector2 CutWood = Cell(12, 0);
    private static readonly Vector2 CutRing = Cell(2, 3);
    private static readonly Vector2 CutHeart = Cell(13, 4);
    private static readonly Vector2 Moss = Cell(1, 4);
    private static readonly Vector2 Rock = Cell(3, 3);
    private static readonly Vector2 RockLight = Cell(2, 5);
    private static readonly Vector2 RockMid = Cell(14, 0);
    private static readonly Vector2 RockDark = Cell(4, 3);

    private static Vector2 Cell(int column, int row)
    {
        return new Vector2((column + 0.5f) / 16f, (row + 0.5f) / 16f);
    }

    //flat-shaded triangles, every one with its own three vertices (like the tool meshes)
    private class MeshBuilder
    {
        private readonly List<Vector3> v = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();

        //a triangle whose face points away from 'inside'
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Vector2 colour)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f)
            {
                Vector3 t = b;
                b = c;
                c = t;
            }
            v.Add(a);
            v.Add(b);
            v.Add(c);
            uv.Add(colour);
            uv.Add(colour);
            uv.Add(colour);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Vector2 colour)
        {
            Tri(a, b, c, inside, colour);
            Tri(a, c, d, inside, colour);
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            var idx = new int[v.Count];
            for (int i = 0; i < idx.Length; i++)
                idx[i] = i;
            m.SetTriangles(idx, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }
    }

    //a small fixed noise, so the meshes come out the same on every run
    private static float Noise(int i, int salt)
    {
        uint h = (uint)(i * 374761393 + salt * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        h ^= h >> 16;
        return (h & 0xffff) / 65535f;
    }

    //a cut log along x: knobbly bark in two shades, both ends sawn with a bark rim, a growth ring and a darker heart,
    //and a short sawn-off branch on top
    private static Mesh LogMesh()
    {
        var mb = new MeshBuilder();
        const int sides = 9;
        const float half = 0.38f, radius = 0.22f;
        var radii = new float[sides];
        for (int i = 0; i < sides; i++)
            radii[i] = radius * (0.92f + 0.12f * Noise(i, 7));
        Vector3 Ring(float x, int i, float scale)
        {
            float a = (i + 0.5f) * Mathf.PI * 2f / sides;
            return new Vector3(x, Mathf.Sin(a) * radii[i] * scale, Mathf.Cos(a) * radii[i] * scale);
        }
        //the bark, in three lengths so the strips break up a little
        float[] xs = { -half, -half * 0.25f, half * 0.35f, half };
        for (int s = 0; s + 1 < xs.Length; s++)
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                float swell0 = s == 0 ? 1f : 1.03f, swell1 = s + 1 == xs.Length - 1 ? 1f : 1.03f;
                Vector2 colour = (i + s) % 3 == 0 ? BarkDark : Bark;
                mb.Quad(Ring(xs[s], i, swell0), Ring(xs[s], j, swell0), Ring(xs[s + 1], j, swell1), Ring(xs[s + 1], i, swell1),
                    new Vector3((xs[s] + xs[s + 1]) * 0.5f, 0f, 0f), colour);
            }
        //the sawn ends: rings of the cut face, each a hair proud of the last so they never fight
        foreach (float end in new[] { -half, half })
        {
            float outward = Mathf.Sign(end);
            Vector3 inside = new Vector3(end - outward, 0f, 0f);
            float[] bands = { 1f, 0.87f, 0.66f, 0.55f, 0.24f };
            Vector2[] colours = { BarkRim, CutWood, CutRing, CutWood, CutHeart };
            for (int b = 0; b < bands.Length; b++)
            {
                float x = end + outward * 0.0015f * b;
                float inner = b + 1 < bands.Length ? bands[b + 1] : 0f;
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    Vector3 o0 = Ring(x, i, bands[b]), o1 = Ring(x, j, bands[b]);
                    if (inner <= 0f)
                        mb.Tri(o0, o1, new Vector3(x, 0f, 0f), inside, colours[b]);
                    else
                        mb.Quad(o0, o1, Ring(x, j, inner), Ring(x, i, inner), inside, colours[b]);
                }
            }
        }
        //the branch stub: a short tapering prism out of the top, its end sawn too
        const int stubSides = 6;
        Vector3 root = new Vector3(0.12f, radius * 0.8f, 0.02f);
        Vector3 tip = root + new Vector3(0.07f, 0.12f, -0.02f);
        Vector3 along = (tip - root).normalized;
        Vector3 u = Vector3.Cross(along, Vector3.forward).normalized, w = Vector3.Cross(along, u);
        var a0 = new Vector3[stubSides];
        var a1 = new Vector3[stubSides];
        for (int i = 0; i < stubSides; i++)
        {
            float a = i * Mathf.PI * 2f / stubSides;
            a0[i] = root + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * 0.06f;
            a1[i] = tip + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * 0.045f;
        }
        Vector3 mid = (root + tip) * 0.5f;
        for (int i = 0; i < stubSides; i++)
        {
            int j = (i + 1) % stubSides;
            mb.Quad(a0[i], a0[j], a1[j], a1[i], mid, i % 2 == 0 ? BarkDark : Bark);
            mb.Tri(a1[i], a1[j], tip, mid, CutWood);
        }
        return mb.ToMesh("ResourceWood");
    }

    //a chunky boulder: a squashed low-poly ball with a flat bottom and jittered corners, its facets in a few greys
    //and a patch of moss on top
    private static Mesh StoneMesh()
    {
        var mb = new MeshBuilder();
        const int around = 7;
        float[] lat = { 0.55f, 0.1f, -0.4f };//sine of each ring's height angle
        var rings = new List<Vector3[]>();
        for (int r = 0; r < lat.Length; r++)
        {
            var ring = new Vector3[around];
            float y = lat[r];
            float ringRadius = Mathf.Sqrt(1f - y * y);
            for (int i = 0; i < around; i++)
            {
                float a = (i + 0.5f * r) * Mathf.PI * 2f / around;
                float k = 0.85f + 0.3f * Noise(i + r * 17, 3);
                ring[i] = new Vector3(Mathf.Cos(a) * ringRadius * k * 1.15f, y * (0.9f + 0.2f * Noise(i + r * 17, 5)) * 0.95f, Mathf.Sin(a) * ringRadius * k);
            }
            rings.Add(ring);
        }
        Vector3 top = new Vector3(0.08f, 0.9f, -0.05f);
        Vector3 bottom = new Vector3(0f, -0.42f, 0f);
        for (int i = 0; i < around; i++)
            rings[2][i].y = Mathf.Max(rings[2][i].y, -0.38f);
        Vector3 inside = new Vector3(0f, 0.15f, 0f);
        Vector2 Shade(int face)
        {
            float n = Noise(face, 11);
            return n < 0.3f ? RockLight : n < 0.55f ? RockMid : Rock;
        }
        int f = 0;
        for (int i = 0; i < around; i++)
        {
            int j = (i + 1) % around;
            mb.Tri(top, rings[0][i], rings[0][j], inside, i == 1 || i == 2 ? Moss : Shade(f++));
        }
        for (int r = 0; r + 1 < rings.Count; r++)
            for (int i = 0; i < around; i++)
            {
                int j = (i + 1) % around;
                Vector2 c = r == 0 && i == 1 ? Moss : Shade(f++);
                mb.Tri(rings[r][i], rings[r][j], rings[r + 1][i], inside, c);
                mb.Tri(rings[r][j], rings[r + 1][j], rings[r + 1][i], inside, r == 1 ? RockDark : Shade(f++));
            }
        for (int i = 0; i < around; i++)
        {
            int j = (i + 1) % around;
            mb.Tri(rings[2][i], rings[2][j], bottom, inside, RockDark);
        }
        Mesh mesh = mb.ToMesh("ResourceStone");
        return mesh;
    }

    private static Mesh SaveMesh(Mesh mesh, string name)
    {
        string path = MeshDir + "/" + name + ".asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        existing.Clear();
        existing.SetVertices(mesh.vertices);
        existing.SetUVs(0, mesh.uv);
        existing.SetTriangles(mesh.triangles, 0);
        existing.normals = mesh.normals;
        existing.tangents = mesh.tangents;
        existing.RecalculateBounds();
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(mesh);
        return existing;
    }

    // ================================================================== icons

    //rendered like the pickaxe and axe icons (ToolShopBuilder): same camera, warm light, dark brown rim, size and import
    private static Sprite BuildIcon(Resource resource, Mesh mesh)
    {
        byte[] header = File.ReadAllBytes(HoeIconPath);
        int size = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        var go = new GameObject("icon " + resource.name) { hideFlags = HideFlags.HideAndDontSave };
        var model = new GameObject("model") { hideFlags = HideFlags.HideAndDontSave };
        model.transform.SetParent(go.transform, false);
        model.transform.localRotation = resource.iconRotation;
        model.transform.localScale = resource.iconScale;
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterial = Load<Material>(LowPolyMatPath);
        Color[] px;
        int outSize;
        try
        {
            px = ToolShopBuilder.RenderModel(go, Quaternion.Euler(22f, 0f, 0f), size, 0.8f, out outSize);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
        px = ToolShopBuilder.WarmShade(px, outSize);
        px = ToolShopBuilder.AddOutline(px, outSize, outSize / 130f, new Color(0.22f, 0.13f, 0.07f, 1f));

        string path = SpriteDir + "/Icon" + resource.name + ".png";
        var tex = new Texture2D(outSize, outSize, TextureFormat.RGBA32, false, false);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        ToolShopBuilder.CopyImportSettings(HoeIconPath, path);
        return Load<Sprite>(path);
    }

    // ================================================================== handling sound

    //every bag item has its own sound (FarmItemAudioTests): two short knocks of a piece set down on another, made here
    //(fixed random seed, so a rebuild writes the same file); 16-bit mono like the other Inventory clips
    private static AudioClip BuildSound(Resource resource)
    {
        const int rate = 44100;
        int count = (int)(rate * 0.3f);
        var samples = new float[count];
        var random = new System.Random(resource.name.Length * 7919);
        foreach (float start in new[] { 0f, 0.1f })
        {
            float gain = start == 0f ? 1f : 0.6f;
            float low = 0f;
            for (int i = (int)(start * rate); i < count; i++)
            {
                float t = i / (float)rate - start;
                float env = Mathf.Exp(-resource.knockDecay * t) * Mathf.Clamp01(t * 2000f);
                float tone = Mathf.Sin(2f * Mathf.PI * resource.knockHz * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * resource.knockHz * 1.62f * t);
                float noise = (float)random.NextDouble() * 2f - 1f;
                low += (noise - low) * 0.35f;//a little softer than white noise
                float burst = Mathf.Exp(-resource.knockDecay * 3f * t);
                samples[i] += gain * env * (tone * 0.45f + low * resource.knockNoise * burst * 1.6f);
            }
        }
        float peak = samples.Max(Mathf.Abs);
        string path = "Assets/Game/Audio/Inventory/" + resource.name + ".wav";
        using (var stream = new FileStream(path, FileMode.Create))
        using (var w = new BinaryWriter(stream))
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + count * 2);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)1);
            w.Write(rate);
            w.Write(rate * 2);
            w.Write((short)2);
            w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(count * 2);
            foreach (float v in samples)
                w.Write((short)Mathf.RoundToInt(Mathf.Clamp(v / peak * 0.8f, -1f, 1f) * 32767f));
        }
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        return Load<AudioClip>(path);
    }

    // ================================================================== data

    private static InventoryItemData BuildItem(Resource resource, Sprite icon, AudioClip sound)
    {
        string path = ItemDir + "/" + resource.name + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<InventoryItemData>();
            AssetDatabase.CreateAsset(item, path);
        }
        item.itemName = resource.name;
        item.buyPrice = 0;
        item.sellPrice = resource.sellPrice;
        item.itemType = ItemType.harvest;
        item.interactionType = InteractionType.sell;
        item.stackable = true;
        item.itemSprite = icon;
        item.handlingSound = sound;
        EditorUtility.SetDirty(item);
        return item;
    }

    private static ResourceData BuildResource(Resource resource, InventoryItemData item)
    {
        string path = DataDir + "/" + resource.name + ".asset";
        var data = AssetDatabase.LoadAssetAtPath<ResourceData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<ResourceData>();
            AssetDatabase.CreateAsset(data, path);
        }
        data.displayName = resource.name;
        data.item = item;
        data.sellPrice = resource.sellPrice;
        EditorUtility.SetDirty(data);
        return data;
    }

    //made with the defaults once; later runs only refresh what the builder owns (the resources and the seed pool),
    //so values tuned in the Inspector stay
    private static HarvestableSettings BuildSettings(ResourceData wood, ResourceData stone)
    {
        var settings = AssetDatabase.LoadAssetAtPath<HarvestableSettings>(SettingsPath);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<HarvestableSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
        }
        settings.tree.resource = wood;
        settings.rock.resource = stone;
        settings.bush.resource = null;
        settings.bush.seedPool = AssetDatabase.FindAssets("t:PlantData", new[] { PlantDir })
            .Select(g => AssetDatabase.LoadAssetAtPath<PlantData>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(p => p != null).OrderBy(p => p.name).ToArray();
        EditorUtility.SetDirty(settings);
        return settings;
    }

    // ================================================================== the bag and the trader

    private static string WireBag(ResourceData wood, ResourceData stone)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(BagPrefabPath);
        try
        {
            FarmBag bag = root.GetComponentInChildren<FarmBag>(true);
            var so = new SerializedObject(bag);
            SerializedProperty list = so.FindProperty("resources");
            bool same = list.arraySize == 2 && list.GetArrayElementAtIndex(0).objectReferenceValue == wood
                && list.GetArrayElementAtIndex(1).objectReferenceValue == stone;
            if (same)
                return "bag: checked";
            list.arraySize = 2;
            list.GetArrayElementAtIndex(0).objectReferenceValue = wood;
            list.GetArrayElementAtIndex(1).objectReferenceValue = stone;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, BagPrefabPath);
            return "bag: resources wired";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    //"Sell Wood" and "Sell Stone" rows copied from the potato row (the last crop row), right after it on the crops tab
    private static string WireShop(ResourceData wood, ResourceData stone)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ShopPrefabPath);
        try
        {
            var log = new List<string>();
            StoreControl store = root.GetComponentInChildren<StoreControl>(true);
            Transform rows = root.transform.Find("Scroll View/Viewport/StoreRows");
            Transform after = rows.Find("Row - Sell Potatoes");
            var made = new List<StoreItemRow>();
            foreach (ResourceData resource in new[] { wood, stone })
            {
                string label = "Sell " + resource.displayName;
                string name = "Row - " + label;
                Transform t = rows.Find(name);
                if (t == null)
                {
                    t = Object.Instantiate(after.gameObject, rows).transform;
                    t.name = name;
                    log.Add(name + " added");
                }
                t.SetSiblingIndex(after.GetSiblingIndex() + 1);
                after = t;
                StoreItemRow row = t.GetComponent<StoreItemRow>();
                var so = new SerializedObject(row);
                so.FindProperty("kind").enumValueIndex = (int)StoreItemRow.RowKind.SellResource;
                so.FindProperty("crop").objectReferenceValue = null;
                so.FindProperty("resource").objectReferenceValue = resource;
                so.FindProperty("store").objectReferenceValue = store;
                so.ApplyModifiedPropertiesWithoutUndo();
                t.Find("Icon").GetComponent<Image>().sprite = resource.item.itemSprite;
                t.Find("Name").GetComponent<TMP_Text>().text = label;
                var action = (Button)so.FindProperty("actionButton").objectReferenceValue;
                action.gameObject.name = label;
                TMP_Text actionLabel = action.GetComponentInChildren<TMP_Text>(true);
                actionLabel.gameObject.name = label + "Text";
                actionLabel.text = "Sell";
                //the button calls this row only, never the potato row it was copied from
                var ev = action.onClick;
                if (!(ev.GetPersistentEventCount() == 1 && ev.GetPersistentTarget(0) == row && ev.GetPersistentMethodName(0) == "Apply"))
                {
                    while (ev.GetPersistentEventCount() > 0)
                        UnityEventTools.RemovePersistentListener(ev, 0);
                    UnityEventTools.AddPersistentListener(ev, row.Apply);
                    ev.SetPersistentListenerState(0, UnityEngine.Events.UnityEventCallState.RuntimeOnly);
                }
                made.Add(row);
            }
            var storeSo = new SerializedObject(store);
            SerializedProperty list = storeSo.FindProperty("rows");
            var current = new List<Object>();
            for (int i = 0; i < list.arraySize; i++)
                current.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
            foreach (StoreItemRow row in made)
                if (!current.Contains(row))
                {
                    current.Add(row);
                    log.Add(row.name + " in StoreControl.rows");
                }
            list.arraySize = current.Count;
            for (int i = 0; i < current.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = current[i];
            storeSo.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, ShopPrefabPath);
            return "shop: " + (log.Count > 0 ? string.Join(", ", log) : "rows checked");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ================================================================== The Farm

    private static Transform FindPath(UnityEngine.SceneManagement.Scene scene, string path)
    {
        string[] parts = path.Split('/');
        foreach (GameObject go in scene.GetRootGameObjects())
            if (go.name == parts[0])
                return parts.Length == 1 ? go.transform : go.transform.Find(string.Join("/", parts.Skip(1)));
        return null;
    }

    //max(footprint x, z) x height of the object's renderers
    public static float SizeScore(Transform t)
    {
        Renderer[] rs = t.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0)
            return 0f;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs)
            b.Encapsulate(r.bounds);
        return Mathf.Max(b.size.x, b.size.z) * b.size.y;
    }

    private static string InstallInFarm(HarvestableSettings settings)
    {
        UnityEngine.SceneManagement.Scene scene = EditorSceneManager.GetSceneByPath(FarmScenePath);
        bool wasOpen = scene.IsValid() && scene.isLoaded;
        if (!wasOpen)
            scene = EditorSceneManager.OpenScene(FarmScenePath, OpenSceneMode.Additive);
        var log = new List<string>();
        var ids = new HashSet<string>();
        bool changed = false;
        foreach (Group group in Groups)
        {
            Transform parent = FindPath(scene, group.path);
            if (parent == null)
            {
                log.Add(group.path + " MISSING");
                continue;
            }
            int added = 0, noCollider = 0;
            var sizes = new int[3];
            foreach (Transform t in parent)
            {
                Harvestable h = t.GetComponent<Harvestable>();
                if (h == null)
                {
                    h = t.gameObject.AddComponent<Harvestable>();
                    added++;
                    changed = true;
                }
                float score = SizeScore(t);
                Harvestable.Size size = score < group.small ? Harvestable.Size.Small : score < group.medium ? Harvestable.Size.Medium : Harvestable.Size.Large;
                sizes[(int)size]++;
                string id = group.kind + "@" + t.position.x.ToString("0.0", CultureInfo.InvariantCulture) + "," + t.position.z.ToString("0.0", CultureInfo.InvariantCulture);
                string unique = id;
                for (int n = 2; !ids.Add(unique); n++)
                    unique = id + "#" + n;
                var so = new SerializedObject(h);
                so.FindProperty("kind").enumValueIndex = (int)group.kind;
                so.FindProperty("size").enumValueIndex = (int)size;
                so.FindProperty("settings").objectReferenceValue = settings;
                so.FindProperty("id").stringValue = unique;
                changed |= so.ApplyModifiedPropertiesWithoutUndo();
                //it shakes, falls and grows back, so it can not be batched as a static object
                foreach (Transform part in t.GetComponentsInChildren<Transform>(true))
                {
                    StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(part.gameObject);
                    if ((flags & StaticEditorFlags.BatchingStatic) != 0)
                    {
                        GameObjectUtility.SetStaticEditorFlags(part.gameObject, flags & ~StaticEditorFlags.BatchingStatic);
                        changed = true;
                    }
                }
                if (!t.GetComponentsInChildren<Collider>(true).Any(c => !c.isTrigger))
                    noCollider++;
            }
            log.Add(group.kind + " " + parent.childCount + " (" + added + " new, S/M/L " + sizes[0] + "/" + sizes[1] + "/" + sizes[2]
                + (noCollider > 0 ? ", " + noCollider + " WITHOUT COLLIDER" : "") + ")");
        }
        if (changed)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            log.Add("The Farm saved");
        }
        if (!wasOpen && EditorSceneManager.sceneCount > 1)
            EditorSceneManager.CloseScene(scene, true);
        return "farm: " + string.Join(", ", log);
    }

    // ================================================================== a check of everything above

    public static string Verify()
    {
        var problems = new List<string>();
        void Need(bool ok, string what) { if (!ok) problems.Add(what); }
        foreach (Resource resource in Resources)
        {
            Need(AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "/Resource" + resource.name + ".asset") != null, "mesh Resource" + resource.name);
            var item = AssetDatabase.LoadAssetAtPath<InventoryItemData>(ItemDir + "/" + resource.name + ".asset");
            Need(item != null && item.itemSprite != null && item.stackable && item.itemName == resource.name, resource.name + " item");
            var data = AssetDatabase.LoadAssetAtPath<ResourceData>(DataDir + "/" + resource.name + ".asset");
            Need(data != null && data.item == item && data.sellPrice == resource.sellPrice, resource.name + " resource");
        }
        var settings = AssetDatabase.LoadAssetAtPath<HarvestableSettings>(SettingsPath);
        Need(settings != null && settings.tree.resource != null && settings.rock.resource != null, "settings resources");
        Need(settings != null && settings.bush.seedPool.Length == 8 && settings.bush.seedPool.All(p => p != null), "settings seed pool of 8 crops");
        FarmBag bag = Load<GameObject>(BagPrefabPath).GetComponentInChildren<FarmBag>(true);
        Need(new SerializedObject(bag).FindProperty("resources").arraySize == 2, "Bag.prefab resources");
        StoreControl store = Load<GameObject>(ShopPrefabPath).GetComponentInChildren<StoreControl>(true);
        foreach (Resource resource in Resources)
            Need(store.Rows.Any(r => r != null && r.GetKind() == StoreItemRow.RowKind.SellResource && r.GetResource() != null
                && r.GetResource().name == resource.name), "sell row " + resource.name);
        return string.Join(", ", problems);
    }
}
