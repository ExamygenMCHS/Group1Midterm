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
using MeshBuilder = ToolShopBuilder.MeshBuilder;
using Object = UnityEngine.Object;

//everything the farm animals need beyond the pen itself: milk, wool and eggs (models, icons, bag items, the trader's
//sell rows), the animal data, the shorn sheep, milking and shearing on the prefabs, the egg lying on the ground, the
//feeding trough and the herd on The Farm. Run after the animal pen builder (which runs it itself); running it again
//updates everything in place.
public static class FarmAnimalsBuilder
{
    private const string ScenePath = "Assets/Game/Scenes/The Farm.unity";
    private const string PrefabFolder = "Assets/Game/Prefabs/Animals";
    private const string ArtFolder = "Assets/Game/Art/Animals";
    private const string DataFolder = "Assets/Game/Data/Animals";
    private const string ItemFolder = "Assets/Game/Data/Items/Farm";
    private const string SpriteFolder = "Assets/Game/Art/Sprites";
    private const string MeshFolder = "Assets/Game/Art/Meshes";
    private const string PlantFolder = "Assets/Game/Data/Plants";
    private const string ShopPrefabPath = "Assets/Game/Prefabs/Trader/TraderShopCanvas.prefab";
    private const string LowPolyMatPath = "Assets/Game/Art/Materials/LowPoly.mat";
    private const string HoeIconPath = SpriteFolder + "/IconHoe.png";

    //inside the north fence, east of the gate: the farmer can fill it from outside
    private static readonly Vector3 TroughSpot = new Vector3(11f, 0f, -2.38f);
    private static readonly int[] FleecePieces = { 8, 19, 22, 23 };//SheepWhite<n>: rump, neck, chest, belly

    //palette cells
    private static Vector2 Wood { get { return ToolShopBuilder.Wood; } }
    private static Vector2 WoodDark { get { return ToolShopBuilder.WoodDark; } }
    private static readonly Vector2 White = ToolShopBuilder.Cell(0, 4);
    private static readonly Vector2 Cream = ToolShopBuilder.Cell(10, 0);
    private static readonly Vector2 Ivory = ToolShopBuilder.Cell(8, 1);
    private static readonly Vector2 Shell = ToolShopBuilder.Cell(0, 3);
    private static readonly Vector2 Blue = ToolShopBuilder.Cell(9, 1);
    private static readonly Vector2 Straw = ToolShopBuilder.Cell(1, 3);
    private static readonly Vector2 Leaf = ToolShopBuilder.Cell(2, 0);
    private static readonly Vector2 Gold = ToolShopBuilder.Cell(11, 4);

    [MenuItem("Farm Game/Build Farm Animals")]
    public static void BuildMenu()
    {
        Debug.Log(Build());
    }

    public static string Build()
    {
        EnsureFolder(DataFolder);
        EnsureFolder(ArtFolder);
        ResourceData milk = Product("Milk", 15, MilkMesh(), new Vector3(0f, 20f, -18f));
        ResourceData wool = Product("Wool", 35, WoolMesh(), new Vector3(0f, 20f, 0f));
        ResourceData egg = Product("Egg", 10, EggMesh(), new Vector3(0f, 0f, -25f));

        AnimalData cow = Kind("Cow", FarmAnimal.Species.Cow, "Wheat", 2, milk, 1);
        AnimalData sheep = Kind("Sheep", FarmAnimal.Species.Sheep, "Cabbage", 1, wool, 3);
        AnimalData chicken = Kind("Chicken", FarmAnimal.Species.Chicken, "Corn", 1, egg, 1);

        AddProduce("Cow", ToolManager.ToolType.Bucket, PlayerStateControl.PlayerState.Milking);
        AddProduce("Sheep", ToolManager.ToolType.Shears, PlayerStateControl.PlayerState.Shearing);
        EggPrefab(egg);
        WireScene(new[] { cow, sheep, chicken });
        string shop = WireShop(new[] { milk, wool, egg });
        AssetDatabase.SaveAssets();
        return "Farm animals build: " + shop;
    }

    //================================================================== models

