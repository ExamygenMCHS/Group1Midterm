using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

//builds the animal pen on The Farm: the animal prefabs (cow, sheep, chicken) from the downloaded packs, then the
//fence, coop and animals in the scene. Run again after changing a number here; it replaces what it built before.
public static class AnimalPenBuilder
{
    private const string ScenePath = "Assets/Game/Scenes/The Farm.unity";
    private const string PrefabFolder = "Assets/Game/Prefabs/Animals";
    private const string ArtFolder = "Assets/Game/Art/Animals";
    private const string PenName = "Animal Pen";

    private const string CowPack = "Assets/Shepherd_Valley/HDRP/";
    private const string SheepPack = "Assets/UrsaAnimation/LOW POLY CUBIC - Goat and Sheep Pack/";
    private const string ChickenPack = "Assets/Backrock/FarmLife/Chicken/Prefabs/";
    private const string Props = "Assets/Aletheia/Prefabs/";

    //the ground inside the fence: south-east of the wandering trader
    private static readonly Vector3 Center = new Vector3(10.5f, 0f, -5f);
    private static readonly Vector2 Size = new Vector2(9f, 6f);

    [MenuItem("Farm Game/Build Animal Pen")]
    public static void Build()
    {
        EnsureFolder(PrefabFolder);
        EnsureFolder(ArtFolder);
        GameObject cow = BuildCow();
        GameObject sheep = BuildSheep();
        GameObject chicken = BuildChicken();

        var scene = EditorSceneManager.OpenScene(ScenePath);
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == PenName)
                Object.DestroyImmediate(root);
        ClearScenery();

        var pen = new GameObject(PenName);
        pen.transform.position = Center;
        var penData = new SerializedObject(pen.AddComponent<AnimalPen>());
        penData.FindProperty("size").vector2Value = Size;
        penData.ApplyModifiedPropertiesWithoutUndo();

        BuildFence(pen.transform);
        Gate(pen.transform);
        PlaceProp(pen.transform, "coop", new Vector3(14f, 0f, -7.1f), -90f, new Vector3(1.8f, 1.2f, 1.4f));
        PlaceProp(pen.transform, "straw_01", new Vector3(7f, 0f, -7.2f), 25f, Vector3.zero);

