// NpcBuilder.cs  (put in an "Editor" folder)
//
//   Tools > NPCs > Create Sample NPCs
//
// Makes three low-poly NPCs, each with a three-step quest line:
//   Granny Willa (gardener)  - plant seeds, bring sunflowers, harvest crops
//   Baker Bram               - bring tomatoes, bring pumpkins, sell crops
//   Little Pip (kid)         - plant seeds, harvest crops, sell crops
//
// Output:
//   Assets/Game/NPCs/NpcQuestLine_*.asset     (edit the dialogue / amounts / rewards here)
//   Assets/Game/Prefabs/NPCs/Npc_*.prefab     (drag into your scene, feet on the ground)
//
// Existing quest line assets are never overwritten, so your edits are safe if you run it again.
// The crops are looked up by name among your PlantData assets (falling back to whatever you have).

using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class NpcBuilder
{
    const string LineDir = "Assets/Game/NPCs";
    const string PrefabDir = "Assets/Game/Prefabs/NPCs";
    const string MatDir = "Assets/Game/Prefabs/Generated/Materials";

    class Look
    {
        public Color shirt, pants, skin, hair, hat;
        public int hatStyle;      // 0 none, 1 straw hat, 2 chef hat, 3 cap
        public float scale = 1f;
    }

    // ------------------------------------------------------------------
    [MenuItem("Tools/NPCs/Create Sample NPCs")]
    public static void CreateSampleNpcs()
    {
        EnsureFolder(LineDir);
        EnsureFolder(PrefabDir);
        EnsureFolder(MatDir);

        var plants = new List<PlantData>();
        foreach (var guid in AssetDatabase.FindAssets("t:PlantData"))
        {
            var p = AssetDatabase.LoadAssetAtPath<PlantData>(AssetDatabase.GUIDToAssetPath(guid));
            if (p != null) plants.Add(p);
        }
        if (plants.Count == 0)
        {
            Debug.LogError("NpcBuilder: no PlantData assets found, so the quests have no crops to use.");
            return;
        }

        PlantData sunflower = Pick(plants, "sunflower", 0);
        PlantData pumpkin = Pick(plants, "pumpkin", 1);
        PlantData tomato = Pick(plants, "tomato", 2);

        // ---------------- Granny Willa ----------------
        var willa = Line("NpcQuestLine_Willa", "Granny Willa",
            new[] { "The garden's in good hands now, dear. Come by any time for a chat." },
            Step(NpcStepKind.Plant, null, 3,
                new[] { "Oh! A new face. This old garden hasn't seen a young farmer in years.",
                        "Would you plant three seeds for me? Anything you like. The soil gets lonely." },
                new[] { "Three seeds in the ground, dear. Any kind will do." },
                new[] { "Lovely! I can feel the soil smiling already." },
                40, null, 0),
            Step(NpcStepKind.Deliver, sunflower, 3,
                new[] { "My late husband grew " + sunflower.Plural().ToLower() + " along the fence every summer.",
                        "Could you bring me three? I'd like to see them again." },
                new[] { "Take your time. " + sunflower.Plural() + " can't be rushed." },
                new[] { "Oh, they're beautiful. Thank you, dear. Here, take these for your trouble." },
                60, pumpkin, 2),
            Step(NpcStepKind.Harvest, null, 5,
                new[] { "One last thing. A garden isn't alive until it gives something back.",
                        "Harvest five crops, any kind, and I'll share my lucky seeds with you." },
                new[] { "Five crops from the ground. You can do it." },
                new[] { "Five crops! Now it's a real garden again. These seeds are my lucky ones." },
                120, tomato, 3));

        // ---------------- Baker Bram ----------------
        var bram = Line("NpcQuestLine_Bram", "Baker Bram",
            new[] { "Best pie in the valley, and it's thanks to you!" },
            Step(NpcStepKind.Deliver, tomato, 3,
                new[] { "Ah, perfect timing! My soup of the day needs " + tomato.Plural().ToLower() + ".",
                        "My supplier went fishing. Can you bring me three?" },
                new[] { "Three " + tomato.Plural().ToLower() + ", fresh from your farm. The soup is waiting." },
                new[] { "Fresh and firm, just right! The soup will be a hit." },
                60, null, 0),
            Step(NpcStepKind.Deliver, pumpkin, 2,
                new[] { "Now I'm planning a pie for the festival: " + pumpkin.cropName.ToLower() + " pie.",
                        "Two " + pumpkin.Plural().ToLower() + " and I'll make it worth your while." },
                new[] { "Two " + pumpkin.Plural().ToLower() + ", please. The oven's already hot." },
                new[] { "What a beauty! This pie will be legendary." },
                120, null, 0),
            Step(NpcStepKind.Sell, null, 6,
                new[] { "The festival crowd will want ingredients too.",
                        "Sell six crops at the wandering trader. If everyone's selling, everyone's baking!" },
                new[] { "Six crops sold at the trader. Keep the market busy!" },
                new[] { "Word is the market's never been so busy. Here's your cut of the festival." },
                150, pumpkin, 2));

        // ---------------- Little Pip ----------------
        var pip = Line("NpcQuestLine_Pip", "Little Pip",
            new[] { "I told everyone about the secret. Nobody believed me!" },
            Step(NpcStepKind.Plant, null, 2,
                new[] { "Hi! Are you a farmer? Can I watch you plant stuff?",
                        "Plant two seeds and I'll tell you a secret." },
                new[] { "Two seeds! Come on, I'm watching!" },
                new[] { "Whoa, you're fast! I'll tell you the secret soon. Keep going!" },
                25, null, 0),
            Step(NpcStepKind.Harvest, null, 3,
                new[] { "Okay, now you wait for them to grow. Then pull them up!",
                        "Harvest three crops. Then you're a real farmer." },
                new[] { "Three crops. Plants take their time, you know." },
                new[] { "Three crops! That's so cool. Almost secret time..." },
                50, null, 0),
            Step(NpcStepKind.Sell, null, 5,
                new[] { "I want a lemonade stand someday, but I need money.",
                        "Sell five crops at the trader and I'll tell you the secret. Promise!" },
                new[] { "Five crops at the trader. You'll get coins, I'll get lemons!" },
                new[] { "The secret is... talk to your plants. They like it. That's what Granny Willa says. Bye!" },
                80, tomato, 2));

        BuildNpc("Npc_Willa", willa, new Look
        {
            shirt = new Color(0.55f, 0.35f, 0.62f), pants = new Color(0.40f, 0.28f, 0.18f),
            skin = new Color(0.93f, 0.76f, 0.62f), hair = new Color(0.82f, 0.82f, 0.84f),
            hat = new Color(0.86f, 0.74f, 0.42f), hatStyle = 1, scale = 0.95f
        });
        BuildNpc("Npc_Bram", bram, new Look
        {
            shirt = new Color(0.94f, 0.93f, 0.90f), pants = new Color(0.25f, 0.25f, 0.30f),
            skin = new Color(0.80f, 0.60f, 0.45f), hair = new Color(0.25f, 0.16f, 0.10f),
            hat = new Color(0.97f, 0.97f, 0.95f), hatStyle = 2, scale = 1.05f
        });
        BuildNpc("Npc_Pip", pip, new Look
        {
            shirt = new Color(0.35f, 0.65f, 0.35f), pants = new Color(0.25f, 0.38f, 0.65f),
            skin = new Color(0.95f, 0.80f, 0.66f), hair = new Color(0.55f, 0.32f, 0.15f),
            hat = new Color(0.80f, 0.22f, 0.20f), hatStyle = 3, scale = 0.7f
        });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("NpcBuilder: done. Prefabs are in " + PrefabDir + ". Drag them into the scene (feet on the ground) " +
                  "Walk up to an NPC and press E to talk.");
    }

    // ------------------------------------------------------------------
    // Quest data
    // ------------------------------------------------------------------
    static PlantData Pick(List<PlantData> plants, string key, int fallbackIndex)
    {
        foreach (var p in plants)
        {
            if (p.name.ToLower().Contains(key) || (p.cropName != null && p.cropName.ToLower().Contains(key)))
                return p;
        }
        return plants[Mathf.Min(fallbackIndex, plants.Count - 1)];
    }

    static NpcStep Step(NpcStepKind kind, PlantData crop, int amount, string[] offer, string[] remind,
                        string[] turnIn, int coins, PlantData seedCrop, int seeds)
    {
        return new NpcStep
        {
            kind = kind, crop = crop, amount = amount,
            offerLines = offer, reminderLines = remind, turnInLines = turnIn,
            rewardCoins = coins, rewardSeedCrop = seedCrop, rewardSeeds = seeds
        };
    }

    static NpcQuestLine Line(string file, string npcName, string[] done, params NpcStep[] steps)
    {
        string path = LineDir + "/" + file + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<NpcQuestLine>(path);
        if (existing != null) return existing;   // keep the user's edits

        var l = ScriptableObject.CreateInstance<NpcQuestLine>();
        l.npcName = npcName;
        l.allDoneLines = done;
        l.steps = steps;
        AssetDatabase.CreateAsset(l, path);
        return l;
    }

    // ------------------------------------------------------------------
    // NPC model (feet at y = 0, faces +Z)
    // ------------------------------------------------------------------
    static void BuildNpc(string name, NpcQuestLine line, Look look)
    {
        var root = new GameObject(name);

        var skin = Mat(look.skin);
        var shirt = Mat(look.shirt);
        var pants = Mat(look.pants);
        var hair = Mat(look.hair);
        var hat = Mat(look.hat);
        var dark = Mat(new Color(0.12f, 0.08f, 0.06f));

        Part(root, PrimitiveType.Cube, "LegL", new Vector3(-0.12f, 0.35f, 0f), new Vector3(0.18f, 0.7f, 0.2f), pants);
        Part(root, PrimitiveType.Cube, "LegR", new Vector3(0.12f, 0.35f, 0f), new Vector3(0.18f, 0.7f, 0.2f), pants);
        Part(root, PrimitiveType.Cube, "Torso", new Vector3(0f, 1.0f, 0f), new Vector3(0.5f, 0.6f, 0.28f), shirt);
        Part(root, PrimitiveType.Cube, "ArmL", new Vector3(-0.34f, 1.0f, 0f), new Vector3(0.14f, 0.55f, 0.16f), shirt);
        Part(root, PrimitiveType.Cube, "ArmR", new Vector3(0.34f, 1.0f, 0f), new Vector3(0.14f, 0.55f, 0.16f), shirt);
        Part(root, PrimitiveType.Cube, "HandL", new Vector3(-0.34f, 0.7f, 0f), new Vector3(0.13f, 0.1f, 0.15f), skin);
        Part(root, PrimitiveType.Cube, "HandR", new Vector3(0.34f, 0.7f, 0f), new Vector3(0.13f, 0.1f, 0.15f), skin);
        Part(root, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.55f, 0f), new Vector3(0.34f, 0.38f, 0.34f), skin);
        Part(root, PrimitiveType.Sphere, "Hair", new Vector3(0f, 1.58f, -0.06f), new Vector3(0.36f, 0.36f, 0.34f), hair);
        Part(root, PrimitiveType.Cube, "EyeL", new Vector3(-0.07f, 1.58f, 0.16f), new Vector3(0.04f, 0.05f, 0.03f), dark);
        Part(root, PrimitiveType.Cube, "EyeR", new Vector3(0.07f, 1.58f, 0.16f), new Vector3(0.04f, 0.05f, 0.03f), dark);

        switch (look.hatStyle)
        {
            case 1: // straw hat
                Part(root, PrimitiveType.Cylinder, "HatBrim", new Vector3(0f, 1.74f, 0f), new Vector3(0.62f, 0.012f, 0.62f), hat);
                Part(root, PrimitiveType.Cylinder, "HatCrown", new Vector3(0f, 1.80f, 0f), new Vector3(0.30f, 0.07f, 0.30f), hat);
                break;
            case 2: // chef hat
                Part(root, PrimitiveType.Cylinder, "HatBand", new Vector3(0f, 1.90f, 0f), new Vector3(0.28f, 0.17f, 0.28f), hat);
                Part(root, PrimitiveType.Sphere, "HatPuff", new Vector3(0f, 2.07f, 0f), new Vector3(0.40f, 0.22f, 0.40f), hat);
                break;
            case 3: // cap
                Part(root, PrimitiveType.Sphere, "CapCrown", new Vector3(0f, 1.72f, 0f), new Vector3(0.38f, 0.26f, 0.38f), hat);
                Part(root, PrimitiveType.Cube, "CapVisor", new Vector3(0f, 1.70f, 0.2f), new Vector3(0.3f, 0.02f, 0.2f), hat);
                break;
        }

        var col = root.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 0.9f, 0f);
        col.radius = 0.3f;
        col.height = 1.8f;

        var giver = root.AddComponent<NpcQuestGiver>();
        giver.line = line;
        giver.markerHeight = (look.hatStyle == 2 ? 2.45f : 2.2f);

        root.transform.localScale = Vector3.one * look.scale;

        PrefabUtility.SaveAsPrefabAsset(root, PrefabDir + "/" + name + ".prefab");
        Object.DestroyImmediate(root);
    }

    static void Part(GameObject parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent.transform, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var c = go.GetComponent<Collider>();
        if (c != null) Object.DestroyImmediate(c);   // one collider on the root is enough
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    // ------------------------------------------------------------------
    static Material Mat(Color color)
    {
        string path = MatDir + "/Npc_" + ColorUtility.ToHtmlStringRGB(color) + ".mat";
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

    // Same pipeline detection as the other generators, so nothing renders pink.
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