    private static Mesh MilkMesh()
    {
        var mb = new MeshBuilder();
        mb.Prism(0f, 0.2f, 0.075f, 0.075f, 10, White);//the bottle, full
        mb.Prism(0.2f, 0.26f, 0.075f, 0.038f, 10, White);//the shoulder
        mb.Prism(0.26f, 0.31f, 0.038f, 0.038f, 10, Ivory);
        mb.Prism(0.31f, 0.34f, 0.046f, 0.046f, 10, Blue);//the cap
        mb.Prism(0.07f, 0.14f, 0.077f, 0.077f, 10, Blue);//the label
        return mb.ToMesh("ProductMilk");
    }

    private static Mesh WoolMesh()
    {
        var mb = new MeshBuilder();
        Puff(mb, new Vector3(0f, 0.09f, 0f), new Vector3(0.12f, 0.09f, 0.1f), Cream);
        Puff(mb, new Vector3(-0.1f, 0.08f, 0.02f), new Vector3(0.08f, 0.075f, 0.075f), Ivory);
        Puff(mb, new Vector3(0.1f, 0.075f, -0.01f), new Vector3(0.085f, 0.07f, 0.08f), Ivory);
        Puff(mb, new Vector3(-0.03f, 0.17f, -0.01f), new Vector3(0.085f, 0.065f, 0.075f), Ivory);
        Puff(mb, new Vector3(0.06f, 0.155f, 0.02f), new Vector3(0.065f, 0.055f, 0.065f), Cream);
        Puff(mb, new Vector3(0.01f, 0.075f, 0.075f), new Vector3(0.075f, 0.065f, 0.06f), Ivory);
        return mb.ToMesh("ProductWool");
    }

    private static Mesh EggMesh()
    {
        var mb = new MeshBuilder();
        //narrower toward the top, standing on its blunt end
        float[] y = { 0f, 0.012f, 0.04f, 0.075f, 0.108f, 0.132f, 0.145f };
        float[] r = { 0.012f, 0.036f, 0.054f, 0.056f, 0.044f, 0.025f, 0.006f };
        Turned(mb, Vector3.zero, y, r, 10, Shell);
        return mb.ToMesh("ProductEgg");
    }

    private static Mesh TroughMesh()
    {
        var mb = new MeshBuilder();
        const float w = 2.2f, d = 0.42f;
        foreach (float x in new[] { -w * 0.5f + 0.12f, w * 0.5f - 0.12f })//the two stands
            Box(mb, new Vector3(x, 0.09f, 0f), new Vector3(0.1f, 0.18f, d + 0.06f), WoodDark);
        Box(mb, new Vector3(0f, 0.2f, 0f), new Vector3(w, 0.05f, d), Wood);//floor
        foreach (float z in new[] { -d * 0.5f + 0.025f, d * 0.5f - 0.025f })
            Box(mb, new Vector3(0f, 0.3f, z), new Vector3(w, 0.18f, 0.05f), Wood);
        foreach (float x in new[] { -w * 0.5f + 0.025f, -0.36f, 0.36f, w * 0.5f - 0.025f })//ends and dividers
            Box(mb, new Vector3(x, 0.31f, 0f), new Vector3(0.055f, 0.2f, d + 0.01f), WoodDark);
        return mb.ToMesh("Trough");
    }

    //a heap of food in one compartment of the trough
    private static Mesh PileMesh(string name, Vector2 colour, float x)
    {
        var mb = new MeshBuilder();
        var random = new System.Random(name.GetHashCode());
        for (int i = 0; i < 14; i++)
        {
            float dx = (float)random.NextDouble() * 0.5f - 0.25f, dz = (float)random.NextDouble() * 0.22f - 0.11f;
            float height = 0.27f + 0.07f * (1f - Mathf.Abs(dx) / 0.3f) + (float)random.NextDouble() * 0.03f;
            float size = 0.055f + (float)random.NextDouble() * 0.02f;
            Puff(mb, new Vector3(x + dx, height, dz), new Vector3(size, size * 0.8f, size), colour);
        }
        return mb.ToMesh(name);
    }

    internal static void Box(MeshBuilder mb, Vector3 centre, Vector3 size, Vector2 colour)
    {
        Vector3 h = size * 0.5f;
        Vector3[] Face(float y)
        {
            return new[] { centre + new Vector3(h.x, y, h.z), centre + new Vector3(-h.x, y, h.z), centre + new Vector3(-h.x, y, -h.z), centre + new Vector3(h.x, y, -h.z) };
        }
        mb.Loft(new List<Vector3[]> { Face(-h.y), Face(h.y) }, new List<Vector3> { centre - Vector3.up * h.y, centre + Vector3.up * h.y }, colour);
    }

