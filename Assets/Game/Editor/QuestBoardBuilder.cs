// QuestBoardBuilder.cs  (put in an "Editor" folder)
//
//   Tools > Quests > Create Sample Quests      one Harvest + Sell quest per PlantData in the project,
//                                              plus generic "Plant any" / "Sell any" quests
//   Tools > Quests > Create Quest Sign Board   builds a low-poly wooden sign prefab with a
//                                              world-space quest UI, using every QuestData asset found
//
// Output:
//   Assets/Game/Quests/*.asset
//   Assets/Game/Prefabs/QuestBoard.prefab   (drag it into your scene)

using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class QuestBoardBuilder
{
    const string QuestDir = "Assets/Game/Quests";
    const string PrefabDir = "Assets/Game/Prefabs";
    const string MatDir = "Assets/Game/Prefabs/Generated/Materials";
    const string PrefabPath = PrefabDir + "/QuestBoard.prefab";

    static readonly Color WoodDark = new Color(0.36f, 0.22f, 0.12f);
    static readonly Color WoodLight = new Color(0.62f, 0.43f, 0.25f);
    static readonly Color Parchment = new Color(0.93f, 0.85f, 0.66f);
    static readonly Color Ink = new Color(0.27f, 0.17f, 0.09f);
    static readonly Color BarBack = new Color(0.55f, 0.42f, 0.28f);
    static readonly Color BarFill = new Color(0.42f, 0.70f, 0.28f);

    // ------------------------------------------------------------------
    [MenuItem("Tools/Quests/Create Sample Quests")]
    public static void CreateSampleQuests()
    {
        EnsureFolder(QuestDir);
        int made = 0;

        foreach (var guid in AssetDatabase.FindAssets("t:PlantData"))
        {
            var plant = AssetDatabase.LoadAssetAtPath<PlantData>(AssetDatabase.GUIDToAssetPath(guid));
            if (plant == null) continue;

            made += MakeQuest("Quest_Harvest_" + plant.name, QuestType.Harvest, plant, 3, 6, 12);
            made += MakeQuest("Quest_Sell_" + plant.name, QuestType.Sell, plant, 2, 5, 15);
        }
        made += MakeQuest("Quest_Plant_Any", QuestType.Plant, null, 4, 8, 8);
        made += MakeQuest("Quest_Sell_Any", QuestType.Sell, null, 5, 10, 10);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("QuestBoardBuilder: created " + made + " new quests in " + QuestDir);
    }

    static int MakeQuest(string name, QuestType type, PlantData crop, int min, int max, int perUnit)
    {
        string path = QuestDir + "/" + name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<QuestData>(path) != null) return 0;

        var q = ScriptableObject.CreateInstance<QuestData>();
        q.type = type;
        q.crop = crop;
        q.amountMin = min;
        q.amountMax = max;
        q.rewardPerUnit = perUnit;
        AssetDatabase.CreateAsset(q, path);
        return 1;
    }

    // ------------------------------------------------------------------
    [MenuItem("Tools/Quests/Create Quest Sign Board")]
    public static void CreateSignBoard()
    {
        EnsureFolder(PrefabDir);
        EnsureFolder(MatDir);

        var root = new GameObject("QuestBoard");

        var wood = GetMat("Quest_WoodDark", WoodDark);
        var woodL = GetMat("Quest_WoodLight", WoodLight);

        // Posts, board, trim, little roof
        Box(root.transform, "PostL", new Vector3(-1.05f, 1.2f, 0.16f), new Vector3(0.2f, 2.4f, 0.2f), wood);
        Box(root.transform, "PostR", new Vector3(1.05f, 1.2f, 0.16f), new Vector3(0.2f, 2.4f, 0.2f), wood);
        Box(root.transform, "Board", new Vector3(0f, 1.75f, 0f), new Vector3(2.5f, 1.7f, 0.1f), woodL);
        Box(root.transform, "TrimTop", new Vector3(0f, 2.62f, 0f), new Vector3(2.7f, 0.1f, 0.18f), wood);
        Box(root.transform, "TrimBottom", new Vector3(0f, 0.88f, 0f), new Vector3(2.7f, 0.1f, 0.18f), wood);
        Box(root.transform, "TrimLeft", new Vector3(-1.3f, 1.75f, 0f), new Vector3(0.1f, 1.8f, 0.18f), wood);
        Box(root.transform, "TrimRight", new Vector3(1.3f, 1.75f, 0f), new Vector3(0.1f, 1.8f, 0.18f), wood);

        // World-space canvas on the front (-Z) face. 1000 x 680 units at scale 0.0024 = 2.4 x 1.63 m
        var canvasGo = new GameObject("Canvas", typeof(RectTransform));
        canvasGo.transform.SetParent(root.transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var crt = canvasGo.GetComponent<RectTransform>();
        crt.sizeDelta = new Vector2(1000f, 680f);
        crt.localScale = Vector3.one * 0.0024f;
        crt.localPosition = new Vector3(0f, 1.75f, -0.07f);

        Text(crt, "Header", "QUEST BOARD", 64, new Vector2(0f, 290f), new Vector2(900f, 90f), Parchment, FontStyles.Bold);

        var board = root.AddComponent<QuestBoard>();
        root.AddComponent<QuestBoardPopup>();   // proximity popup (needs the player tagged 'Player')
        float y0 = 175f;
        for (int i = 0; i < 3; i++)
        {
            board.slots.Add(MakeSlot(crt, i, y0 - i * 215f));
        }

        foreach (var guid in AssetDatabase.FindAssets("t:QuestData"))
        {
            var q = AssetDatabase.LoadAssetAtPath<QuestData>(AssetDatabase.GUIDToAssetPath(guid));
            if (q != null) board.pool.Add(q);
        }
        if (board.pool.Count == 0)
            Debug.LogWarning("QuestBoardBuilder: no QuestData found. Run Tools > Quests > Create Sample Quests, then add them to the board's Pool.");

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
        Debug.Log("QuestBoardBuilder: saved " + PrefabPath + " (" + board.pool.Count + " quests in pool)");
    }

    // ------------------------------------------------------------------
    static QuestBoard.Slot MakeSlot(RectTransform parent, int index, float y)
    {
        var bg = Panel(parent, "Slot" + (index + 1), new Vector2(0f, y), new Vector2(920f, 190f), Parchment);

        var slot = new QuestBoard.Slot();
        slot.titleText = Text(bg, "Title", "Quest", 46, new Vector2(-10f, 45f), new Vector2(860f, 60f), Ink, FontStyles.Bold, TextAlignmentOptions.Left);
        slot.progressText = Text(bg, "Progress", "0 / 0", 38, new Vector2(-300f, -15f), new Vector2(260f, 50f), Ink, FontStyles.Normal, TextAlignmentOptions.Left);
        slot.rewardText = Text(bg, "Reward", "+0 coins", 38, new Vector2(250f, -15f), new Vector2(360f, 50f), new Color(0.45f, 0.30f, 0.05f), FontStyles.Bold, TextAlignmentOptions.Right);

        var barBg = Panel(bg, "BarBack", new Vector2(0f, -68f), new Vector2(860f, 26f), BarBack);
        var fill = Panel(barBg, "BarFill", Vector2.zero, Vector2.zero, BarFill);
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(0f, 1f);
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
        slot.barFill = fill;
        return slot;
    }

    static RectTransform Panel(RectTransform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return rt;
    }

    static TMP_Text Text(RectTransform parent, string name, string text, float size, Vector2 pos, Vector2 box,
                         Color color, FontStyles style, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = box;
        var t = go.AddComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.fontStyle = style;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        return t;
    }

    static void Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    // ------------------------------------------------------------------
    static Material GetMat(string name, Color color)
    {
        string path = MatDir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;

        mat = new Material(PickShader());
        mat.color = color;
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.05f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    // Same pipeline detection as CropGenerator, so nothing renders pink.
    static Shader PickShader()
    {
        Shader s = null;
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        if (rp != null)
        {
            string rpName = rp.GetType().Name;
            if (rpName.Contains("Universal")) s = Shader.Find("Universal Render Pipeline/Lit");
            else if (rpName.Contains("HD")) s = Shader.Find("HDRP/Lit");
            if (s == null) s = rp.defaultShader;
        }
        if (s == null) s = Shader.Find("Standard");
        if (s == null) s = Shader.Find("Legacy Shaders/Diffuse");
        return s;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}