        PlaceAnimal(pen.transform, cow, "Cow", new Vector3(8f, 0f, -4f), 120f);
        PlaceAnimal(pen.transform, cow, "Cow 2", new Vector3(11f, 0f, -6.5f), 20f);
        PlaceAnimal(pen.transform, sheep, "Sheep", new Vector3(12f, 0f, -3.5f), 250f);
        PlaceAnimal(pen.transform, sheep, "Sheep 2", new Vector3(8.5f, 0f, -6.2f), 60f);
        PlaceAnimal(pen.transform, chicken, "Chicken", new Vector3(13.5f, 0f, -4.8f), 200f);
        PlaceAnimal(pen.transform, chicken, "Chicken 2", new Vector3(10f, 0f, -3.2f), 300f);
        PlaceAnimal(pen.transform, chicken, "Chicken 3", new Vector3(12.6f, 0f, -6f), 340f);
        Coat(pen.transform.Find("Chicken 2"), 1);
        Coat(pen.transform.Find("Chicken 3"), 2);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        FarmAnimalsBuilder.Build();//the trough, the herd, milking and shearing sit on what was just built
    }

    //--- prefabs

    private static GameObject BuildCow()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(ArtFolder + "/Cow.mat");
        if (material == null)
        {
            //the pack ships an HDRP material, which URP cannot draw
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(CowPack + "Textures/T_Cow_B.png"));
            material.SetFloat("_Smoothness", 0.1f);
            AssetDatabase.CreateAsset(material, ArtFolder + "/Cow.mat");
        }
        string clips = CowPack + "Animations/Cow/";
        AnimatorController controller = Controller("Cow",
            ("Idle", Clip(clips + "A_Cow_Idle_01.fbx")),
            ("Walk", Clip(clips + "A_Cow_Walk_01.fbx")),
            ("Eat", Clip(clips + "A_Cow_Eating_01.fbx")));
        return Prefab("Cow", FarmAnimal.Species.Cow, CowPack + "Models/SK_Cow.fbx", material, controller,
            new[] { "Idle", "Walk", "Eat" }, 1f, 0.65f, 0.75f, 1.7f);
    }

    private static GameObject BuildSheep()
    {
        string clips = SheepPack + "Animation/Goat&Sheep/";
        AnimatorController controller = Controller("Sheep",
            ("Idle", Clip(clips + "GoatSheep_Idle.fbx")),
            ("Walk", Clip(clips + "GoatSheep_Walk_Forward.fbx")),
            ("Eat", Clip(clips + "GoatSheep_Eating.fbx")));
        //the sheep model is as tall as the cow, so it is shrunk
        return Prefab("Sheep", FarmAnimal.Species.Sheep, SheepPack + "Prefabs_URP/SK_Sheep_white.prefab", null,
            controller, new[] { "Idle", "Walk", "Eat" }, 0.75f, 0.45f, 0.55f, 1.1f);
    }

    private static GameObject BuildChicken()
    {
        return Prefab("Chicken", FarmAnimal.Species.Chicken, ChickenPack + "Chicken_WhiteLeghorn.prefab", null,
            null, new[] { "Idle", "Walk", "Peck" }, 1f, 0.28f, 0.45f, 0.5f);
    }

    private static GameObject Prefab(string name, FarmAnimal.Species species, string modelPath, Material material,
        AnimatorController controller, string[] states, float scale, float radius, float speed, float height)
    {
        var root = new GameObject(name);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localScale = Vector3.one * scale;
        //the sheep pack's demo script reads the old Input class, which throws every frame in this project
        foreach (MonoBehaviour script in model.GetComponentsInChildren<MonoBehaviour>())
            if (script.GetType().Name == "AnimationController")
                Object.DestroyImmediate(script);
        if (material != null)
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => material).ToArray();
        Animator animator = model.GetComponentInChildren<Animator>();
        if (animator == null)
            animator = model.AddComponent<Animator>();
        if (controller != null)
            animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;

        //solid for the farmer: kinematic, because the animal moves itself
        root.AddComponent<Rigidbody>().isKinematic = true;
        var body = root.AddComponent<CapsuleCollider>();
        body.radius = radius * 0.8f;
        body.height = Mathf.Max(height, body.radius * 2f);
        body.center = new Vector3(0f, body.height * 0.5f, 0f);

        var data = new SerializedObject(root.AddComponent<FarmAnimal>());
        data.FindProperty("species").enumValueIndex = (int)species;
        data.FindProperty("animator").objectReferenceValue = animator;
        data.FindProperty("idleAnimation").stringValue = states[0];
        data.FindProperty("walkAnimation").stringValue = states[1];
        data.FindProperty("eatAnimation").stringValue = states[2];
        data.FindProperty("bodyRadius").floatValue = radius;
        data.FindProperty("walkSpeed").floatValue = speed;
        data.ApplyModifiedPropertiesWithoutUndo();

        if (species == FarmAnimal.Species.Chicken)
            ChickenCoats(root, model);

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabFolder + "/" + name + ".prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    //the pack's AnimalCoat script writes a runtime material into the prefab asset when it loads during Play Mode,
    //which leaves the chickens pink; this animal gets one material per coat and a CoatLook instead
    private static void ChickenCoats(GameObject root, GameObject model)
    {
        if (PrefabUtility.IsPartOfPrefabInstance(model))
            PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(model), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Component pack = model.GetComponentsInChildren<MonoBehaviour>().First(c => c.GetType().Name == "AnimalCoat");
        SerializedProperty textures = new SerializedObject(pack).FindProperty("coats");
        var plain = AssetDatabase.LoadAssetAtPath<Material>("Assets/Backrock/FarmLife/Chicken/Materials/chicken_mat.mat");
        var coats = new Material[textures.arraySize];
        for (int i = 0; i < coats.Length; i++)
        {
            string path = ArtFolder + "/Chicken" + i + ".mat";
            coats[i] = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (coats[i] == null)
            {
                coats[i] = new Material(plain);
                coats[i].SetTexture("_BaseMap", (Texture)textures.GetArrayElementAtIndex(i).objectReferenceValue);
                AssetDatabase.CreateAsset(coats[i], path);
            }
        }
        Object.DestroyImmediate(pack);
        Renderer body = model.GetComponentInChildren<Renderer>();
        body.sharedMaterial = coats[0];

        var look = new SerializedObject(root.AddComponent<CoatLook>());
        look.FindProperty("body").objectReferenceValue = body;
        SerializedProperty list = look.FindProperty("coats");
        list.arraySize = coats.Length;
        for (int i = 0; i < coats.Length; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = coats[i];
        look.ApplyModifiedPropertiesWithoutUndo();
    }

    private static AnimationClip Clip(string fbx)
    {
        return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
    }

    //one state per clip, the first one the default; the animal cross-fades between them by name
    private static AnimatorController Controller(string name, params (string state, AnimationClip clip)[] states)
    {
        string path = ArtFolder + "/" + name + ".controller";
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller != null)
            return controller;
        controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach ((string state, AnimationClip clip) in states)
            machine.AddState(state).motion = clip;
        machine.defaultState = machine.states[0].state;
        return controller;
    }

    //--- scene

    //bushes and trees that stood where the pen now is move out past the fence
    private static void ClearScenery()
    {
        var moves = new Dictionary<Vector3, Vector3>
        {
            { new Vector3(11.3f, 0f, -4.4f), new Vector3(17.5f, 0f, -1.5f) },
            { new Vector3(13f, 0f, -5.8f), new Vector3(13f, 0f, -11.5f) },
            { new Vector3(5f, 0f, -5f), new Vector3(4f, 0f, -8f) },
            { new Vector3(16.2f, 0f, -3.7f), new Vector3(17.8f, 0f, -4.5f) },
        };
        GameObject scenery = GameObject.Find("FarmScenery");
        if (scenery == null)
            return;
        foreach (Transform item in scenery.GetComponentsInChildren<Transform>())
            foreach (var move in moves)
                if ((new Vector3(item.position.x, 0f, item.position.z) - move.Key).sqrMagnitude < 0.25f
                    && item.parent != null && item.parent.parent == scenery.transform)
                    item.position = new Vector3(move.Value.x, item.position.y, move.Value.z);
    }

    //fence_02 is a 3 m rail running along its z axis. A 1.5 m gap in the north side, by the trader, holds the gate.
    private static void BuildFence(Transform pen)
    {
        float west = Center.x - Size.x * 0.5f, east = Center.x + Size.x * 0.5f;
        float south = Center.z - Size.y * 0.5f, north = Center.z + Size.y * 0.5f;
        var fence = new GameObject("Fence").transform;
        fence.SetParent(pen, false);

        for (float x = west + 1.5f; x < east; x += 3f)
            Rail(fence, new Vector3(x, 0f, south), 90f, 3f);
        Rail(fence, new Vector3(west + 0.75f, 0f, north), 90f, 1.5f);
        for (float x = west + 4.5f; x < east; x += 3f)
            Rail(fence, new Vector3(x, 0f, north), 90f, 3f);
        for (float z = south + 1.5f; z < north; z += 3f)
        {
            Rail(fence, new Vector3(west, 0f, z), 0f, 3f);
            Rail(fence, new Vector3(east, 0f, z), 0f, 3f);
        }
    }

    private static void Rail(Transform parent, Vector3 position, float yaw, float length)
    {
        var rail = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Props + "fence_02.prefab"));
        rail.transform.SetParent(parent, true);
        rail.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        rail.transform.localScale = new Vector3(1f, 1f, length / 3f);
        Ground(rail);
        //the rail is 7 cm thin; the collider is thicker so the farmer cannot be pushed through
        var box = rail.AddComponent<BoxCollider>();
        box.size = new Vector3(0.2f, box.size.y, box.size.z);
    }

    //--- the gate

    private const float GapWidth = 1.5f;
    private const float LeafWidth = 0.69f;

    //just the gate, on the pen that is already there
    [MenuItem("Farm Game/Build Pen Gate")]
    public static void BuildGate()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        GameObject pen = scene.GetRootGameObjects().First(g => g.name == PenName);
        BoxCollider keepClear = Gate(pen.transform);

        //added to what the animals already walk round
        var data = new SerializedObject(pen.GetComponent<AnimalPen>());
        SerializedProperty list = data.FindProperty("obstacles");
        var obstacles = new List<Object>();
        for (int i = 0; i < list.arraySize; i++)
            if (list.GetArrayElementAtIndex(i).objectReferenceValue != null)
                obstacles.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);
        obstacles.Add(keepClear);
        list.arraySize = obstacles.Count;
        for (int i = 0; i < obstacles.Count; i++)
            list.GetArrayElementAtIndex(i).objectReferenceValue = obstacles[i];
        data.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    //two picket leaves between two posts in the gap by the trader, in the fence's own wood. Returns the doorway's
    //trigger box: the animals keep out of it, so the leaves never swing through one.
    private static BoxCollider Gate(Transform pen)
    {
        Transform old = pen.Find("Gate");
        if (old != null)
            Object.DestroyImmediate(old.gameObject);
        var wood = AssetDatabase.LoadAssetAtPath<GameObject>(Props + "fence_02.prefab").GetComponentInChildren<MeshRenderer>().sharedMaterial;
        Mesh leaf = ToolShopBuilder.SaveMesh(LeafMesh(), "PenGateLeaf");
        Mesh post = ToolShopBuilder.SaveMesh(PostMesh(), "PenGatePost");

        var gate = new GameObject("Gate").transform;
        gate.SetParent(pen, false);
        gate.position = new Vector3(Center.x - Size.x * 0.5f + 1.5f + GapWidth * 0.5f, 0f, Center.z + Size.y * 0.5f);
        float hinge = GapWidth * 0.5f - 0.05f;
        Part(gate, "West Post", post, wood, new Vector3(-GapWidth * 0.5f, 0f, 0f), 0f);
        Part(gate, "East Post", post, wood, new Vector3(GapWidth * 0.5f, 0f, 0f), 0f);
        Transform west = Part(gate, "West Leaf", leaf, wood, new Vector3(-hinge, 0f, 0f), 0f);
        Transform east = Part(gate, "East Leaf", leaf, wood, new Vector3(hinge, 0f, 0f), 180f);

        var data = new SerializedObject(gate.gameObject.AddComponent<PenGate>());
        data.FindProperty("westLeaf").objectReferenceValue = west;
        data.FindProperty("eastLeaf").objectReferenceValue = east;
        data.ApplyModifiedPropertiesWithoutUndo();

        var keepClear = new GameObject("Keep Clear").AddComponent<BoxCollider>();
        keepClear.transform.SetParent(gate, false);
        keepClear.isTrigger = true;
        keepClear.center = new Vector3(0f, 0.5f, -0.45f);
        keepClear.size = new Vector3(GapWidth, 1f, 0.9f);
        return keepClear;
    }

    private static Transform Part(Transform parent, string name, Mesh mesh, Material material, Vector3 position, float yaw)
    {
        var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        part.GetComponent<MeshFilter>().sharedMesh = mesh;
        part.GetComponent<MeshRenderer>().sharedMaterial = material;
        return part.transform;
    }

    //hinged at x = 0 and reaching along +x: two stiles, two rails and three pickets
    private static Mesh LeafMesh()
    {
        var mb = new ToolShopBuilder.MeshBuilder();
        foreach (float x in new[] { 0.035f, LeafWidth - 0.035f })
            FarmAnimalsBuilder.Box(mb, new Vector3(x, 0.5f, 0f), new Vector3(0.07f, 0.86f, 0.06f), Vector2.zero);
        foreach (float y in new[] { 0.28f, 0.74f })
            FarmAnimalsBuilder.Box(mb, new Vector3(LeafWidth * 0.5f, y, 0f), new Vector3(LeafWidth - 0.1f, 0.08f, 0.04f), Vector2.zero);
        for (int i = 1; i <= 3; i++)
            FarmAnimalsBuilder.Box(mb, new Vector3(LeafWidth * i / 4f, 0.5f, 0f), new Vector3(0.065f, 0.76f, 0.025f), Vector2.zero);
        return mb.ToMesh("PenGateLeaf");
    }

    //a little taller than the fence, with a cap
    private static Mesh PostMesh()
    {
        var mb = new ToolShopBuilder.MeshBuilder();
        FarmAnimalsBuilder.Box(mb, new Vector3(0f, 0.57f, 0f), new Vector3(0.11f, 1.14f, 0.11f), Vector2.zero);
        FarmAnimalsBuilder.Box(mb, new Vector3(0f, 1.17f, 0f), new Vector3(0.15f, 0.06f, 0.15f), Vector2.zero);
        return mb.ToMesh("PenGatePost");
    }

    private static void PlaceProp(Transform parent, string name, Vector3 position, float yaw, Vector3 solid)
    {
        var prop = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Props + name + ".prefab"));
        prop.transform.SetParent(parent, true);
        prop.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        Ground(prop);
        if (solid != Vector3.zero)
        {
            var blocker = new GameObject(name + " blocker").AddComponent<BoxCollider>();
            blocker.transform.SetParent(parent, true);
            blocker.transform.position = position + Vector3.up * solid.y * 0.5f;
            blocker.size = solid;
        }
    }

    //puts the lowest point of the model on the ground
    private static void Ground(GameObject item)
    {
        Renderer[] renderers = item.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return;
        float bottom = renderers.Min(r => r.bounds.min.y);
        item.transform.position += Vector3.up * -bottom;
    }

    private static void PlaceAnimal(Transform pen, GameObject prefab, string name, Vector3 position, float yaw)
    {
        var animal = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        animal.name = name;
        animal.transform.SetParent(pen, true);
        animal.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
    }

    //which of the three breeds this chicken is, shown in the editor too
    private static void Coat(Transform animal, int coat)
    {
        var look = animal.GetComponent<CoatLook>();
        look.Wear(coat);
        PrefabUtility.RecordPrefabInstancePropertyModifications(look);
        PrefabUtility.RecordPrefabInstancePropertyModifications(animal.GetComponentInChildren<Renderer>());
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
