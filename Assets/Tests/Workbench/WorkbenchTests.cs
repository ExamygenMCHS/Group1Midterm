using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

// The workbench in the farm cabin: E opens a crafting window like the trader's shop, and the southwest field deed is
// crafted from 20 wood + 20 stone, taken from the bag first, then from the chest. Crafting opens the 16 new plots
// at once; a deed that is owned already (bought at the trader) cannot be crafted again.
public class WorkbenchTests : MidtermTestBase
{
    private Keyboard keyboard;
    private InputSettings.BackgroundBehavior previousBackground;

    [SetUp]
    public void SetUpKeyboard()
    {
        SendInputToGameView();
        previousBackground = InputSystem.settings.backgroundBehavior;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        keyboard = InputSystem.AddDevice<Keyboard>();
        keyboard.MakeCurrent();
    }

    [TearDown]
    public void RestoreKeyboard()
    {
        InputSystem.RemoveDevice(keyboard);
        InputSystem.settings.backgroundBehavior = previousBackground;
    }

    private IEnumerator Press(Key key)
    {
        yield return Task2MinimapAndEnergyTests.PressKey(keyboard, key);
    }

    private static ResourceData Resource(string name)
    {
#if UNITY_EDITOR
        var data = UnityEditor.AssetDatabase.LoadAssetAtPath<ResourceData>("Assets/Game/Data/Harvesting/" + name + ".asset");
        Assert.IsNotNull(data, "missing resource " + name);
        return data;
#else
        Assert.Ignore("resources are loaded through the AssetDatabase");
        return null;
#endif
    }

    private static Workbench Bench()
    {
        Workbench bench = Object.FindAnyObjectByType<Workbench>();
        Assert.IsNotNull(bench, "The Farm's cabin has a workbench");
        return bench;
    }

    private static CraftingRecipe Deed()
    {
        CraftingRecipe deed = Bench().Recipes.FirstOrDefault(r => r != null && r.result == CraftingRecipe.Result.FieldDeed);
        Assert.IsNotNull(deed, "the workbench has the field deed recipe");
        return deed;
    }

    private static WorldInteractor Player()
    {
        return Object.FindAnyObjectByType<WorldInteractor>();
    }

    private static IEnumerator Teleport(Vector3 position)
    {
        Rigidbody rb = GameObject.Find("Player").GetComponent<Rigidbody>();
        position.y = rb.position.y;
        rb.position = position;
        rb.transform.position = position;
        rb.linearVelocity = Vector3.zero;
        yield return new WaitForFixedUpdate();
        yield return null;
    }

    //in front of the bench (its front is its local -z), in the middle of the bench and anvil
    private static Vector3 FrontOfBench()
    {
        BoxCollider box = Bench().GetComponent<BoxCollider>();
        return Bench().transform.TransformPoint(new Vector3(box.center.x, 0f, -box.size.z / 2f - 0.45f));
    }

    //walks up to the bench and presses E
    private IEnumerator OpenBench()
    {
        yield return Teleport(FrontOfBench());
        Assert.AreSame(Bench(), Player().GetTarget(), "standing in front of the bench, E belongs to it");
        yield return Press(Key.E);
        Assert.IsTrue(Bench().IsOpen, "E opens the crafting window");
        Assert.IsTrue(WorkbenchPanel.IsAnyOpen);
    }

    private static int Tiles()
    {
        return Object.FindObjectsByType<FarmTileControl>(FindObjectsInactive.Exclude).Length;
    }

    private static int SouthwestTiles()
    {
        return Object.FindObjectsByType<FarmTileControl>(FindObjectsInactive.Exclude).Count(t => t.name.StartsWith("Southwest Tile"));
    }

