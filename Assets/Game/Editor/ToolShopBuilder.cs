using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

//the tools the trader sells (pickaxe, axe, bucket, shears): their low-poly meshes (in the style of the hoe and the sickle,
//coloured through LowPoly.mat's palette), the held-tool prefabs, the item icons (rendered from the meshes), the bag items,
//the shop rows, the farmer's action clips in the Interact sub-state machine, and the scene and prefab wiring.
//Running it again updates everything in place (same GUIDs, nothing added twice).
public static class ToolShopBuilder
{
    private const string MeshDir = "Assets/Game/Art/Meshes";
    private const string SpriteDir = "Assets/Game/Art/Sprites";
    private const string PrefabDir = "Assets/Game/Prefabs/Tools";
    private const string ItemDir = "Assets/Game/Data/Items/Farm";
    private const string AnimDir = "Assets/Game/Animation";
    private const string ControllerPath = AnimDir + "/Farmer.controller";
    private const string LowPolyMatPath = "Assets/Game/Art/Materials/LowPoly.mat";
    private const string HoePrefabPath = PrefabDir + "/Hoe.prefab";
    private const string HoeIconPath = SpriteDir + "/IconHoe.png";
    private const string HoeItemPath = ItemDir + "/Hoe.asset";
    private const string ShopPrefabPath = "Assets/Game/Prefabs/Trader/TraderShopCanvas.prefab";
    private const string ScenesRoot = "Assets/Game";
    public const int ToolPrice = 50;

    //one tool the trader sells
    private class Tool
    {
        public string name;//"Pickaxe": mesh Tool<name>, prefab <name>, icon Icon<name>, item <name>
        public ToolManager.ToolType type;
        public StoreItemRow.RowKind rowKind;
        public string prefabField, itemField;//ToolManager and FarmBag fields
        public string rowAfter;//the shop row it follows
        public float gripY;//where the hand holds the handle (metres up the handle)
        public Func<Mesh> mesh;
        public string clip, state;//the farmer's action clip and its state in the Interact sub-state machine
        public PlayerStateControl.PlayerState action;
        public Func<float, Dictionary<string, Vector3>> pose;
        public string priceField;//StoreItemRow's field
        public bool onShoulder = true;//carried like the hoe; otherwise it hangs from the hand
        public bool hangsUpright;//the bucket stays level whatever the arm does
        public Vector3 iconTurn = new Vector3(0f, 118f, -42f);
        public Vector3 iconStretch = new Vector3(2.1f, 0.85f, 1.35f);//chunkier, like the painted icons' thick handles
    }

    private static readonly Tool Pickaxe = new Tool
    {
        name = "Pickaxe", type = ToolManager.ToolType.Pickaxe, rowKind = StoreItemRow.RowKind.BuyPickaxe,
        prefabField = "pickaxePrefab", itemField = "pickaxeItem", rowAfter = "Row - Speed Boots", gripY = 0.2f,
        mesh = PickaxeMesh, clip = "FarmerSwing", state = "Swing", action = PlayerStateControl.PlayerState.Mining, pose = SwingPose,
        priceField = "pickaxePrice",
    };
    private static readonly Tool Axe = new Tool
    {
        name = "Axe", type = ToolManager.ToolType.Axe, rowKind = StoreItemRow.RowKind.BuyAxe,
        prefabField = "axePrefab", itemField = "axeItem", rowAfter = "Row - Pickaxe", gripY = 0.17f,
        mesh = AxeMesh, clip = "FarmerChop", state = "Chop", action = PlayerStateControl.PlayerState.Chopping, pose = ChopPose,
        priceField = "axePrice",
    };
    private static readonly Tool Bucket = new Tool
    {
        name = "Bucket", type = ToolManager.ToolType.Bucket, rowKind = StoreItemRow.RowKind.BuyBucket,
        prefabField = "bucketPrefab", itemField = "bucketItem", rowAfter = "Row - Axe", gripY = 0f,
        mesh = BucketMesh, clip = "FarmerMilk", state = "Milk", action = PlayerStateControl.PlayerState.Milking, pose = MilkPose,
        priceField = "bucketPrice", onShoulder = false, hangsUpright = true,
        iconTurn = new Vector3(0f, 25f, 0f), iconStretch = Vector3.one,
    };
    private static readonly Tool Shears = new Tool
    {
        name = "Shears", type = ToolManager.ToolType.Shears, rowKind = StoreItemRow.RowKind.BuyShears,
        prefabField = "shearsPrefab", itemField = "shearsItem", rowAfter = "Row - Bucket", gripY = 0.06f,
        mesh = ShearsMesh, clip = "FarmerShear", state = "Shear", action = PlayerStateControl.PlayerState.Shearing, pose = ShearPose,
        priceField = "shearsPrice", onShoulder = false,
        iconTurn = new Vector3(0f, 0f, -40f), iconStretch = new Vector3(1.25f, 1f, 1.5f),
    };
    private static readonly Tool[] Tools = { Pickaxe, Axe, Bucket, Shears };

    [MenuItem("Tools/Farm/Build Trader Tools")]
    public static void BuildAllMenu()
    {
        Debug.Log(BuildAll());
    }

    public static string BuildAll()
    {
        var log = new List<string>();
        foreach (Tool tool in Tools)
        {
            Mesh mesh = SaveMesh(tool.mesh(), "Tool" + tool.name);
            GameObject prefab = BuildPrefab(tool, mesh);
            Sprite icon = BuildIcon(tool, mesh);
            BuildItem(tool, icon);
            BuildClip(tool);
            log.Add(tool.name + ": mesh, prefab, icon, item, clip");
        }
        log.Add(BuildController());
        log.Add(WireShop());
        log.Add(WireScenesAndPrefabs());
        AssetDatabase.SaveAssets();
        string problems = Verify();
        log.Add(problems.Length == 0 ? "verified" : "PROBLEMS: " + problems);
        return "Tool shop build: " + string.Join(" | ", log);
    }