    //rings turned round the upright axis: height and radius of each
    private static void Turned(MeshBuilder mb, Vector3 foot, float[] y, float[] r, int sides, Vector2 colour)
    {
        var rings = new List<Vector3[]>();
        var centres = new List<Vector3>();
        for (int i = 0; i < y.Length; i++)
        {
            var ring = new Vector3[sides];
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.PI * 2f / sides;
                ring[s] = foot + new Vector3(Mathf.Cos(a) * r[i], y[i], Mathf.Sin(a) * r[i]);
            }
            rings.Add(ring);
            centres.Add(foot + Vector3.up * y[i]);
        }
        mb.Loft(rings, centres, colour);
    }

    //a faceted lump
    private static void Puff(MeshBuilder mb, Vector3 centre, Vector3 radii, Vector2 colour)
    {
        const int sides = 7;
        float[] at = { -1f, -0.7f, 0f, 0.7f, 1f };
        var rings = new List<Vector3[]>();
        var centres = new List<Vector3>();
        for (int i = 0; i < at.Length; i++)
        {
            float width = Mathf.Max(0.12f, Mathf.Sqrt(Mathf.Max(0f, 1f - at[i] * at[i])));
            var ring = new Vector3[sides];
            for (int s = 0; s < sides; s++)
            {
                float a = (s + 0.5f * (i % 2)) * Mathf.PI * 2f / sides;
                ring[s] = centre + new Vector3(Mathf.Cos(a) * radii.x * width, at[i] * radii.y, Mathf.Sin(a) * radii.z * width);
            }
            rings.Add(ring);
            centres.Add(centre + Vector3.up * at[i] * radii.y);
        }
        mb.Loft(rings, centres, colour);
    }

    //================================================================== products

    private static ResourceData Product(string name, int price, Mesh shape, Vector3 iconTurn)
    {
        Mesh mesh = ToolShopBuilder.SaveMesh(shape, "Product" + name);
        Sprite icon = Icon(name, mesh, iconTurn);

        string itemPath = ItemFolder + "/" + name + ".asset";
        var item = AssetDatabase.LoadAssetAtPath<InventoryItemData>(itemPath);
        if (item == null)
        {
            item = Object.Instantiate(Load<InventoryItemData>(ItemFolder + "/Wood.asset"));//stacks like wood does
            AssetDatabase.CreateAsset(item, itemPath);
        }
        item.name = name;
        item.itemName = name;
        item.sellPrice = price;
        item.itemSprite = icon;
        item.handlingSound = Load<AudioClip>("Assets/Game/Audio/Inventory/" + name + ".wav");
        EditorUtility.SetDirty(item);

        string path = DataFolder + "/" + name + ".asset";
        var resource = AssetDatabase.LoadAssetAtPath<ResourceData>(path);
        if (resource == null)
        {
            resource = ScriptableObject.CreateInstance<ResourceData>();
            AssetDatabase.CreateAsset(resource, path);
            resource.sellPrice = price;
        }
        resource.displayName = name;
        resource.item = item;
        EditorUtility.SetDirty(resource);
        return resource;
    }

    private static Sprite Icon(string name, Mesh mesh, Vector3 turn)
    {
        byte[] header = File.ReadAllBytes(HoeIconPath);
        int size = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        var go = new GameObject("icon " + name) { hideFlags = HideFlags.HideAndDontSave };
        var model = new GameObject("model") { hideFlags = HideFlags.HideAndDontSave };
        model.transform.SetParent(go.transform, false);
        model.transform.localRotation = Quaternion.Euler(0f, 0f, turn.z) * Quaternion.Euler(turn.x, turn.y, 0f);
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterial = Load<Material>(LowPolyMatPath);
        Color[] px;
        int outSize;
        try
        {
            px = ToolShopBuilder.RenderModel(go, Quaternion.Euler(18f, 0f, 0f), size, 0.8f, out outSize);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
        px = ToolShopBuilder.WarmShade(px, outSize);
        px = ToolShopBuilder.AddOutline(px, outSize, outSize / 130f, new Color(0.22f, 0.13f, 0.07f, 1f));
        string path = SpriteFolder + "/Icon" + name + ".png";
        var tex = new Texture2D(outSize, outSize, TextureFormat.RGBA32, false, false);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        ToolShopBuilder.CopyImportSettings(HoeIconPath, path);
        return Load<Sprite>(path);
    }

    //================================================================== animals

    private static AnimalData Kind(string name, FarmAnimal.Species species, string food, int foodPerBirth, ResourceData product, int productDays)
    {
        string path = DataFolder + "/" + name + ".asset";
        string productPath = AssetDatabase.GetAssetPath(product);
        if (path == productPath)
            throw new Exception("animal and product share a file name: " + path);
        var kind = AssetDatabase.LoadAssetAtPath<AnimalData>(path);
        if (kind == null)
        {
            //the numbers are only set when the asset is made, so tuning it in the Inspector survives a rebuild
            kind = ScriptableObject.CreateInstance<AnimalData>();
            kind.foodPerBirth = foodPerBirth;
            kind.productDays = productDays;
            AssetDatabase.CreateAsset(kind, path);
        }
        kind.species = species;
        kind.displayName = name;
        kind.prefab = Load<GameObject>(PrefabFolder + "/" + name + ".prefab");
        kind.food = Load<PlantData>(PlantFolder + "/" + food + ".asset");
        kind.product = product;
        EditorUtility.SetDirty(kind);
        return kind;
    }

    private static void AddProduce(string name, ToolManager.ToolType tool, PlayerStateControl.PlayerState action)
    {
        string path = PrefabFolder + "/" + name + ".prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var produce = root.GetComponent<AnimalProduce>();
            if (produce == null)
                produce = root.AddComponent<AnimalProduce>();
            var so = new SerializedObject(produce);
            so.FindProperty("tool").intValue = (int)tool;
            so.FindProperty("action").intValue = (int)action;
            if (tool == ToolManager.ToolType.Shears)
                Fleece(root, so);
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    //what the sheep wears woolly and, hidden until it is shorn, what it wears then: a thinner neck (19), and one
    //thinner body in place of its three body pieces (rump 8, belly 23, chest 22)
    private static void Fleece(GameObject sheep, SerializedObject so)
    {
        foreach (Transform made in sheep.GetComponentsInChildren<Transform>(true).Where(x => x.name.StartsWith("Shorn ")).ToArray())
            Object.DestroyImmediate(made.gameObject);
        SkinnedMeshRenderer[] parts = sheep.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        SkinnedMeshRenderer Part(int number) => parts.First(p => p.name == "SheepWhite" + number);
        SkinnedMeshRenderer neck = Part(19);
        SkinnedMeshRenderer[] body = { Part(8), Part(23), Part(22) };

        string materialPath = ArtFolder + "/SheepShorn.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            //the pinkish skin under the wool
            material = new Material(neck.sharedMaterial);
            material.SetColor("_BaseColor", new Color(1f, 0.82f, 0.74f));
            AssetDatabase.CreateAsset(material, materialPath);
        }

        Mesh neckMesh = Object.Instantiate(neck.sharedMesh);
        Shrink(neckMesh, neck.sharedMesh.bounds.center, new Vector3(0.7f, 0.9f, 0.85f));
        Transform[] neckBones = NeckFoot(neckMesh, neck, body);
        SkinnedMeshRenderer shornNeck = ShornPart("Shorn Neck", neck, SaveShorn(neckMesh, "SheepShorn19"), neckBones, material);
        Mesh bodyMesh = ShornBody(body, out Transform[] bones);
        SkinnedMeshRenderer shornBody = ShornPart("Shorn Body", body[1], SaveShorn(bodyMesh, "SheepShornBody"), bones, material);

        SetArray(so.FindProperty("woolly"), new Object[] { body[0], body[1], body[2], neck });
        SetArray(so.FindProperty("shorn"), new Object[] { shornBody, shornNeck });
    }

    //the foot of the shorn neck belongs to the chest: it sinks as far as the back behind it did and follows the chest's
    //bone, so no gap opens when the head goes down to graze. Returns the bones the neck needs for that
    private static Transform[] NeckFoot(Mesh thinned, SkinnedMeshRenderer neck, SkinnedMeshRenderer[] body)
    {
        Mesh chest = body[2].sharedMesh;
        int chestBone = chest.boneWeights[0].boneIndex0;
        List<Transform> bones = neck.bones.Append(body[2].bones[chestBone]).ToList();
        thinned.bindposes = thinned.bindposes.Append(chest.bindposes[chestBone]).ToArray();

        Vector3[] wool = neck.sharedMesh.vertices, thin = thinned.vertices;
        BoneWeight[] weights = thinned.boneWeights;
        float spine = body[1].sharedMesh.bounds.center.y;
        for (int i = 0; i < thin.Length; i++)
        {
            if (wool[i].y + wool[i].z >= 1.43f)//only the lower rear end of the neck
                continue;
            thin[i] = new Vector3(thin[i].x, spine + (wool[i].y - spine) * 0.74f, wool[i].z - 0.03f);
            weights[i] = new BoneWeight { boneIndex0 = bones.Count - 1, weight0 = 1f };
        }
        thinned.vertices = thin;
        thinned.boneWeights = weights;
        thinned.RecalculateNormals();
        thinned.RecalculateBounds();
        return bones.ToArray();
    }

    //the three body pieces as one shrunk mesh. Each piece follows its own spine bone, so as separate meshes they part
    //a hair when the sheep moves; where two meet, their rings become the same points following both bones by half
    private static Mesh ShornBody(SkinnedMeshRenderer[] pieces, out Transform[] bones)
    {
        var boneList = new List<Transform>();
        var binds = new List<Matrix4x4>();
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var weights = new List<BoneWeight>();
        var pieceOf = new List<int>();
        var triangles = new List<int>();
        for (int p = 0; p < pieces.Length; p++)
        {
            Mesh mesh = pieces[p].sharedMesh;
            var map = new int[pieces[p].bones.Length];
            for (int b = 0; b < map.Length; b++)
            {
                map[b] = boneList.IndexOf(pieces[p].bones[b]);
                if (map[b] >= 0)
                    continue;
                map[b] = boneList.Count;
                boneList.Add(pieces[p].bones[b]);
                binds.Add(mesh.bindposes[b]);
            }
            int first = vertices.Count;
            vertices.AddRange(mesh.vertices);
            normals.AddRange(mesh.normals);
            uvs.AddRange(mesh.uv);
            foreach (BoneWeight weight in mesh.boneWeights)
            {
                BoneWeight w = weight;
                w.boneIndex0 = map[w.boneIndex0];
                w.boneIndex1 = map[w.boneIndex1];
                w.boneIndex2 = map[w.boneIndex2];
                w.boneIndex3 = map[w.boneIndex3];
                weights.Add(w);
                pieceOf.Add(p);
            }
            triangles.AddRange(mesh.triangles.Select(i => i + first));
        }

        var joint = new bool[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
        {
            if (joint[i])
                continue;
            int[] near = Enumerable.Range(0, vertices.Count).Where(j => Vector3.Distance(vertices[i], vertices[j]) < 0.02f).ToArray();
            int[] ofPiece = near.GroupBy(j => pieceOf[j]).Select(g => g.First()).ToArray();
            if (ofPiece.Length < 2)
                continue;
            Vector3 middle = near.Aggregate(Vector3.zero, (sum, j) => sum + vertices[j]) / near.Length;
            var both = new BoneWeight
            {
                boneIndex0 = weights[ofPiece[0]].boneIndex0, weight0 = 0.5f,
                boneIndex1 = weights[ofPiece[1]].boneIndex0, weight1 = 0.5f,
            };
            foreach (int j in near)
            {
                vertices[j] = middle;
                weights[j] = both;
                joint[j] = true;
            }
        }
        //the end caps inside the joins would only flicker there
        var kept = new List<int>();
        for (int i = 0; i < triangles.Count; i += 3)
        {
            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
            bool cap = joint[a] && joint[b] && joint[c]
                && Mathf.Abs(vertices[a].z - vertices[b].z) < 0.05f && Mathf.Abs(vertices[a].z - vertices[c].z) < 0.05f;
            if (!cap)
                kept.AddRange(new[] { a, b, c });
        }

        var made = new Mesh();
        made.SetVertices(vertices);
        made.SetNormals(normals);
        made.SetUVs(0, uvs);
        made.SetTriangles(kept, 0);
        made.boneWeights = weights.ToArray();
        made.bindposes = binds.ToArray();
        //round one line along the spine, so the rings stay where they were against each other
        Shrink(made, pieces[1].sharedMesh.bounds.center, new Vector3(0.8f, 0.8f, 1f));
        bones = boneList.ToArray();
        return made;
    }

    private static void Shrink(Mesh mesh, Vector3 centre, Vector3 scale)
    {
        mesh.vertices = mesh.vertices.Select(v => centre + Vector3.Scale(v - centre, scale)).ToArray();
        mesh.normals = mesh.normals.Select(n => new Vector3(n.x / scale.x, n.y / scale.y, n.z / scale.z).normalized).ToArray();
        mesh.RecalculateBounds();
    }

    private static Mesh SaveShorn(Mesh mesh, string name)
    {
        mesh.name = name;
        string path = MeshFolder + "/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return Readable(mesh);
        }
        EditorUtility.CopySerialized(mesh, existing);
        Object.DestroyImmediate(mesh);
        return Readable(existing);
    }

    //a hidden renderer beside a wool piece, moved by the same skeleton
    private static SkinnedMeshRenderer ShornPart(string name, SkinnedMeshRenderer wool, Mesh mesh, Transform[] bones, Material material)
    {
        var made = new GameObject(name).AddComponent<SkinnedMeshRenderer>();
        made.transform.SetParent(wool.transform.parent, false);
        made.transform.localPosition = wool.transform.localPosition;
        made.transform.localRotation = wool.transform.localRotation;
        made.transform.localScale = wool.transform.localScale;
        made.sharedMesh = mesh;
        made.bones = bones;
        made.rootBone = wool.rootBone;
        Bounds bounds = wool.localBounds;
        bounds.Expand(bounds.size.magnitude);//room for the other pieces
        made.localBounds = bounds;
        made.sharedMaterial = material;
        made.enabled = false;
        return made;
    }

    //the model's meshes have Read/Write off and a copy keeps that; every generated mesh in the project is readable
    private static Mesh Readable(Mesh mesh)
    {
        var data = new SerializedObject(mesh);
        data.FindProperty("m_IsReadable").boolValue = true;
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(mesh);
        AssetDatabase.SaveAssetIfDirty(mesh);
        return mesh;
    }

    private static void EggPrefab(ResourceData egg)
    {
        string path = PrefabFolder + "/Egg.prefab";
        var root = new GameObject("Egg");
        try
        {
            var pickup = root.AddComponent<EggPickup>();
            var so = new SerializedObject(pickup);
            so.FindProperty("egg").objectReferenceValue = egg;
            so.ApplyModifiedPropertiesWithoutUndo();
            Model(root.transform, "EggModel", AssetDatabase.LoadAssetAtPath<Mesh>(MeshFolder + "/ProductEgg.asset")).localScale = Vector3.one * 1.2f;
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static Transform Model(Transform parent, string name, Mesh mesh)
    {
        var model = new GameObject(name);
        model.transform.SetParent(parent, false);
        model.AddComponent<MeshFilter>().sharedMesh = mesh;
        model.AddComponent<MeshRenderer>().sharedMaterial = Load<Material>(LowPolyMatPath);
        return model.transform;
    }

    //================================================================== The Farm

    private static void WireScene(AnimalData[] kinds)
    {
        Mesh trough = ToolShopBuilder.SaveMesh(TroughMesh(), "Trough");
        Mesh[] piles =
        {
            ToolShopBuilder.SaveMesh(PileMesh("TroughWheat", Straw, -0.72f), "TroughWheat"),
            ToolShopBuilder.SaveMesh(PileMesh("TroughCabbage", Leaf, 0f), "TroughCabbage"),
            ToolShopBuilder.SaveMesh(PileMesh("TroughCorn", Gold, 0.72f), "TroughCorn"),
        };

        var scene = EditorSceneManager.OpenScene(ScenePath);
        GameObject pen = scene.GetRootGameObjects().First(g => g.name == "Animal Pen");
        Transform old = pen.transform.Find("Feeding Trough");
        if (old != null)
            Object.DestroyImmediate(old.gameObject);

        var herd = pen.GetComponent<AnimalHerd>();
        if (herd == null)
            herd = pen.AddComponent<AnimalHerd>();

        var holder = new GameObject("Feeding Trough");
        holder.transform.SetParent(pen.transform, false);
        holder.transform.position = TroughSpot;
        Model(holder.transform, "TroughModel", trough);
        var shown = new GameObject[piles.Length];
        for (int i = 0; i < piles.Length; i++)
        {
            shown[i] = Model(holder.transform, kinds[i].food.cropName, piles[i]).gameObject;
            shown[i].SetActive(false);
        }
        var solid = holder.AddComponent<BoxCollider>();
        solid.center = new Vector3(0f, 0.22f, 0f);
        solid.size = new Vector3(2.25f, 0.44f, 0.48f);

        var feeding = new SerializedObject(holder.AddComponent<FeedingTrough>());
        feeding.FindProperty("herd").objectReferenceValue = herd;
        SetArray(feeding.FindProperty("piles"), shown);
        feeding.ApplyModifiedPropertiesWithoutUndo();

        //the animals walk round what stands in the pen
        var penData = new SerializedObject(pen.GetComponent<AnimalPen>());
        Transform coop = pen.transform.Find("coop blocker");
        var obstacles = new List<Object> { solid };
        if (coop != null)
            obstacles.Add(coop.GetComponent<BoxCollider>());
        Transform doorway = pen.transform.Find("Gate/Keep Clear");
        if (doorway != null)
            obstacles.Add(doorway.GetComponent<BoxCollider>());
        SetArray(penData.FindProperty("obstacles"), obstacles.ToArray());
        penData.ApplyModifiedPropertiesWithoutUndo();

        var data = new SerializedObject(herd);
        data.FindProperty("pen").objectReferenceValue = pen.GetComponent<AnimalPen>();
        SetArray(data.FindProperty("kinds"), kinds);
        data.FindProperty("dayNight").objectReferenceValue = scene.GetRootGameObjects()
            .SelectMany(g => g.GetComponentsInChildren<DayNightControl>(true)).First();
        //loaded here: opening the scene drops what was loaded before it
        data.FindProperty("eggPrefab").objectReferenceValue = Load<GameObject>(PrefabFolder + "/Egg.prefab").GetComponent<EggPickup>();
        data.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void SetArray(SerializedProperty list, Object[] values)
    {
        list.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    //================================================================== the shop

    //"Sell Milk", "Sell Wool" and "Sell Egg" rows copied from the stone row, right after it on the sell tab
    private static string WireShop(ResourceData[] products)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(ShopPrefabPath);
        try
        {
            var log = new List<string>();
            StoreControl store = root.GetComponentInChildren<StoreControl>(true);
            Transform rows = root.transform.Find("Scroll View/Viewport/StoreRows");
            Transform after = rows.Find("Row - Sell Stone");
            var storeSo = new SerializedObject(store);
            SerializedProperty list = storeSo.FindProperty("rows");
            var current = new List<Object>();
            for (int i = 0; i < list.arraySize; i++)
                current.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);

            foreach (ResourceData resource in products)
            {
                string label = "Sell " + resource.displayName;
                string name = "Row - " + label;
                Transform t = rows.Find(name);
                if (t == null)
                {
                    t = Object.Instantiate(rows.Find("Row - Sell Stone").gameObject, rows).transform;
                    t.name = name;
                    log.Add(name + " added");
                }
                t.SetSiblingIndex(after.GetSiblingIndex() + 1);
                after = t;
                StoreItemRow row = t.GetComponent<StoreItemRow>();
                var so = new SerializedObject(row);
                so.FindProperty("kind").enumValueIndex = (int)StoreItemRow.RowKind.SellResource;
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
                //the button calls this row only, never the stone row it was copied from
                var ev = action.onClick;
                if (!(ev.GetPersistentEventCount() == 1 && ev.GetPersistentTarget(0) == row && ev.GetPersistentMethodName(0) == "Apply"))
                {
                    while (ev.GetPersistentEventCount() > 0)
                        UnityEventTools.RemovePersistentListener(ev, 0);
                    UnityEventTools.AddPersistentListener(ev, row.Apply);
                    ev.SetPersistentListenerState(0, UnityEngine.Events.UnityEventCallState.RuntimeOnly);
                }
                if (!current.Contains(row))
                    current.Add(row);
            }
            SetArray(list, current.ToArray());
            storeSo.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, ShopPrefabPath);
            return "shop: " + (log.Count > 0 ? string.Join(", ", log) : "rows checked");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    //==================================================================

    private static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null)
            throw new Exception("missing asset " + path);
        return asset;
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