    [UnityTest]
    public IEnumerator Cabin_HasOneWorkbench_InsideAndClearOfTheFurniture()
    {
        StartBagSession(0);
        yield return LoadFarm();
        Assert.AreEqual(1, Object.FindObjectsByType<Workbench>(FindObjectsInactive.Include).Length, "exactly one workbench");
        FarmCabin cabin = Object.FindAnyObjectByType<FarmCabin>();
        Assert.AreSame(cabin, Bench().GetComponentInParent<FarmCabin>(), "it is part of the cabin");
        Bounds bench = Bench().GetComponent<BoxCollider>().bounds;
        Assert.IsFalse(Bench().GetComponent<BoxCollider>().isTrigger, "the player cannot walk through it");
        foreach (float x in new[] { bench.min.x, bench.max.x })
            foreach (float z in new[] { bench.min.z, bench.max.z })
                Assert.IsTrue(cabin.Contains(new Vector3(x, 0f, z)), "the bench stands inside the walls");

        Bounds chest = Object.FindAnyObjectByType<StorageChest>().GetComponent<BoxCollider>().bounds;
        Assert.IsFalse(bench.Intersects(chest), "clear of the chest");
        foreach (Collider c in Object.FindAnyObjectByType<CabinStove>().GetComponentsInChildren<Collider>())
            Assert.IsFalse(bench.Intersects(c.bounds), "clear of the stove");
        Bounds bed = GameObject.Find("SleepArea").GetComponent<BoxCollider>().bounds;
        bed.Expand(new Vector3(0.6f, 0f, 0.6f));//room to walk to the bed
        Assert.IsFalse(bench.Intersects(bed), "clear of the bed");
        Transform doorInside = cabin.transform.Find("Markers/Door Inside");
        Vector3 door = doorInside.position;
        Assert.Greater(Vector2.Distance(new Vector2(door.x, door.z), new Vector2(bench.ClosestPoint(door).x, bench.ClosestPoint(door).z)), 1.5f,
            "the way in from the door stays open");

        //the prompt is the bench's in front of it, and nothing at all from the far side of the wall
        yield return Teleport(FrontOfBench());
        Assert.AreSame(Bench(), Player().GetTarget());
        Assert.AreEqual("Use the workbench", Bench().GetPrompt(Player()));
        Vector3 behindWall = Bench().transform.TransformPoint(new Vector3(0.23f, 0f, 1.05f));
        Assert.IsFalse(cabin.Contains(behindWall), "that spot is outside the cabin");
        Assert.LessOrEqual(Bench().DistanceOutsideReach(behindWall), 0f, "and close enough to reach through the wall");
        yield return Teleport(behindWall);
        Assert.IsNull(Bench().GetPrompt(Player()), "no prompt from outside the cabin");
        Assert.AreNotSame(Bench(), Player().GetTarget());
    }

    [UnityTest]
    public IEnumerator Craft_WithTwentyWoodAndStoneInTheBag_UnlocksTheField()
    {
        StartBagSession(0);
        ResourceData wood = Resource("Wood"), stone = Resource("Stone");
        FarmItems().AddResource(wood, 20);
        FarmItems().AddResource(stone, 20);
        yield return LoadFarm();
        Assert.AreEqual(16, Tiles());
        CraftingRecipe deed = Deed();
        Assert.AreEqual(2, deed.ingredients.Count);
        Assert.IsTrue(deed.ingredients.Any(i => i.resource == wood && i.amount == 20), "20 wood");
        Assert.IsTrue(deed.ingredients.Any(i => i.resource == stone && i.amount == 20), "20 stone");

        yield return OpenBench();
        Assert.IsFalse(Object.FindAnyObjectByType<PlayerMove>().enabled, "the farmer waits while the window is open");
        WorkbenchPanel.Row row = Bench().Window.RowOf(deed);
        Assert.IsNotNull(row, "the window has a row for the deed");
        Assert.IsTrue(row.craftButton.interactable, "Craft is ready");
        Assert.AreEqual("Craft", row.craftLabel.text);
        Assert.AreEqual("20/20", row.costLabels[0].text);

        int fund = Fund;
        row.craftButton.onClick.Invoke();
        yield return null;
        Assert.IsTrue(FarmItems().ownsSouthwestField, "the deed is the player's");
        Assert.AreEqual(16, SouthwestTiles(), "the 16 new plots are laid out at once");
        Assert.AreEqual(32, Tiles());
        Assert.AreEqual(0, FarmItems().GetResource(wood), "the wood is used up");
        Assert.AreEqual(0, FarmItems().GetResource(stone), "the stone is used up");
        Assert.AreEqual(0, InBag("Wood"), "the bag shows none left");
        Assert.AreEqual(fund, Fund, "no money is involved");
        Assert.AreEqual("Owned", row.craftLabel.text);
        Assert.IsFalse(row.craftButton.interactable);
        StringAssert.Contains("Southwest field unlocked", Bench().Window.Message);
    }

    [UnityTest]
    public IEnumerator Craft_WhenShort_IsRefused_AndTakesNothing()
    {
        StartBagSession(0);
        ResourceData wood = Resource("Wood"), stone = Resource("Stone");
        FarmItems().AddResource(wood, 12);
        FarmItems().AddResource(stone, 20);
        yield return LoadFarm();
        yield return OpenBench();
        CraftingRecipe deed = Deed();
        WorkbenchPanel.Row row = Bench().Window.RowOf(deed);
        Assert.IsFalse(row.craftButton.interactable, "Craft waits until there is enough");
        Assert.AreEqual("Craft", row.craftLabel.text);
        int woodIndex = deed.ingredients.FindIndex(i => i.resource == wood);
        Assert.AreEqual("12/20", row.costLabels[woodIndex].text);
        Assert.Greater(row.costLabels[woodIndex].color.r, row.costLabels[woodIndex].color.g + 0.3f, "the short cost is red");

        row.craftButton.onClick.Invoke();//as if the button were pressed anyway
        Assert.IsFalse(Bench().Window.Craft(deed));
        yield return null;
        Assert.IsFalse(FarmItems().ownsSouthwestField);
        Assert.AreEqual(12, FarmItems().GetResource(wood), "nothing is taken");
        Assert.AreEqual(20, FarmItems().GetResource(stone), "not even the stone");
        Assert.AreEqual(16, Tiles());
        StringAssert.Contains("8 more wood", Bench().Window.Message);
    }

