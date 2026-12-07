using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

//the workbench in the farm cabin: a small smithy in the cabin's chunky low-poly wood (after ARK's Smithy: a heavy
//timber bench with a tool board, a stone forge on its top, a crate and a bucket under it, and an anvil on a stump at
//one end), its prefab (Prefabs/Farm/Workbench.prefab), the field deed's icon (a deed with a little map of the 4 x 4
//plots and a green seal), the craft sound (a synthesized hammer on the anvil), the first recipe (the southwest field
//deed for 20 wood + 20 stone) and the bench put into the cabin prefab beside the furniture.
//Running it again updates everything in place (same GUIDs, nothing added twice). It never rebuilds the cabin.
public static class WorkbenchBuilder
{
    private const string ArtDir = "Assets/Game/Art/Workbench";
    private const string SpriteDir = "Assets/Game/Art/Sprites";
    private const string DataDir = "Assets/Game/Data/Workbench";
    private const string PrefabPath = "Assets/Game/Prefabs/Farm/Workbench.prefab";
    private const string CabinPrefabPath = "Assets/Game/Prefabs/Farm/Farm Cabin.prefab";
    private const string RecipePath = DataDir + "/FieldDeed.asset";
    private const string IconPath = SpriteDir + "/IconFieldDeed.png";
    private const string SoundPath = "Assets/Game/Audio/Workbench Craft.wav";
    private const string HoeIconPath = SpriteDir + "/IconHoe.png";
    private const string WoodPath = "Assets/Game/Data/Harvesting/Wood.asset";
    private const string StonePath = "Assets/Game/Data/Harvesting/Stone.asset";
    private const int DeedWood = 20, DeedStone = 20;

    //the bench's footprint in its own space: front toward -z, the table from x -0.8 to 0.8, the anvil stump past +x
    private static readonly Vector3 FootprintCentre = new Vector3(0.23f, 0f, 0f);
    private static readonly Vector3 FootprintSize = new Vector3(2.06f, 1.1f, 0.8f);

    private static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

    [MenuItem("Tools/Workbench/Build Everything")]
    public static void BuildAllMenu()
    {
        Debug.Log(BuildAll());
    }

    [MenuItem("Tools/Workbench/Verify")]
    public static void VerifyMenu()
    {
        string problems = Verify();
        Debug.Log(problems.Length == 0 ? "Workbench: verified" : "Workbench PROBLEMS: " + problems);
    }

    //only the deed icon (to judge it without touching anything else)
    [MenuItem("Tools/Workbench/Build Icon")]
    public static void BuildIconMenu()
    {
        EnsureFolder(ArtDir);
        mats.Clear();
        BuildIcon();
        AssetDatabase.SaveAssets();
        Debug.Log("Workbench: icon rendered");
    }

    public static string BuildAll()
    {
        if (Application.isPlaying)
            throw new InvalidOperationException("Leave Play Mode first.");
        var log = new List<string>();
        EnsureFolder(ArtDir);
        EnsureFolder(DataDir);
        mats.Clear();
        Sprite icon = BuildIcon();
        log.Add("icon");
        CraftingRecipe recipe = BuildRecipe(icon);
        log.Add("recipe");
        AudioClip sound = BuildSound();
        log.Add("sound");
        log.Add(BuildPrefab(recipe, sound));
        AssetDatabase.SaveAssets();
        log.Add(InstallInCabin());
        AssetDatabase.SaveAssets();
        string problems = Verify();
        log.Add(problems.Length == 0 ? "verified" : "PROBLEMS: " + problems);
        return "Workbench build: " + string.Join(" | ", log);
    }