    private static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
            throw new Exception("missing asset " + path);
        return asset;
    }

    // ================================================================== meshes

    //UVs into Palette.png (16 px cells), the same cells the hoe and the sickle use
    internal static readonly Vector2 Wood = Cell(11, 0);//the hoe's handle
    internal static readonly Vector2 WoodDark = Cell(13, 0);//the hoe's end cap
    internal static readonly Vector2 Iron = Cell(3, 3);//the hoe's blade
    internal static readonly Vector2 IronDark = Cell(4, 3);//the hoe's neck
    internal static readonly Vector2 Steel = Cell(2, 5);//the sickle's bright edge
    private static readonly Vector2 Red = Cell(11, 1);//the shears' grips

    internal static Vector2 Cell(int column, int row)
    {
        return new Vector2((column + 0.5f) / 16f, (row + 0.5f) / 16f);
    }

    //flat-shaded triangles, every one with its own three vertices (like the hoe and the sickle meshes)
    internal class MeshBuilder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();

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

        //rings of points joined into a tube; 'centres' are the rings' middles (for the facing), the ends are capped
        public void Loft(List<Vector3[]> rings, List<Vector3> centres, Vector2 colour, bool capStart = true, bool capEnd = true)
        {
            for (int r = 0; r + 1 < rings.Count; r++)
            {
                Vector3[] a = rings[r], b = rings[r + 1];
                Vector3 inside = (centres[r] + centres[r + 1]) * 0.5f;
                for (int i = 0; i < a.Length; i++)
                {
                    int j = (i + 1) % a.Length;
                    Tri(a[i], a[j], b[j], inside, colour);
                    Tri(a[i], b[j], b[i], inside, colour);
                }
            }
            if (capStart)
                Cap(rings[0], centres[0], centres[0] + (centres[0] - centres[1]).normalized * -0.01f, colour);
            if (capEnd)
            {
                int last = rings.Count - 1;
                Cap(rings[last], centres[last], centres[last] - (centres[last] - centres[last - 1]).normalized * 0.01f, colour);
            }
        }

        private void Cap(Vector3[] ring, Vector3 centre, Vector3 inside, Vector2 colour)
        {
            for (int i = 1; i + 1 < ring.Length; i++)
                Tri(ring[0], ring[i], ring[i + 1], inside, colour);
        }

        //an upright prism along y (the handle, bands)
        public void Prism(float y0, float y1, float r0, float r1, int sides, Vector2 colour, float zShift = 0f)
        {
            var c0 = new Vector3(0f, y0, zShift);
            var c1 = new Vector3(0f, y1, zShift);
            Loft(new List<Vector3[]> { Ring(c0, r0, sides), Ring(c1, r1, sides) }, new List<Vector3> { c0, c1 }, colour);
        }

        //a round bar along a path of points (the bucket's handle, the shears' finger loops)
        public void Tube(List<Vector3> path, float radius, Vector2 colour, int sides = 6)
        {
            var rings = new List<Vector3[]>();
            for (int p = 0; p < path.Count; p++)
            {
                Vector3 along = (path[Mathf.Min(p + 1, path.Count - 1)] - path[Mathf.Max(p - 1, 0)]).normalized;
                Vector3 side = Vector3.Cross(along, Mathf.Abs(along.z) < 0.9f ? Vector3.forward : Vector3.up).normalized;
                Vector3 up = Vector3.Cross(side, along).normalized;
                var ring = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    ring[i] = path[p] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
                }
                rings.Add(ring);
            }
            Loft(rings, path, colour);
        }

        private static Vector3[] Ring(Vector3 c, float r, int sides)
        {
            var ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / sides;
                ring[i] = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            }
            return ring;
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

    //the handle along +y from the origin; the head's working side points to +z, like the hoe's blade
    private static Mesh PickaxeMesh()
    {
        var mb = new MeshBuilder();
        const float top = 0.92f;
        mb.Prism(0f, 0.04f, 0.026f, 0.026f, 8, WoodDark);//the butt
        mb.Prism(0.035f, top + 0.025f, 0.021f, 0.019f, 8, Wood);//the handle
        mb.Prism(0.14f, 0.28f, 0.024f, 0.024f, 8, WoodDark);//the grip wrap
        mb.Prism(top - 0.075f, top - 0.035f, 0.029f, 0.029f, 8, IronDark);//the binding below the head
        //the head: one bar through the handle's top, both ends tapering to points that curve down toward the handle
        const int steps = 7;
        foreach (int side in new[] { 1, -1 })
        {
            var rings = new List<Vector3[]>();
            var centres = new List<Vector3>();
            for (int i = 0; i <= steps; i++)
            {
                float s = (float)i / steps;//0 at the handle, 1 at the point
                float reach = side > 0 ? 0.25f : 0.23f;
                var c = new Vector3(0f, top - 0.085f * s * s, side * reach * s);
                Vector3 next = new Vector3(0f, top - 0.085f * (s + 0.01f) * (s + 0.01f), side * reach * (s + 0.01f));
                Vector3 along = (next - c).normalized;
                Vector3 across = Vector3.right;
                Vector3 up = Vector3.Cross(along, across).normalized * side;
                float w = Mathf.Lerp(0.024f, 0.005f, s);//half width (x)
                float h = Mathf.Lerp(0.034f, 0.004f, Mathf.Pow(s, 0.8f));//half height
                if (i == steps)
                {
                    w = 0.0015f;
                    h = 0.0015f;
                }
                rings.Add(new[] { c + across * w + up * h, c - across * w + up * h, c - across * w - up * h * 0.8f, c + across * w - up * h * 0.8f });
                centres.Add(c);
            }
            mb.Loft(rings.GetRange(0, steps), centres.GetRange(0, steps), Iron, false, false);
            //the bright point
            int tip = steps - 1;
            mb.Loft(new List<Vector3[]> { rings[tip], rings[steps] }, new List<Vector3> { centres[tip], centres[steps] }, Steel, false, true);
        }
        //the eye: a block round the handle where the two halves meet
        mb.Prism(top - 0.04f, top + 0.04f, 0.034f, 0.034f, 6, IronDark);
        return mb.ToMesh("ToolPickaxe");
    }

    private static Mesh AxeMesh()
    {
        var mb = new MeshBuilder();
        const float top = 0.8f;
        mb.Prism(0f, 0.04f, 0.026f, 0.026f, 8, WoodDark);//the butt
        mb.Prism(0.035f, top - 0.002f, 0.021f, 0.019f, 8, Wood);//the handle (its top ends inside the head)
        mb.Prism(0.12f, 0.25f, 0.024f, 0.024f, 8, WoodDark);//the grip wrap
        //the head: a wedge seen from the side, growing taller and thinner toward the edge (+z), with a short poll behind
        float[] z = { -0.055f, -0.03f, 0.03f, 0.08f, 0.13f, 0.165f };
        float[] halfHeight = { 0.032f, 0.04f, 0.042f, 0.06f, 0.085f, 0.1f };
        float[] halfWidth = { 0.026f, 0.03f, 0.03f, 0.02f, 0.009f, 0.004f };
        float[] drop = { 0f, 0f, 0f, 0.01f, 0.025f, 0.035f };//the beard hangs a little lower
        var rings = new List<Vector3[]>();
        var centres = new List<Vector3>();
        for (int i = 0; i < z.Length; i++)
        {
            var c = new Vector3(0f, top - 0.04f - drop[i], z[i]);
            float w = halfWidth[i], h = halfHeight[i];
            rings.Add(new[] { c + new Vector3(w, h, 0f), c + new Vector3(-w, h, 0f), c + new Vector3(-w, -h, 0f), c + new Vector3(w, -h, 0f) });
            centres.Add(c);
        }
        mb.Loft(rings, centres, Iron, true, false);
        //the sharpened edge: from the last ring to a thin line
        var e = new Vector3(0f, top - 0.04f - 0.04f, 0.195f);
        Vector3[] last = rings[rings.Count - 1];
        var edge = new[] { e + new Vector3(0.001f, 0.112f, 0f), e + new Vector3(-0.001f, 0.112f, 0f), e + new Vector3(-0.001f, -0.105f, 0f), e + new Vector3(0.001f, -0.105f, 0f) };
        mb.Loft(new List<Vector3[]> { last, edge }, new List<Vector3> { centres[centres.Count - 1], e }, Steel, false, true);
        //a dark band where the head sits on the handle
        mb.Prism(top - 0.1f, top - 0.075f, 0.027f, 0.027f, 8, IronDark);
        return mb.ToMesh("ToolAxe");
    }

    //the origin is the grip at the top of the bail handle; the pail hangs below it
    private static Mesh BucketMesh()
    {
        var mb = new MeshBuilder();
        const int sides = 12;
        const float rim = -0.13f, bottom = -0.34f, topRadius = 0.13f, bottomRadius = 0.095f, wall = 0.012f;
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides, b = (i + 1) * Mathf.PI * 2f / sides;
            Vector3 da = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), db = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b));
            Vector3 mid = (da + db).normalized;
            var middle = new Vector3(0f, (rim + bottom) * 0.5f, 0f);
            //outside wall, rim, inside wall, and the two floors
            Vector3 oa = da * topRadius + Vector3.up * rim, ob = db * topRadius + Vector3.up * rim;
            Vector3 la = da * bottomRadius + Vector3.up * bottom, lb = db * bottomRadius + Vector3.up * bottom;
            Vector3 ia = oa - da * wall, ib = ob - db * wall;
            Vector3 fa = la - da * wall + Vector3.up * 0.015f, fb = lb - db * wall + Vector3.up * 0.015f;
            mb.Tri(oa, ob, lb, middle, Steel);
            mb.Tri(oa, lb, la, middle, Steel);
            Vector3 under = new Vector3(0f, rim - 0.1f, 0f);
            mb.Tri(oa, ob, ib, under, Iron);
            mb.Tri(oa, ib, ia, under, Iron);
            Vector3 outside = mid * 0.5f + Vector3.up * ((rim + bottom) * 0.5f);
            mb.Tri(ia, ib, fb, outside, IronDark);
            mb.Tri(ia, fb, fa, outside, IronDark);
            mb.Tri(new Vector3(0f, bottom + 0.015f, 0f), fa, fb, new Vector3(0f, bottom, 0f), IronDark);
            mb.Tri(new Vector3(0f, bottom, 0f), la, lb, new Vector3(0f, bottom + 0.1f, 0f), IronDark);
        }
        var bail = new List<Vector3>();
        for (int i = 0; i <= 10; i++)
        {
            float a = Mathf.PI * i / 10f;
            bail.Add(new Vector3(Mathf.Cos(a) * (topRadius - 0.004f), rim - 0.01f + Mathf.Sin(a) * -(rim - 0.01f), 0f));
        }
        mb.Tube(bail, 0.007f, IronDark);
        mb.Tube(new List<Vector3> { new Vector3(-0.04f, 0f, 0f), new Vector3(0.04f, 0f, 0f) }, 0.018f, Wood, 8);//the grip
        return mb.ToMesh("ToolBucket");
    }

    //spring-loaded sheep shears: two blades along +y, joined by a bow at the grip end
    private static Mesh ShearsMesh()
    {
        var mb = new MeshBuilder();
        foreach (int side in new[] { 1, -1 })
        {
            //the blade: a flat wedge from its shoulder to the point
            Vector3[] Section(float y, float inner, float outer, float thick)
            {
                return new[] { new Vector3(side * outer, y, thick), new Vector3(side * inner, y, thick), new Vector3(side * inner, y, -thick), new Vector3(side * outer, y, -thick) };
            }
            var rings = new List<Vector3[]> { Section(0.17f, 0.008f, 0.07f, 0.007f), Section(0.28f, 0.006f, 0.058f, 0.006f), Section(0.42f, 0.004f, 0.01f, 0.003f) };
            var centres = new List<Vector3> { new Vector3(side * 0.039f, 0.17f, 0f), new Vector3(side * 0.032f, 0.28f, 0f), new Vector3(side * 0.007f, 0.42f, 0f) };
            mb.Loft(rings, centres, Steel);
            //the shank back to the bow, with a red grip
            mb.Tube(new List<Vector3> { new Vector3(side * 0.035f, 0.175f, 0f), new Vector3(side * 0.05f, 0.1f, 0f) }, 0.011f, IronDark);
            mb.Tube(new List<Vector3> { new Vector3(side * 0.05f, 0.105f, 0f), new Vector3(side * 0.048f, 0.02f, 0f) }, 0.019f, Red, 8);
        }
        var bow = new List<Vector3>();
        for (int i = 0; i <= 8; i++)
        {
            float a = Mathf.PI + Mathf.PI * i / 8f;
            bow.Add(new Vector3(Mathf.Cos(a) * 0.048f, 0.02f + Mathf.Sin(a) * 0.055f, 0f));
        }
        mb.Tube(bow, 0.011f, IronDark);
        return mb.ToMesh("ToolShears");
    }

    internal static Mesh SaveMesh(Mesh mesh, string name)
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

    // ================================================================== prefabs

    //like Hoe.prefab: an empty root with the HeldTool, the model as a child that holds the grip offset and rotation.
    //The carry pose (on the shoulder) starts from the hoe's
    private static GameObject BuildPrefab(Tool tool, Mesh mesh)
    {
        string path = PrefabDir + "/" + tool.name + ".prefab";
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(path) : new GameObject(tool.name);
        try
        {
            HeldTool held = root.GetComponent<HeldTool>();
            if (held == null)
                held = root.AddComponent<HeldTool>();
            held.toolType = tool.type;
            var hoe = Load<GameObject>(HoePrefabPath).GetComponent<HeldTool>();
            var hoeSo = new SerializedObject(hoe);
            var so = new SerializedObject(held);
            so.FindProperty("popSeconds").floatValue = hoeSo.FindProperty("popSeconds").floatValue;
            so.FindProperty("carryRotation").vector3Value = tool.onShoulder ? hoeSo.FindProperty("carryRotation").vector3Value : Vector3.zero;
            so.FindProperty("carryOffset").vector3Value = tool.onShoulder ? hoeSo.FindProperty("carryOffset").vector3Value : Vector3.zero;
            so.FindProperty("carryArmLift").floatValue = tool.onShoulder ? hoeSo.FindProperty("carryArmLift").floatValue : 0f;
            so.FindProperty("carryHandTurn").floatValue = tool.onShoulder ? hoeSo.FindProperty("carryHandTurn").floatValue : 0f;
            so.FindProperty("carryBlendSeconds").floatValue = hoeSo.FindProperty("carryBlendSeconds").floatValue;
            so.ApplyModifiedPropertiesWithoutUndo();

            string modelName = tool.name + "Model";
            Transform model = root.transform.Find(modelName);
            if (model == null)
            {
                model = new GameObject(modelName).transform;
                model.SetParent(root.transform, false);
            }
            //the hoe's grip: the handle points along the hand's forward, the head's working side down
            model.localPosition = new Vector3(0f, 0f, -tool.gripY);
            model.localRotation = Quaternion.Euler(90f, 0f, 0f);
            model.localScale = Vector3.one;
            MeshFilter mf = model.GetComponent<MeshFilter>();
            if (mf == null)
                mf = model.gameObject.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = model.GetComponent<MeshRenderer>();
            if (mr == null)
                mr = model.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Load<Material>(LowPolyMatPath);
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            if (tool.hangsUpright && model.GetComponent<HangUpright>() == null)
                model.gameObject.AddComponent<HangUpright>();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            if (exists)
                PrefabUtility.UnloadPrefabContents(root);
            else
                Object.DestroyImmediate(root);
        }
        return Load<GameObject>(path);
    }

    // ================================================================== icons

    //rendered from the mesh at a three-quarter angle, the handle low left and the head high right like the painted
    //hoe and sickle icons, with warm light and the icons' dark brown rim; same size and import as IconHoe.png
    private static Sprite BuildIcon(Tool tool, Mesh mesh)
    {
        //the painted icon's own size (the imported texture may be scaled down by the platform's max size)
        byte[] header = File.ReadAllBytes(HoeIconPath);
        int size = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        var go = new GameObject("icon " + tool.name) { hideFlags = HideFlags.HideAndDontSave };
        var model = new GameObject("model") { hideFlags = HideFlags.HideAndDontSave };
        model.transform.SetParent(go.transform, false);
        model.transform.localRotation = Quaternion.Euler(0f, 0f, tool.iconTurn.z) * Quaternion.Euler(tool.iconTurn.x, tool.iconTurn.y, 0f);
        model.transform.localScale = tool.iconStretch;
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterial = Load<Material>(LowPolyMatPath);
        Color[] px;
        int outSize;
        try
        {
            px = RenderModel(go, Quaternion.Euler(14f, 0f, 0f), size, 0.84f, out outSize);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
        px = WarmShade(px, outSize);
        px = AddOutline(px, outSize, outSize / 130f, new Color(0.22f, 0.13f, 0.07f, 1f));

        string path = SpriteDir + "/Icon" + tool.name + ".png";
        var tex = new Texture2D(outSize, outSize, TextureFormat.RGBA32, false, false);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        CopyImportSettings(HoeIconPath, path);
        return Load<Sprite>(path);
    }

    //a soft top-left highlight over the render, like the painted icons' light
    internal static Color[] WarmShade(Color[] px, int size)
    {
        var result = new Color[px.Length];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                Color c = px[i];
                float k = 1f + 0.14f * Mathf.Clamp01(1f - ((float)x / size * 0.6f + (1f - (float)y / size) * 0.6f));
                result[i] = new Color(Mathf.Clamp01(c.r * k * 1.02f), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k * 0.98f), c.a);
            }
        return result;
    }

    internal static void CopyImportSettings(string fromPath, string toPath)
    {
        var from = (TextureImporter)AssetImporter.GetAtPath(fromPath);
        var to = (TextureImporter)AssetImporter.GetAtPath(toPath);
        var settings = new TextureImporterSettings();
        from.ReadTextureSettings(settings);
        to.SetTextureSettings(settings);
        to.textureType = from.textureType;
        to.spriteImportMode = from.spriteImportMode;
        to.spritePixelsPerUnit = from.spritePixelsPerUnit;
        to.textureCompression = from.textureCompression;
        to.compressionQuality = from.compressionQuality;
        to.crunchedCompression = from.crunchedCompression;
        to.maxTextureSize = from.maxTextureSize;
        to.alphaIsTransparency = from.alphaIsTransparency;
        to.SetPlatformTextureSettings(from.GetDefaultPlatformTextureSettings());
        foreach (string platform in new[] { "Standalone", "WebGL", "Android", "iPhone" })
        {
            TextureImporterPlatformSettings p = from.GetPlatformTextureSettings(platform);
            if (p.overridden)
                to.SetPlatformTextureSettings(p);
        }
        to.SaveAndReimport();
    }

    //an orthographic camera looking along 'viewRotation', fitted round the meshes; alpha from a black and a white render
    internal static Color[] RenderModel(GameObject root, Quaternion viewRotation, int size, float fill, out int outSize)
    {
        var pru = new PreviewRenderUtility();
        try
        {
            Camera cam = pru.camera;
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.transform.rotation = viewRotation;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 50f;
            cam.allowMSAA = true;
            pru.lights[0].intensity = 1.35f;
            pru.lights[0].color = new Color(1f, 0.93f, 0.8f);
            pru.lights[0].transform.rotation = viewRotation * Quaternion.Euler(30f, -38f, 0f);
            pru.lights[1].intensity = 0.5f;
            pru.lights[1].color = new Color(0.8f, 0.82f, 0.95f);
            pru.lights[1].transform.rotation = viewRotation * Quaternion.Euler(-20f, 140f, 0f);
            pru.ambientColor = new Color(0.45f, 0.42f, 0.4f);

            GameObject go = Object.Instantiate(root);
            pru.AddSingleGO(go);
            Vector3 min = Vector3.one * 1e9f, max = Vector3.one * -1e9f;
            Matrix4x4 toCam = Matrix4x4.Rotate(Quaternion.Inverse(viewRotation));
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>())
            {
                Matrix4x4 m = toCam * mf.transform.localToWorldMatrix;
                foreach (Vector3 v in mf.sharedMesh.vertices)
                {
                    Vector3 p = m.MultiplyPoint3x4(v);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }
            Vector3 centre = (min + max) * 0.5f;
            cam.orthographicSize = Mathf.Max(max.x - min.x, max.y - min.y) * 0.5f / fill;
            cam.transform.position = viewRotation * new Vector3(centre.x, centre.y, min.z - 5f);

            Color[] black = RenderOnce(pru, Color.black, size, out int w1);
            Color[] white = RenderOnce(pru, Color.white, size, out int w2);
            outSize = Mathf.Min(w1, w2);
            var result = new Color[outSize * outSize];
            for (int y = 0; y < outSize; y++)
                for (int x = 0; x < outSize; x++)
                {
                    Color b = black[y * w1 + x], wh = white[y * w2 + x];
                    float a = Mathf.Clamp01(1f - ((wh.r - b.r) + (wh.g - b.g) + (wh.b - b.b)) / 3f);
                    result[y * outSize + x] = a > 0.004f ? new Color(Mathf.Clamp01(b.r / a), Mathf.Clamp01(b.g / a), Mathf.Clamp01(b.b / a), a) : new Color(0f, 0f, 0f, 0f);
                }
            return result;
        }
        finally
        {
            pru.Cleanup();
        }
    }

    private static Color[] RenderOnce(PreviewRenderUtility pru, Color background, int size, out int width)
    {
        pru.camera.backgroundColor = background;
        pru.BeginStaticPreview(new Rect(0, 0, size, size));
        pru.Render(true);
        Texture2D tex = pru.EndStaticPreview();
        width = Mathf.Min(tex.width, tex.height);
        Color[] px = tex.GetPixels(0, 0, width, width);
        Object.DestroyImmediate(tex);
        return px;
    }

    //a dark rim round the shape, the alpha grown by 'radius' pixels under the picture
    internal static Color[] AddOutline(Color[] px, int size, float radius, Color color)
    {
        int r = Mathf.CeilToInt(radius) + 1;
        var solid = new bool[px.Length];
        for (int i = 0; i < px.Length; i++)
            solid[i] = px[i].a >= 0.5f;
        //distance to the nearest solid pixel, only where it can matter
        var result = new Color[px.Length];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                Color top = px[i];
                float rim = 1f;
                if (top.a < 0.999f)
                {
                    float best = 1e9f;
                    for (int dy = -r; dy <= r && best > 0f; dy++)
                    {
                        int yy = y + dy;
                        if (yy < 0 || yy >= size)
                            continue;
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int xx = x + dx;
                            if (xx < 0 || xx >= size || !solid[yy * size + xx])
                                continue;
                            float d = dx * dx + dy * dy;
                            if (d < best)
                                best = d;
                        }
                    }
                    rim = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(best));
                }
                float oa = top.a + rim * (1f - top.a);
                if (oa < 1e-4f)
                {
                    result[i] = new Color(0f, 0f, 0f, 0f);
                    continue;
                }
                float k = rim * (1f - top.a);
                result[i] = new Color((top.r * top.a + color.r * k) / oa, (top.g * top.a + color.g * k) / oa, (top.b * top.a + color.b * k) / oa, oa);
            }
        return result;
    }

    // ================================================================== bag items

    private static InventoryItemData BuildItem(Tool tool, Sprite icon)
    {
        string path = ItemDir + "/" + tool.name + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<InventoryItemData>(path);
        if (item == null)
        {
            item = ScriptableObject.CreateInstance<InventoryItemData>();
            AssetDatabase.CreateAsset(item, path);
        }
        item.itemName = tool.name;
        item.buyPrice = ToolPrice;
        item.sellPrice = 0;
        item.itemType = ItemType.tool;
        item.interactionType = InteractionType.usetool;
        item.stackable = false;
        item.itemSprite = icon;
        item.handlingSound = Load<AudioClip>("Assets/Game/Audio/Inventory/" + tool.name + ".wav");
        EditorUtility.SetDirty(item);
        return item;
    }

    // ================================================================== the farmer's Swing and Chop clips

    private static readonly string[] Bones =
    {
        "Farmer/Body", "Farmer/Body/Head", "Farmer/Body/ArmLeft", "Farmer/Body/ArmRight", "Farmer/Body/ArmRight/HandRight",
        "Farmer/LegLeft", "Farmer/LegRight",
    };
    private const float BodyHeight = 0.42f;//Farmer/Body's local height in every clip

    //key poses (time, euler angles per bone, body height); between them the pose eases in and out
    private struct Key
    {
        public float t;
        public Vector3 body, head, armL, armR, hand, legL, legR;
        public float drop;//how far the body dips
    }

    private static Dictionary<string, Vector3> Sample(Key[] keys, float t)
    {
        int k = 0;
        while (k + 2 < keys.Length && t > keys[k + 1].t)
            k++;
        Key a = keys[k], b = keys[k + 1];
        float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.t, b.t, t));
        return new Dictionary<string, Vector3>
        {
            { Bones[0], Vector3.Lerp(a.body, b.body, s) },
            { Bones[1], Vector3.Lerp(a.head, b.head, s) },
            { Bones[2], Vector3.Lerp(a.armL, b.armL, s) },
            { Bones[3], Vector3.Lerp(a.armR, b.armR, s) },
            { Bones[4], Vector3.Lerp(a.hand, b.hand, s) },
            { Bones[5], Vector3.Lerp(a.legL, b.legL, s) },
            { Bones[6], Vector3.Lerp(a.legR, b.legR, s) },
            { "drop", new Vector3(0f, Mathf.Lerp(a.drop, b.drop, s), 0f) },
        };
    }

    private static readonly Vector3 RestArmL = new Vector3(0f, 0f, -6f), RestArmR = new Vector3(0f, 0f, 6f), RestHand = new Vector3(-60f, 0f, 0f);

    //the pickaxe: both hands lift it high over the head (leaning back), a fast downward strike at the ground in front
    //(hit at half time), a small bounce back off the rock, then back to the ready pose
    private static readonly Key[] SwingKeys =
    {
        new Key { t = 0f, armL = RestArmL, armR = RestArmR, hand = RestHand },
        new Key { t = 0.3f, body = new Vector3(-12f, 0f, 0f), head = new Vector3(-12f, 0f, 0f), armL = new Vector3(-168f, 0f, -14f), armR = new Vector3(-168f, 0f, 14f), hand = new Vector3(-25f, 0f, 0f), legL = new Vector3(-12f, 0f, 0f), legR = new Vector3(8f, 0f, 0f) },
        new Key { t = 0.36f, body = new Vector3(-14f, 0f, 0f), head = new Vector3(-12f, 0f, 0f), armL = new Vector3(-174f, 0f, -14f), armR = new Vector3(-174f, 0f, 14f), hand = new Vector3(-30f, 0f, 0f), legL = new Vector3(-12f, 0f, 0f), legR = new Vector3(8f, 0f, 0f) },
        new Key { t = 0.5f, body = new Vector3(30f, 0f, 0f), head = new Vector3(16f, 0f, 0f), armL = new Vector3(-48f, 0f, -14f), armR = new Vector3(-48f, 0f, 14f), hand = new Vector3(35f, 0f, 0f), legL = new Vector3(-16f, 0f, 0f), legR = new Vector3(10f, 0f, 0f), drop = 0.035f },
        new Key { t = 0.6f, body = new Vector3(20f, 0f, 0f), head = new Vector3(10f, 0f, 0f), armL = new Vector3(-72f, 0f, -12f), armR = new Vector3(-72f, 0f, 12f), hand = new Vector3(5f, 0f, 0f), legL = new Vector3(-14f, 0f, 0f), legR = new Vector3(9f, 0f, 0f), drop = 0.02f },
        new Key { t = 0.78f, body = new Vector3(8f, 0f, 0f), head = new Vector3(4f, 0f, 0f), armL = new Vector3(-30f, 0f, -8f), armR = new Vector3(-30f, 0f, 8f), hand = new Vector3(-30f, 0f, 0f), legL = new Vector3(-6f, 0f, 0f), legR = new Vector3(4f, 0f, 0f) },
        new Key { t = 1f, armL = RestArmL, armR = RestArmR, hand = RestHand },
    };

    //(the hand's x angle plus the arm's sets the handle's pitch; its z angle rolls the axe so the blade leads the swing)
    //the axe: the body winds up to the right with the axe back over the right shoulder, then swings it flat across
    //at waist-to-chest height into a trunk in front (hit at half time), a small recoil, then back to the ready pose
    private static readonly Key[] ChopKeys =
    {
        new Key { t = 0f, armL = RestArmL, armR = RestArmR, hand = RestHand },
        new Key { t = 0.32f, body = new Vector3(-4f, 50f, 0f), head = new Vector3(0f, -38f, 0f), armL = new Vector3(-80f, 55f, 0f), armR = new Vector3(-85f, 60f, 0f), hand = new Vector3(-60f, 0f, -90f), legL = new Vector3(-10f, 0f, 0f), legR = new Vector3(8f, 0f, 0f) },
        new Key { t = 0.38f, body = new Vector3(-4f, 56f, 0f), head = new Vector3(0f, -42f, 0f), armL = new Vector3(-82f, 62f, 0f), armR = new Vector3(-88f, 66f, 0f), hand = new Vector3(-65f, 0f, -90f), legL = new Vector3(-10f, 0f, 0f), legR = new Vector3(8f, 0f, 0f) },
        new Key { t = 0.5f, body = new Vector3(8f, -22f, 0f), head = new Vector3(2f, 18f, 0f), armL = new Vector3(-78f, -18f, 0f), armR = new Vector3(-80f, -12f, 0f), hand = new Vector3(75f, 0f, -90f), legL = new Vector3(-12f, 0f, 0f), legR = new Vector3(10f, 0f, 0f), drop = 0.02f },
        new Key { t = 0.6f, body = new Vector3(6f, -14f, 0f), head = new Vector3(2f, 12f, 0f), armL = new Vector3(-74f, -6f, 0f), armR = new Vector3(-76f, -2f, 0f), hand = new Vector3(68f, 0f, -90f), legL = new Vector3(-12f, 0f, 0f), legR = new Vector3(9f, 0f, 0f), drop = 0.015f },
        new Key { t = 0.8f, body = new Vector3(3f, -5f, 0f), head = new Vector3(1f, 4f, 0f), armL = new Vector3(-35f, 0f, -4f), armR = new Vector3(-35f, 0f, 4f), hand = new Vector3(-20f, 0f, -40f), legL = new Vector3(-5f, 0f, 0f), legR = new Vector3(4f, 0f, 0f) },
        new Key { t = 1f, armL = RestArmL, armR = RestArmR, hand = RestHand },
    };

    //milking: the farmer crouches with the bucket low in front and pulls with each hand in turn, then stands up
    private static readonly Key[] MilkKeys =
    {
        new Key { t = 0f, armL = RestArmL, armR = RestArmR, hand = RestHand },
        MilkKey(0.14f, -62f, -40f),
        MilkKey(0.28f, -40f, -62f),
        MilkKey(0.42f, -62f, -40f),
        MilkKey(0.56f, -40f, -62f),
        MilkKey(0.7f, -62f, -40f),
        MilkKey(0.84f, -40f, -62f),
        new Key { t = 1f, armL = RestArmL, armR = RestArmR, hand = RestHand },
    };

    private static Key MilkKey(float t, float left, float right)
    {
        return new Key { t = t, body = new Vector3(26f, 0f, 0f), head = new Vector3(8f, 0f, 0f), armL = new Vector3(left, 0f, -10f), armR = new Vector3(right, 0f, 10f), hand = new Vector3(-30f, 0f, 0f), legL = new Vector3(-34f, 0f, 0f), legR = new Vector3(22f, 0f, 0f), drop = 0.12f };
    }

    //shearing: bent over, the left hand steadies the sheep while the right works the shears in quick strokes
    private static readonly Key[] ShearKeys =
    {
        new Key { t = 0f, armL = RestArmL, armR = RestArmR, hand = RestHand },
        ShearKey(0.16f, -75f, 12f),
        ShearKey(0.3f, -50f, -14f),
        ShearKey(0.44f, -78f, 12f),
        ShearKey(0.58f, -52f, -14f),
        ShearKey(0.72f, -80f, 10f),
        ShearKey(0.86f, -55f, -8f),
        new Key { t = 1f, armL = RestArmL, armR = RestArmR, hand = RestHand },
    };

    private static Key ShearKey(float t, float reach, float turn)
    {
        return new Key { t = t, body = new Vector3(22f, turn * 0.4f, 0f), head = new Vector3(8f, 0f, 0f), armL = new Vector3(-58f, 0f, -8f), armR = new Vector3(reach, turn, 8f), hand = new Vector3(-10f, 0f, 0f), legL = new Vector3(-24f, 0f, 0f), legR = new Vector3(14f, 0f, 0f), drop = 0.08f };
    }

    private static Dictionary<string, Vector3> MilkPose(float t) { return Sample(MilkKeys, t); }
    private static Dictionary<string, Vector3> ShearPose(float t) { return Sample(ShearKeys, t); }
    private static Dictionary<string, Vector3> SwingPose(float t) { return Sample(SwingKeys, t); }
    private static Dictionary<string, Vector3> ChopPose(float t) { return Sample(ChopKeys, t); }

    //sampled at 30 frames a second over one second, like the Till clip (the ActionSpeed parameter fits it to the action)
    private static void BuildClip(Tool tool)
    {
        string path = AnimDir + "/" + tool.clip + ".anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip { name = tool.clip };
            AssetDatabase.CreateAsset(clip, path);
        }
        clip.ClearCurves();
        clip.frameRate = 30f;
        const int frames = 30;
        foreach (string bone in Bones)
        {
            var curves = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
            Quaternion previous = Quaternion.identity;
            for (int f = 0; f <= frames; f++)
            {
                float t = (float)f / frames;
                Quaternion q = Quaternion.Euler(tool.pose(t)[bone]);
                if (f > 0 && Quaternion.Dot(q, previous) < 0f)
                    q = new Quaternion(-q.x, -q.y, -q.z, -q.w);//no flips between keys
                previous = q;
                curves[0].AddKey(t, q.x);
                curves[1].AddKey(t, q.y);
                curves[2].AddKey(t, q.z);
                curves[3].AddKey(t, q.w);
            }
            string[] props = { "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w" };
            for (int c = 0; c < 4; c++)
            {
                Smooth(curves[c]);
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(bone, typeof(Transform), props[c]), curves[c]);
            }
        }
        var bodyY = new AnimationCurve();
        for (int f = 0; f <= frames; f++)
        {
            float t = (float)f / frames;
            bodyY.AddKey(t, BodyHeight - tool.pose(t)["drop"].y);
        }
        Smooth(bodyY);
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(Bones[0], typeof(Transform), "m_LocalPosition.x"), AnimationCurve.Constant(0f, 1f, 0f));
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(Bones[0], typeof(Transform), "m_LocalPosition.y"), bodyY);
        AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(Bones[0], typeof(Transform), "m_LocalPosition.z"), AnimationCurve.Constant(0f, 1f, 0f));
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        EditorUtility.SetDirty(clip);
    }

    private static void Smooth(AnimationCurve curve)
    {
        for (int i = 0; i < curve.length; i++)
            AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
        for (int i = 0; i < curve.length; i++)
            AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
    }

    //Swing and Chop states in the Interact sub-state machine, entered on their own State value like Till, Water,
    //Plant and Harvest; Idle and Walk go into Interact for them too (their State values come after Fishing)
    private static string BuildController()
    {
        var controller = Load<AnimatorController>(ControllerPath);
        AnimatorStateMachine root = controller.layers[0].stateMachine;
        AnimatorStateMachine interact = root.stateMachines.First(s => s.stateMachine.name == "Interact").stateMachine;
        AnimatorState till = interact.states.First(s => s.state.name == "Till").state;
        AnimatorStateTransition tillExit = till.transitions[0];
        var log = new List<string>();
        int row = 0;
        foreach (Tool tool in Tools)
        {
            int value = (int)tool.action;
            AnimatorState state = interact.states.Select(s => s.state).FirstOrDefault(s => s.name == tool.state);
            if (state == null)
            {
                state = interact.AddState(tool.state, new Vector3(320f, 360f + 80f * row, 0f));
                log.Add(tool.state + " state added");
            }
            row++;
            state.motion = Load<AnimationClip>(AnimDir + "/" + tool.clip + ".anim");
            state.speed = till.speed;
            state.speedParameterActive = true;
            state.speedParameter = till.speedParameter;
            state.writeDefaultValues = till.writeDefaultValues;
            if (state.transitions.Length == 0)
            {
                AnimatorStateTransition exit = state.AddExitTransition();
                exit.AddCondition(AnimatorConditionMode.NotEqual, value, "State");
                exit.hasExitTime = false;
                exit.hasFixedDuration = true;
                exit.duration = tillExit.duration;
                exit.interruptionSource = tillExit.interruptionSource;
            }
            if (!interact.entryTransitions.Any(t => t.destinationState == state))
            {
                AnimatorTransition entry = interact.AddEntryTransition(state);
                entry.AddCondition(AnimatorConditionMode.Equals, value, "State");
            }
            foreach (AnimatorState from in root.states.Select(s => s.state).Where(s => s.name == "Idle" || s.name == "Walk"))
            {
                bool has = from.transitions.Any(t => t.destinationStateMachine == interact
                    && t.conditions.Any(c => c.mode == AnimatorConditionMode.Equals && Mathf.Approximately(c.threshold, value)));
                if (has)
                    continue;
                AnimatorStateTransition model = from.transitions.First(t => t.destinationStateMachine == interact);
                AnimatorStateTransition into = from.AddTransition(interact);
                into.AddCondition(AnimatorConditionMode.Equals, value, "State");
                into.hasExitTime = false;
                into.hasFixedDuration = true;
                into.duration = model.duration;
                into.interruptionSource = model.interruptionSource;
                log.Add(from.name + " -> Interact on " + tool.action);
            }
        }
        EditorUtility.SetDirty(controller);
        return "controller: " + (log.Count > 0 ? string.Join(", ", log) : "checked");
    }

    // ================================================================== the shop

    private static string WireShop()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ShopPrefabPath);
        try
        {
            var log = new List<string>();
            StoreControl store = root.GetComponentInChildren<StoreControl>(true);
            Transform rows = root.transform.Find("Scroll View/Viewport/StoreRows");
            var made = new List<StoreItemRow>();
            foreach (Tool tool in Tools)
            {
                string name = "Row - " + tool.name;
                Transform t = rows.Find(name);
                if (t == null)
                {
                    t = Object.Instantiate(rows.Find("Row - Speed Boots").gameObject, rows).transform;
                    t.name = name;
                    log.Add(name + " added");
                }
                t.SetSiblingIndex(rows.Find(tool.rowAfter).GetSiblingIndex() + 1);
                StoreItemRow row = t.GetComponent<StoreItemRow>();
                var so = new SerializedObject(row);
                so.FindProperty("kind").enumValueIndex = (int)tool.rowKind;
                so.FindProperty(tool.priceField).intValue = ToolPrice;
                so.FindProperty("store").objectReferenceValue = store;
                so.ApplyModifiedPropertiesWithoutUndo();
                t.Find("Icon").GetComponent<Image>().sprite = Load<Sprite>(SpriteDir + "/Icon" + tool.name + ".png");
                TMP_Text label = t.Find("Name").GetComponent<TMP_Text>();
                label.text = tool.name;
                var action = (Button)so.FindProperty("actionButton").objectReferenceValue;
                action.gameObject.name = "Buy " + tool.name;
                TMP_Text actionLabel = action.GetComponentInChildren<TMP_Text>(true);
                actionLabel.gameObject.name = "Buy " + tool.name + "Text";
                actionLabel.text = "Buy";
                //the button calls this row only, never the boots row it was copied from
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

    // ================================================================== scenes and prefabs

    //every ToolManager that has the fishing rod gets the two tools, every FarmBag that has the rod item gets the two items
    private static string WireScenesAndPrefabs()
    {
        var log = new List<string>();
        var nonZero = new System.Text.RegularExpressions.Regex(@"fishingRod(Prefab|Item): \{fileID: [1-9]");
        string[] files = Directory.GetFiles(ScenesRoot, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".unity") || f.EndsWith(".prefab")).Select(f => f.Replace('\\', '/')).ToArray();
        foreach (string file in files)
        {
            if (!nonZero.IsMatch(File.ReadAllText(file)))
                continue;
            if (file.EndsWith(".prefab"))
            {
                GameObject root = PrefabUtility.LoadPrefabContents(file);
                try
                {
                    if (WireObjects(root.GetComponentsInChildren<ToolManager>(true), root.GetComponentsInChildren<FarmBag>(true)))
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, file);
                        log.Add(Path.GetFileName(file) + " wired");
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
                continue;
            }
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.GetSceneByPath(file);
            bool wasOpen = scene.IsValid() && scene.isLoaded;
            if (!wasOpen)
                scene = EditorSceneManager.OpenScene(file, OpenSceneMode.Additive);
            var managers = new List<ToolManager>();
            var bags = new List<FarmBag>();
            foreach (GameObject go in scene.GetRootGameObjects())
            {
                managers.AddRange(go.GetComponentsInChildren<ToolManager>(true));
                bags.AddRange(go.GetComponentsInChildren<FarmBag>(true));
            }
            if (WireObjects(managers.ToArray(), bags.ToArray()))
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                log.Add(scene.name + " wired");
            }
            if (!wasOpen && EditorSceneManager.sceneCount > 1)
                EditorSceneManager.CloseScene(scene, true);
        }
        return "wiring: " + (log.Count > 0 ? string.Join(", ", log) : "checked");
    }

    private static bool WireObjects(ToolManager[] managers, FarmBag[] bags)
    {
        bool changed = false;
        foreach (ToolManager manager in managers)
        {
            var so = new SerializedObject(manager);
            if (so.FindProperty("fishingRodPrefab").objectReferenceValue == null)
                continue;
            foreach (Tool tool in Tools)
                changed |= SetRef(so, tool.prefabField, Load<GameObject>(PrefabDir + "/" + tool.name + ".prefab"));
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (FarmBag bag in bags)
        {
            if (!PrefabUtility.IsPartOfPrefabAsset(bag) && PrefabUtility.IsPartOfPrefabInstance(bag))
                continue;//a Bag.prefab instance in a scene gets the items from the prefab itself
            var so = new SerializedObject(bag);
            if (so.FindProperty("fishingRodItem").objectReferenceValue == null)
                continue;
            foreach (Tool tool in Tools)
                changed |= SetRef(so, tool.itemField, Load<InventoryItemData>(ItemDir + "/" + tool.name + ".asset"));
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        return changed;
    }

    private static bool SetRef(SerializedObject so, string field, Object value)
    {
        SerializedProperty p = so.FindProperty(field);
        if (p.objectReferenceValue == value)
            return false;
        p.objectReferenceValue = value;
        return true;
    }

    // ================================================================== a check of everything above

    public static string Verify()
    {
        var problems = new List<string>();
        void Need(bool ok, string what) { if (!ok) problems.Add(what); }
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        AnimatorStateMachine interact = controller.layers[0].stateMachine.stateMachines.First(s => s.stateMachine.name == "Interact").stateMachine;
        foreach (Tool tool in Tools)
        {
            Need(AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "/Tool" + tool.name + ".asset") != null, "mesh Tool" + tool.name);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + tool.name + ".prefab");
            Need(prefab != null && prefab.GetComponent<HeldTool>() != null && prefab.GetComponent<HeldTool>().toolType == tool.type, tool.name + ".prefab HeldTool");
            Need(prefab != null && prefab.transform.Find(tool.name + "Model") != null, tool.name + "Model child");
            var item = AssetDatabase.LoadAssetAtPath<InventoryItemData>(ItemDir + "/" + tool.name + ".asset");
            Need(item != null && item.itemSprite != null && item.buyPrice == ToolPrice && !item.stackable, tool.name + " item");
            Need(interact.states.Any(s => s.state.name == tool.state && s.state.motion != null), tool.state + " state");
        }
        GameObject shop = AssetDatabase.LoadAssetAtPath<GameObject>(ShopPrefabPath);
        StoreControl store = shop.GetComponentInChildren<StoreControl>(true);
        foreach (Tool tool in Tools)
            Need(store.Rows.Any(r => r != null && r.GetKind() == tool.rowKind), "StoreControl.rows has " + tool.rowKind);
        return string.Join(", ", problems);
    }
}