    [UnityTest]
    public IEnumerator Craft_TakesFromTheBagFirst_ThenTheChest()
    {
        StartBagSession(0);
        ResourceData wood = Resource("Wood"), stone = Resource("Stone");
        FarmItems().AddResource(wood, 20);
        FarmItems().AddResource(stone, 23);
        yield return LoadFarm();
        Assert.IsTrue(FarmItems().StoreResourceInChest(wood, 10), "10 wood in the bag, 10 in the chest");
        Assert.IsTrue(FarmItems().StoreResourceInChest(stone, 15), "8 stone in the bag, 15 in the chest");
        yield return OpenBench();
        WorkbenchPanel.Row row = Bench().Window.RowOf(Deed());
        Assert.IsTrue(row.craftButton.interactable, "bag and chest together are enough");
        int chestEvents = 0;
        FarmItems().chestChangedEvent.AddListener(() => chestEvents++);

        row.craftButton.onClick.Invoke();
        yield return null;
        Assert.IsTrue(FarmItems().ownsSouthwestField);
        Assert.AreEqual(0, FarmItems().GetResource(wood), "the bag's wood went first");
        Assert.AreEqual(0, FarmItems().GetChestResource(wood), "then the chest's");
        Assert.AreEqual(0, FarmItems().GetResource(stone), "the bag's 8 stone went first");
        Assert.AreEqual(3, FarmItems().GetChestResource(stone), "then 12 of the chest's 15");
        Assert.AreEqual(1, chestEvents, "the chest heard about it");
        Assert.AreEqual(32, Tiles());
    }

    [UnityTest]
    public IEnumerator Deed_BoughtAtTheTrader_CannotBeCraftedAgain()
    {
        StartBagSession(global::FarmFund.FieldDeedPrice);
        ResourceData wood = Resource("Wood"), stone = Resource("Stone");
        FarmItems().AddResource(wood, 20);
        FarmItems().AddResource(stone, 20);
        yield return LoadFarm();
        yield return OpenShop();
        Object.FindAnyObjectByType<ShopTabs>().ShowEquipment();
        ButtonNamed("Buy Field Deed").onClick.Invoke();
        Assert.IsTrue(FarmItems().ownsSouthwestField, "bought at the trader");
        Object.FindAnyObjectByType<TraderShopPanel>().Close();
        yield return null;
        yield return null;

        yield return OpenBench();
        CraftingRecipe deed = Deed();
        WorkbenchPanel.Row row = Bench().Window.RowOf(deed);
        Assert.AreEqual("Owned", row.craftLabel.text);
        Assert.IsFalse(row.craftButton.interactable);
        Assert.IsFalse(Bench().Window.Craft(deed), "a second deed is refused");
        Assert.AreEqual(20, FarmItems().GetResource(wood), "nothing is taken");
        Assert.AreEqual(20, FarmItems().GetResource(stone));
        Assert.AreEqual(32, Tiles(), "still one southwest field");
    }

    [UnityTest]
    public IEnumerator Esc_ClosesTheWindow_AndGivesTheControlsBack()
    {
        StartBagSession(0);
        yield return LoadFarm();
        yield return OpenBench();
        Assert.IsFalse(Object.FindAnyObjectByType<PlayerMove>().enabled);
        Assert.IsFalse(Player().enabled, "E waits too");
        Assert.IsNull(Bench().GetPrompt(Player()), "no prompt while the window is open");

        yield return Press(Key.Escape);
        Assert.IsFalse(Bench().IsOpen, "Esc closes the window");
        Assert.IsFalse(WorkbenchPanel.IsAnyOpen);
        Assert.IsTrue(Object.FindAnyObjectByType<PlayerMove>().enabled, "the farmer can walk again");
        Assert.IsTrue(Player().enabled);
        Assert.IsTrue(Object.FindAnyObjectByType<Hotbar>().enabled);
        Assert.AreEqual("Use the workbench", Bench().GetPrompt(Player()), "the prompt is back");

        //the X closes it as well, and E opens it again
        yield return Press(Key.E);
        Assert.IsTrue(Bench().IsOpen);
        Bench().Window.Close();
        yield return null;
        Assert.IsFalse(WorkbenchPanel.IsAnyOpen);
        Assert.IsTrue(Object.FindAnyObjectByType<PlayerMove>().enabled);
    }
}