    private static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
            throw new Exception("missing asset " + path);
        return asset;
    }

    // ================================================================== materials and meshes

    private static Material M(string name, string hex, float smoothness = 0.12f, float metallic = 0f, string emission = null)
    {
        if (mats.TryGetValue(name, out Material cached))
            return cached;
        string path = ArtDir + "/Workbench" + name + ".mat";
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
        if (emission != null)
        {
            ColorUtility.TryParseHtmlString(emission, out Color glow);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", glow * 1.6f);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        EditorUtility.SetDirty(mat);
        mats[name] = mat;
        return mat;
    }

    //the cabin's woods, iron and a bit of stone
    private static Material Wood => M("Wood", "#8A5A34");
    private static Material WoodLight => M("WoodLight", "#9A6A40");
    private static Material WoodDark => M("WoodDark", "#6A4630");
    private static Material CutWood => M("CutWood", "#C49A64");
    private static Material Iron => M("Iron", "#3A3A3C", 0.45f, 0.5f);
    private static Material Steel => M("Steel", "#8E9196", 0.55f, 0.6f);
    private static Material Stone => M("Stone", "#8A857C");
    private static Material StoneDark => M("StoneDark", "#66625C");
    private static Material Ember => M("Ember", "#FF7A2A", 0.3f, 0f, "#FF6A1A");
    private static Material Coal => M("Coal", "#2A2624");

    //an eight-sided prism one unit across and one unit high, centred, flat shaded (stump, bucket, seal, scroll)
    private static Mesh Cylinder8()
    {
        string path = ArtDir + "/WorkbenchCylinder8.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null)
        {
            mesh = new Mesh { name = "WorkbenchCylinder8" };
            AssetDatabase.CreateAsset(mesh, path);
        }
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

    //the anvil's horn: a four-sided wedge from a 1 x 1 end at z = 0 to a small tip at z = 1, flat shaded
    private static Mesh HornMesh()
    {
        string path = ArtDir + "/WorkbenchHorn.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null)
        {
            mesh = new Mesh { name = "WorkbenchHorn" };
            AssetDatabase.CreateAsset(mesh, path);
        }
        //the top stays level with the anvil's face, the underside sweeps up to the tip
        Vector3[] root = { new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, -0.5f, 0f) };
        Vector3[] tip = { new Vector3(-0.08f, 0.5f, 1f), new Vector3(0.08f, 0.5f, 1f), new Vector3(0.08f, 0.32f, 1f), new Vector3(-0.08f, 0.32f, 1f) };
        var v = new List<Vector3>();
        var tris = new List<int>();
        Vector3 inside = new Vector3(0f, 0.2f, 0.4f);
        void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - inside) < 0f)
            {
                Vector3 t = b; b = c; c = t;
            }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        }
        for (int k = 0; k < 4; k++)
        {
            int j = (k + 1) % 4;
            Tri(root[k], root[j], tip[j]);
            Tri(root[k], tip[j], tip[k]);
        }
        Tri(tip[0], tip[1], tip[2]);
        Tri(tip[0], tip[2], tip[3]);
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

    // ================================================================== the model

    //the smithy, front toward -z, the top of the bench at 0.9 m
    private static void BuildModel(Transform model)
    {
        Mesh cylinder = Cylinder8();
        Mesh horn = HornMesh();
        const float top = 0.9f;

        // ---- the heavy timber bench: three thick top boards, chunky legs, aprons and a low shelf
        var bench = Group(model, "Bench");
        for (int i = 0; i < 3; i++)
            Box(bench, "Top Board", new Vector3(0f, top - 0.045f, -0.25f + i * 0.25f), new Vector3(1.6f, 0.09f, 0.245f), i == 1 ? WoodLight : Wood);
        foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                Box(bench, "Leg", new Vector3(sx * 0.7f, (top - 0.09f) / 2f, sz * 0.29f), new Vector3(0.13f, top - 0.09f, 0.13f), WoodDark);
        foreach (int sz in new[] { -1, 1 })
            Box(bench, "Apron", new Vector3(0f, top - 0.14f, sz * 0.3f), new Vector3(1.28f, 0.1f, 0.05f), WoodDark);
        foreach (int sx in new[] { -1, 1 })
            Box(bench, "Apron", new Vector3(sx * 0.7f, top - 0.14f, 0f), new Vector3(0.05f, 0.1f, 0.46f), WoodDark);
        Box(bench, "Shelf", new Vector3(0f, 0.2f, 0f), new Vector3(1.4f, 0.05f, 0.58f), Wood);
        //bolts on the front apron
        foreach (float x in new[] { -0.45f, 0f, 0.45f })
            Box(bench, "Bolt", new Vector3(x, top - 0.14f, -0.33f), new Vector3(0.04f, 0.04f, 0.02f), Iron);

        // ---- a crate and a bucket on the shelf
        var crate = Group(bench, "Crate");
        crate.localPosition = new Vector3(-0.33f, 0.225f, 0.02f);
        Box(crate, "Crate Box", new Vector3(0f, 0.17f, 0f), new Vector3(0.5f, 0.34f, 0.44f), WoodLight);
        foreach (float y in new[] { 0.08f, 0.26f })
            Box(crate, "Crate Slat", new Vector3(0f, y, -0.225f), new Vector3(0.52f, 0.06f, 0.02f), WoodDark);
        foreach (int sx in new[] { -1, 1 })
            Box(crate, "Crate Post", new Vector3(sx * 0.24f, 0.17f, -0.225f), new Vector3(0.05f, 0.35f, 0.025f), WoodDark);
        var bucket = Group(bench, "Bucket");
        bucket.localPosition = new Vector3(0.36f, 0.225f, 0f);
        Part(bucket, "Bucket Body", cylinder, new Vector3(0f, 0.14f, 0f), new Vector3(0.3f, 0.28f, 0.3f), WoodDark);
        foreach (float y in new[] { 0.05f, 0.23f })
            Part(bucket, "Bucket Band", cylinder, new Vector3(0f, y, 0f), new Vector3(0.315f, 0.03f, 0.315f), Iron);
        Part(bucket, "Bucket Water", cylinder, new Vector3(0f, 0.27f, 0f), new Vector3(0.26f, 0.01f, 0.26f), M("Water", "#4E7A8C", 0.8f));

        // ---- the tool board along the back, with a hammer, tongs and a saw on pegs
        var board = Group(model, "Tool Board");
        foreach (int sx in new[] { -1, 1 })
            Box(board, "Post", new Vector3(sx * 0.74f, top + 0.53f, 0.33f), new Vector3(0.1f, 1.06f, 0.1f), WoodDark);
        for (int i = 0; i < 3; i++)
            Box(board, "Board Plank", new Vector3(0f, top + 0.24f + i * 0.25f, 0.345f), new Vector3(1.38f, 0.24f, 0.05f), i == 1 ? Wood : WoodLight);
        Box(board, "Board Cap", new Vector3(0f, top + 1.08f, 0.33f), new Vector3(1.66f, 0.08f, 0.16f), WoodDark);
        foreach (float x in new[] { -0.38f, -0.08f, 0.3f })
            Box(board, "Peg", new Vector3(x, top + 0.74f, 0.29f), new Vector3(0.04f, 0.04f, 0.07f), WoodDark);
        //hammer, head up
        Box(board, "Hammer Handle", new Vector3(-0.38f, top + 0.5f, 0.3f), new Vector3(0.045f, 0.36f, 0.045f), WoodDark);
        Box(board, "Hammer Head", new Vector3(-0.38f, top + 0.7f, 0.29f), new Vector3(0.19f, 0.08f, 0.08f), Iron);
        //tongs: two crossed iron arms with jaws at the top
        foreach (int s in new[] { -1, 1 })
        {
            Box(board, "Tongs Arm", new Vector3(-0.08f + s * 0.025f, top + 0.5f, 0.3f), new Vector3(0.025f, 0.42f, 0.025f), Iron,
                Quaternion.Euler(0f, 0f, s * 7f));
            Box(board, "Tongs Jaw", new Vector3(-0.08f + s * 0.035f, top + 0.73f, 0.3f), new Vector3(0.05f, 0.06f, 0.03f), Iron);
        }
        //saw: a steel blade with a dark handle, hanging level
        Box(board, "Saw Blade", new Vector3(0.24f, top + 0.62f, 0.305f), new Vector3(0.44f, 0.12f, 0.012f), Steel);
        Box(board, "Saw Teeth", new Vector3(0.24f, top + 0.555f, 0.305f), new Vector3(0.44f, 0.02f, 0.014f), Iron);
        Box(board, "Saw Handle", new Vector3(0.5f, top + 0.63f, 0.3f), new Vector3(0.1f, 0.15f, 0.04f), WoodDark);
        //a horseshoe hung for luck
        Box(board, "Horseshoe", new Vector3(0.58f, top + 0.92f, 0.305f), new Vector3(0.12f, 0.03f, 0.02f), Iron);
        foreach (int s in new[] { -1, 1 })
            Box(board, "Horseshoe", new Vector3(0.58f + s * 0.05f, top + 0.87f, 0.305f), new Vector3(0.025f, 0.1f, 0.02f), Iron);

        // ---- a little stone forge on the bench top, its coals glowing
        var forge = Group(model, "Forge");
        forge.localPosition = new Vector3(-0.52f, top, 0.0f);
        Box(forge, "Forge Base", new Vector3(0f, 0.09f, 0f), new Vector3(0.44f, 0.18f, 0.42f), StoneDark);
        Box(forge, "Forge Stone", new Vector3(-0.17f, 0.22f, 0f), new Vector3(0.1f, 0.09f, 0.42f), Stone);
        Box(forge, "Forge Stone", new Vector3(0.17f, 0.22f, 0f), new Vector3(0.1f, 0.09f, 0.42f), Stone);
        Box(forge, "Forge Stone", new Vector3(0f, 0.22f, 0.16f), new Vector3(0.24f, 0.09f, 0.1f), StoneDark);
        Box(forge, "Forge Stone", new Vector3(0f, 0.21f, -0.16f), new Vector3(0.24f, 0.07f, 0.1f), Stone);
        Box(forge, "Embers", new Vector3(0f, 0.19f, 0f), new Vector3(0.24f, 0.04f, 0.22f), Ember);
        Box(forge, "Coal", new Vector3(-0.05f, 0.215f, 0.03f), new Vector3(0.07f, 0.04f, 0.06f), Coal, Quaternion.Euler(0f, 25f, 0f));
        Box(forge, "Coal", new Vector3(0.06f, 0.215f, -0.04f), new Vector3(0.06f, 0.035f, 0.07f), Coal, Quaternion.Euler(0f, -15f, 0f));
        //a small bellows lying beside it
        Box(forge, "Bellows", new Vector3(0.36f, 0.04f, 0.05f), new Vector3(0.2f, 0.07f, 0.26f), M("Leather", "#5A3A26"), Quaternion.Euler(0f, 12f, 0f));
        Box(forge, "Bellows Nozzle", new Vector3(0.28f, 0.04f, -0.1f), new Vector3(0.04f, 0.04f, 0.1f), Iron, Quaternion.Euler(0f, 12f, 0f));

        // ---- the anvil on a stump at the end of the bench, its horn toward the front
        var anvil = Group(model, "Anvil");
        anvil.localPosition = new Vector3(1.05f, 0f, 0.0f);
        Part(anvil, "Stump", cylinder, new Vector3(0f, 0.275f, 0f), new Vector3(0.42f, 0.55f, 0.42f), Wood, Quaternion.Euler(0f, 11f, 0f));
        Part(anvil, "Stump Top", cylinder, new Vector3(0f, 0.555f, 0f), new Vector3(0.39f, 0.015f, 0.39f), CutWood, Quaternion.Euler(0f, 11f, 0f));
        Box(anvil, "Anvil Foot", new Vector3(0f, 0.6f, 0.02f), new Vector3(0.22f, 0.08f, 0.32f), Iron);
        Box(anvil, "Anvil Waist", new Vector3(0f, 0.7f, 0.02f), new Vector3(0.13f, 0.12f, 0.18f), Iron);
        Box(anvil, "Anvil Face", new Vector3(0f, 0.805f, 0.04f), new Vector3(0.2f, 0.11f, 0.3f), Iron);
        Part(anvil, "Anvil Horn", horn, new Vector3(0f, 0.805f, -0.11f), new Vector3(0.2f, 0.11f, 0.17f), Iron, Quaternion.Euler(0f, 180f, 0f));
        Box(anvil, "Anvil Shine", new Vector3(0f, 0.862f, 0.04f), new Vector3(0.16f, 0.004f, 0.26f), Steel);
        //a hammer resting on the anvil
        Box(anvil, "Rest Hammer Handle", new Vector3(0.02f, 0.88f, 0.1f), new Vector3(0.03f, 0.03f, 0.22f), WoodDark, Quaternion.Euler(0f, 20f, 0f));
        Box(anvil, "Rest Hammer Head", new Vector3(-0.02f, 0.89f, -0.01f), new Vector3(0.12f, 0.05f, 0.05f), Iron, Quaternion.Euler(0f, 20f, 0f));
    }

    // ================================================================== the prefab

    //made once with its root (Workbench, collider, audio); later runs rebuild only the "Model" child and refresh the
    //wiring, so the cabin's nested copy keeps pointing at the same root
    private static string BuildPrefab(CraftingRecipe recipe, AudioClip sound)
    {
        bool existed = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null;
        GameObject root = existed ? PrefabUtility.LoadPrefabContents(PrefabPath) : new GameObject("Workbench");
        try
        {
            //the new model replaces the old one only when it differs, so a rebuild with nothing changed leaves the file alone
            Transform old = root.transform.Find("Model");
            Transform model = Group(root.transform, "Model");
            BuildModel(model);
            if (old != null && Signature(old) == Signature(model))
                Object.DestroyImmediate(model.gameObject);
            else if (old != null)
                Object.DestroyImmediate(old.gameObject);
            //nothing moves, but it is kept out of static batching like the chest, so it can be moved or swapped freely
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);

            BoxCollider box = root.GetComponent<BoxCollider>();
            if (box == null)
                box = root.AddComponent<BoxCollider>();
            box.center = FootprintCentre + new Vector3(0f, FootprintSize.y / 2f, 0f);
            box.size = FootprintSize;

            AudioSource audio = root.GetComponent<AudioSource>();
            if (audio == null)
                audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
            audio.volume = 0.8f;

            Workbench bench = root.GetComponent<Workbench>();
            if (bench == null)
                bench = root.AddComponent<Workbench>();
            var so = new SerializedObject(bench);
            so.FindProperty("reach").floatValue = 1.4f;
            so.FindProperty("reachCentre").vector3Value = FootprintCentre;
            SerializedProperty list = so.FindProperty("recipes");
            //the field deed first; recipes added by hand later stay after it
            var recipes = new List<Object> { recipe };
            for (int i = 0; i < list.arraySize; i++)
            {
                Object r = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (r != null && !recipes.Contains(r))
                    recipes.Add(r);
            }
            list.arraySize = recipes.Count;
            for (int i = 0; i < recipes.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = recipes[i];
            so.FindProperty("benchAudio").objectReferenceValue = audio;
            so.FindProperty("craftSound").objectReferenceValue = sound;
            so.FindProperty("windowStyle.font").objectReferenceValue =
                Load<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            so.FindProperty("windowStyle.rounded").objectReferenceValue = Load<Sprite>("Assets/Game/Art/Sprites/UIRounded.png");
            so.FindProperty("windowStyle.circle").objectReferenceValue = Load<Sprite>("Assets/Game/Art/Sprites/UICircle.png");
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            return existed ? "prefab rebuilt" : "prefab made";
        }
        finally
        {
            if (existed)
                PrefabUtility.UnloadPrefabContents(root);
            else
                Object.DestroyImmediate(root);
        }
    }

    //every part's path, place, size, mesh and material, to tell whether a rebuilt model changed
    private static string Signature(Transform model)
    {
        var sb = new System.Text.StringBuilder();
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
        {
            sb.Append(t.name).Append(t.localPosition.ToString("F4")).Append(t.localRotation.ToString("F4")).Append(t.localScale.ToString("F4"));
            MeshFilter mf = t.GetComponent<MeshFilter>();
            MeshRenderer mr = t.GetComponent<MeshRenderer>();
            if (mf != null && mf.sharedMesh != null)
                sb.Append(mf.sharedMesh.name);
            if (mr != null && mr.sharedMaterial != null)
                sb.Append(mr.sharedMaterial.name);
            sb.Append('|');
        }
        return sb.ToString();
    }

    // ================================================================== into the cabin

    //the bench goes under the cabin prefab's Furniture group (the scene's cabin is an instance, so it follows)
    private static string InstallInCabin()
    {
        GameObject cabin = PrefabUtility.LoadPrefabContents(CabinPrefabPath);
        try
        {
            Transform furniture = cabin.transform.Find("Furniture");
            if (furniture == null)
                return "cabin: NO FURNITURE GROUP";
            Workbench[] benches = cabin.GetComponentsInChildren<Workbench>(true);
            string note;
            GameObject bench;
            if (benches.Length == 0)
            {
                bench = FarmCabinBuilder.PlaceWorkbench(furniture);
                note = "cabin: workbench added";
            }
            else
            {
                bench = benches[0].gameObject;
                for (int i = 1; i < benches.Length; i++)
                    Object.DestroyImmediate(benches[i].gameObject);
                bench.transform.SetParent(furniture, false);
                bench.transform.localPosition = FarmCabinBuilder.WorkbenchLocal;
                bench.transform.localRotation = FarmCabinBuilder.WorkbenchRotation;
                note = "cabin: workbench checked";
            }
            bench.name = "Workbench";
            PrefabUtility.SaveAsPrefabAsset(cabin, CabinPrefabPath);
            return note;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(cabin);
        }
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
        recipe.displayName = "Southwest field deed";
        recipe.description = "16 new planting tiles southwest of the first field";
        recipe.icon = icon;
        recipe.ingredients = new List<CraftingRecipe.Ingredient>
        {
            new CraftingRecipe.Ingredient { resource = Load<ResourceData>(WoodPath), amount = DeedWood },
            new CraftingRecipe.Ingredient { resource = Load<ResourceData>(StonePath), amount = DeedStone },
        };
        recipe.result = CraftingRecipe.Result.FieldDeed;
        //the same words as the trader's deed
        recipe.craftedMessage = "Southwest field unlocked! Find your 16 new plots southwest of the starting field.";
        EditorUtility.SetDirty(recipe);
        return recipe;
    }

    // ================================================================== the deed icon

    //a deed lying tilted toward the viewer: a parchment sheet with its top rolled up, a little map of the 4 x 4 plots
    //and two lines of writing on it, and a green wax seal with ribbon tails at the bottom corner
    private static GameObject DeedModel()
    {
        Mesh cylinder = Cylinder8();
        Material parchment = M("Parchment", "#EAD9AE");
        Material parchmentShade = M("ParchmentShade", "#CDB582");
        Material ink = M("Ink", "#5A3E28");
        Material soil = M("Soil", "#7A4E2C");
        Material sprout = M("Sprout", "#5E9E3A");
        Material seal = M("Seal", "#3E8A3A", 0.35f);
        Material sealDark = M("SealDark", "#2C6A2A", 0.35f);
        Material ribbon = M("Ribbon", "#B8402E");

        var root = new GameObject("deed") { hideFlags = HideFlags.HideAndDontSave };
        var sheet = Group(root.transform, "Sheet");
        //the sheet lies in x/y, facing -z (the viewer)
        Box(sheet, "Paper", new Vector3(0f, -0.05f, 0f), new Vector3(0.82f, 0.9f, 0.02f), parchment);
        //the rolled top, and a smaller curl at the bottom
        Part(sheet, "Roll", cylinder, new Vector3(0f, 0.43f, -0.04f), new Vector3(0.13f, 0.92f, 0.13f), parchmentShade, Quaternion.Euler(0f, 0f, 90f));
        Part(sheet, "Roll End", cylinder, new Vector3(0.465f, 0.43f, -0.04f), new Vector3(0.07f, 0.012f, 0.07f), ink, Quaternion.Euler(0f, 0f, 90f));
        Part(sheet, "Roll End", cylinder, new Vector3(-0.465f, 0.43f, -0.04f), new Vector3(0.07f, 0.012f, 0.07f), ink, Quaternion.Euler(0f, 0f, 90f));
        Part(sheet, "Curl", cylinder, new Vector3(0f, -0.5f, -0.025f), new Vector3(0.08f, 0.84f, 0.08f), parchmentShade, Quaternion.Euler(0f, 0f, 90f));
        //the 4 x 4 plots, each a tilled square with a sprout
        const float cell = 0.105f, gap = 0.025f;
        float span = 4 * cell + 3 * gap;
        Box(sheet, "Map Border", new Vector3(-0.08f, 0.04f, -0.012f), new Vector3(span + 0.06f, span + 0.06f, 0.004f), ink);
        Box(sheet, "Map Ground", new Vector3(-0.08f, 0.04f, -0.015f), new Vector3(span + 0.03f, span + 0.03f, 0.004f), parchmentShade);
        for (int x = 0; x < 4; x++)
            for (int y = 0; y < 4; y++)
            {
                Vector3 c = new Vector3(-0.08f - span / 2f + cell / 2f + x * (cell + gap), 0.04f - span / 2f + cell / 2f + y * (cell + gap), -0.019f);
                Box(sheet, "Plot", c, new Vector3(cell, cell, 0.006f), soil);
                if ((x + y) % 2 == 0)
                    Box(sheet, "Sprout", c + new Vector3(0f, 0f, -0.006f), new Vector3(0.035f, 0.05f, 0.006f), sprout);
            }
        //writing: lines under the map
        Box(sheet, "Line", new Vector3(-0.1f, -0.31f, -0.012f), new Vector3(0.5f, 0.028f, 0.004f), ink);
        Box(sheet, "Line", new Vector3(-0.15f, -0.38f, -0.012f), new Vector3(0.4f, 0.028f, 0.004f), ink);
        //the seal with two ribbon tails, over the bottom right corner
        Box(sheet, "Ribbon", new Vector3(0.24f, -0.43f, -0.02f), new Vector3(0.06f, 0.2f, 0.008f), ribbon, Quaternion.Euler(0f, 0f, 18f));
        Box(sheet, "Ribbon", new Vector3(0.34f, -0.43f, -0.02f), new Vector3(0.06f, 0.2f, 0.008f), ribbon, Quaternion.Euler(0f, 0f, -18f));
        Part(sheet, "Seal", cylinder, new Vector3(0.29f, -0.3f, -0.04f), new Vector3(0.22f, 0.05f, 0.22f), seal, Quaternion.Euler(90f, 0f, 0f));
        Part(sheet, "Seal Mark", cylinder, new Vector3(0.29f, -0.3f, -0.07f), new Vector3(0.11f, 0.01f, 0.11f), sealDark, Quaternion.Euler(90f, 22.5f, 0f));
        sheet.localRotation = Quaternion.Euler(-12f, 0f, -14f);
        return root;
    }

    //rendered like the wood and stone icons (ToolShopBuilder's camera, warm light, dark brown rim, size and import)
    private static Sprite BuildIcon()
    {
        byte[] header = File.ReadAllBytes(HoeIconPath);
        int size = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        GameObject go = DeedModel();
        Color[] px;
        int outSize;
        try
        {
            px = ToolShopBuilder.RenderModel(go, Quaternion.Euler(12f, 0f, 0f), size, 0.86f, out outSize);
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

    // ================================================================== the craft sound

    //a hammer on the anvil, made here (fixed seed, so a rebuild writes the same file): three ringing strikes, the
    //last one lighter, each a click of noise and a handful of inharmonic metal partials; 16-bit mono 44.1 kHz
    private static AudioClip BuildSound()
    {
        const int rate = 44100;
        int count = (int)(rate * 1.15f);
        var samples = new float[count];
        var random = new System.Random(4851);
        float[] partials = { 920f, 2480f, 3690f, 5210f, 7020f };
        float[] gains = { 1f, 0.7f, 0.45f, 0.3f, 0.18f };
        float[] decays = { 5.5f, 8f, 11f, 15f, 20f };
        (float start, float gain, float pitch)[] strikes = { (0f, 1f, 1f), (0.3f, 0.85f, 1.01f), (0.6f, 0.5f, 0.995f) };
        foreach (var strike in strikes)
        {
            int from = (int)(strike.start * rate);
            float low = 0f;
            for (int i = from; i < count; i++)
            {
                float t = (i - from) / (float)rate;
                float attack = Mathf.Clamp01(t * 3000f);
                float ring = 0f;
                for (int p = 0; p < partials.Length; p++)
                    ring += gains[p] * Mathf.Exp(-decays[p] * t) * Mathf.Sin(2f * Mathf.PI * partials[p] * strike.pitch * t + p);
                float noise = (float)random.NextDouble() * 2f - 1f;
                low += (noise - low) * 0.5f;
                float click = low * Mathf.Exp(-160f * t) * 1.4f;
                //a dull thud of the hammer's weight under the ring
                float thud = Mathf.Sin(2f * Mathf.PI * 140f * t) * Mathf.Exp(-40f * t) * 0.6f;
                samples[i] += strike.gain * attack * (ring * 0.32f + click + thud);
            }
        }
        float peak = samples.Max(Mathf.Abs);
        //a short fade at the very end, so the file never stops on a click
        int fade = rate / 50;
        for (int i = 0; i < fade; i++)
            samples[count - 1 - i] *= i / (float)fade;
        using (var stream = new FileStream(SoundPath, FileMode.Create))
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
        AssetDatabase.ImportAsset(SoundPath, ImportAssetOptions.ForceUpdate);
        return Load<AudioClip>(SoundPath);
    }

    // ================================================================== a check of everything above

    public static string Verify()
    {
        var problems = new List<string>();
        void Need(bool ok, string what) { if (!ok) problems.Add(what); }
        var recipe = AssetDatabase.LoadAssetAtPath<CraftingRecipe>(RecipePath);
        Need(recipe != null, "FieldDeed recipe");
        if (recipe != null)
        {
            Need(recipe.result == CraftingRecipe.Result.FieldDeed && recipe.icon != null, "recipe result and icon");
            Need(recipe.ingredients.Count == 2
                && recipe.ingredients.Any(i => i.resource == AssetDatabase.LoadAssetAtPath<ResourceData>(WoodPath) && i.amount == DeedWood)
                && recipe.ingredients.Any(i => i.resource == AssetDatabase.LoadAssetAtPath<ResourceData>(StonePath) && i.amount == DeedStone),
                "recipe costs 20 wood + 20 stone");
        }
        Need(AssetDatabase.LoadAssetAtPath<AudioClip>(SoundPath) != null, "craft sound");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        Need(prefab != null, "Workbench.prefab");
        if (prefab != null)
        {
            Workbench bench = prefab.GetComponent<Workbench>();
            Need(bench != null && prefab.GetComponent<BoxCollider>() != null, "prefab has Workbench and a BoxCollider");
            if (bench != null)
            {
                var so = new SerializedObject(bench);
                Need(bench.Recipes.Contains(recipe), "prefab lists the field deed recipe");
                Need(so.FindProperty("craftSound").objectReferenceValue != null && so.FindProperty("benchAudio").objectReferenceValue != null, "prefab sound wired");
                Need(so.FindProperty("windowStyle.font").objectReferenceValue != null, "prefab window style");
            }
        }
        var cabin = AssetDatabase.LoadAssetAtPath<GameObject>(CabinPrefabPath);
        Workbench[] inCabin = cabin.GetComponentsInChildren<Workbench>(true);
        Need(inCabin.Length == 1, "exactly one workbench in the cabin (found " + inCabin.Length + ")");
        if (inCabin.Length == 1)
        {
            Need(inCabin[0].transform.parent == cabin.transform.Find("Furniture"), "workbench under Furniture");
            var interior = new SerializedObject(cabin.GetComponent<FarmCabin>()).FindProperty("interior").boundsValue;
            BoxCollider box = inCabin[0].GetComponent<BoxCollider>();
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                {
                    Vector3 corner = box.center + Vector3.Scale(box.size / 2f, new Vector3(sx, 0f, sz));
                    Vector3 local = cabin.transform.InverseTransformPoint(inCabin[0].transform.TransformPoint(corner));
                    local.y = interior.center.y;
                    Need(interior.Contains(local), "workbench corner " + sx + "," + sz + " inside the cabin");
                }
        }
        return string.Join(", ", problems);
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
