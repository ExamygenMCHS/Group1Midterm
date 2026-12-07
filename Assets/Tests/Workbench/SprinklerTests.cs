using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

// Sprinklers: sold only by the wandering trader ($50 small, $150 medium, Equipment tab), locked until the well stands.
// In the hand a hologram snaps to the corner points between the plots (green: a click places it; red: no well, too far
// or taken). A small one waters the 2 x 2 plots around its corner, a medium one the 4 x 4, when placed, every new day
// after the tiles dry, and whenever a plot it covers is tilled. X picks one up (E and Space stay with the plots); placed ones stay across scene loads.
public class SprinklerTests : MidtermTestBase
{
    //the middle corner of the first field (tiles 1 x 1 m, 0.1 m apart, the first one centred on (0, 3))
    private static readonly Vector3 Centre = new Vector3(1.65f, 0f, 4.65f);

    private static SprinklerData Kind(string name)
    {
#if UNITY_EDITOR
        var data = UnityEditor.AssetDatabase.LoadAssetAtPath<SprinklerData>("Assets/Game/Data/Sprinklers/" + name + ".asset");
        Assert.IsNotNull(data, "missing sprinkler " + name);
        return data;
#else
        Assert.Ignore("sprinklers are loaded through the AssetDatabase");
        return null;
#endif
    }

    private static SprinklerData Small => Kind("Small Sprinkler");
    private static SprinklerData Medium => Kind("Medium Sprinkler");

    private static SprinklerField Field()
    {
        SprinklerField field = Object.FindAnyObjectByType<SprinklerField>();
        Assert.IsNotNull(field, "The Farm has the sprinklers");
        return field;
    }

    private static SprinklerPlacer Placer()
    {
        SprinklerPlacer placer = Object.FindAnyObjectByType<SprinklerPlacer>();
        Assert.IsNotNull(placer, "The Farm has the sprinkler placer");
        return placer;
    }

    private static StoreItemRow RowOf(SprinklerData kind)
    {
        StoreItemRow row = Shop().Rows.FirstOrDefault(r => r != null && r.GetKind() == StoreItemRow.RowKind.BuySprinkler && r.GetSprinkler() == kind);
        Assert.IsNotNull(row, "the trader has a row for the " + kind.displayName);
        return row;
    }

    private static FarmTileControl Tile(int number)
    {
        return (FarmTileControl)Tiles()[number - 1];
    }

    private static void TillAll()
    {
        foreach (Component tile in Tiles())
            if (Cond(tile) == "Grass")
                Call(tile, "InteractWithFarmTile");
    }

    //selects the bar slot that holds this sprinkler, like pressing its number key
    private static void HoldSprinkler(SprinklerData kind)
    {
        FarmBag bag = Bag();
        for (int i = 0; i < bag.GetBarSlotCount(); i++)
            if (bag.GetBarSlot(i).item == kind.item)
            {
                ((Hotbar)Hotbar()).SelectSlot(i);
                return;
            }
        Assert.Fail("no " + kind.displayName + " in the hotbar");
    }

    //with the sprinkler in the hand, the farmer near the corner and the aim on it: a click places it
    private static IEnumerator PlaceAt(SprinklerData kind, Vector3 corner)
    {
        HoldSprinkler(kind);
        yield return StandNear(corner, new Vector3(0.6f, 0f, -1.2f));
        Placer().SetAimOverride(corner);
        yield return null;
        Assert.IsTrue(Placer().IsAimGood(), "the aim is good: " + Placer().GetAimProblem());
        Assert.IsTrue(Placer().TryPlaceAtAim(), "the click places it");
        Placer().ClearAimOverride();
        yield return null;
    }

    private static int Watered(params int[] numbers)
    {
        return numbers.Count(n => Cond(Tile(n)) == "Watered");
    }

    [UnityTest]
    public IEnumerator Shop_SprinklerRows_AreLockedWithoutTheWell_AndUnlockWithIt()
    {
        StartBagSession(500);
        yield return LoadFarm();
        yield return OpenShop();
        Object.FindAnyObjectByType<ShopTabs>().ShowEquipment();
        foreach ((SprinklerData kind, int price) in new[] { (Small, 50), (Medium, 150) })
        {
            StoreItemRow row = RowOf(kind);
            Assert.AreEqual(ShopTabs.Tab.Equipment, ShopTabs.TabOf(row.GetKind()));
            Assert.IsTrue(row.gameObject.activeInHierarchy, kind.displayName + " is on the Equipment tab");
            Assert.AreEqual(price, row.GetUnitPrice());
            Assert.AreEqual(kind.displayName, row.transform.Find("Name").GetComponent<TMPro.TMP_Text>().text);
            Assert.AreSame(kind.item.itemSprite, row.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>().sprite);
            Assert.IsTrue(row.IsLocked(), "locked without the well");
            Assert.IsTrue(row.transform.Find("Icon/Lock").gameObject.activeSelf, "the lock shows");
            Assert.AreEqual("A well is required to use sprinklers", row.transform.Find("Owned").GetComponent<TMPro.TMP_Text>().text);
            Assert.IsFalse(ButtonNamed("Buy " + kind.displayName).interactable, "Buy is off");
            Assert.Less(row.GetComponent<CanvasGroup>().alpha, 1f, "the row is greyed out");
            Assert.IsFalse(Shop().BuySprinkler(kind, 1), "the store refuses too");
        }
        Assert.AreEqual(500, Fund, "nothing was paid");
        Assert.AreEqual(0, FarmItems().GetSprinklers(Small));
        StringAssert.Contains("unlocks sprinklers", Shop().Rows.First(r => r.GetKind() == StoreItemRow.RowKind.BuyWell)
            .transform.Find("Owned").GetComponent<TMPro.TMP_Text>().text, "the well row tells what it unlocks");

        FarmItems().SetWell(true);
        yield return null;
        foreach (SprinklerData kind in new[] { Small, Medium })
        {
            StoreItemRow row = RowOf(kind);
            Assert.IsFalse(row.IsLocked(), "unlocked with the well");
            Assert.IsFalse(row.transform.Find("Icon/Lock").gameObject.activeSelf, "the lock is gone");
            Assert.IsTrue(ButtonNamed("Buy " + kind.displayName).interactable);
            Assert.AreEqual(1f, row.GetComponent<CanvasGroup>().alpha);
            StringAssert.Contains(kind.description, row.transform.Find("Owned").GetComponent<TMPro.TMP_Text>().text);
        }
        StringAssert.Contains("sprinklers", Object.FindAnyObjectByType<Workbench>().Recipes
            .First(r => r.result == CraftingRecipe.Result.Well).description, "the well recipe tells it too");
    }

    [UnityTest]
    public IEnumerator Buying_PutsSprinklersInTheBag_AndCostsFiftyOrOneFifty()
    {
        StartBagSession(400);
        FarmItems().ownsWell = true;
        yield return LoadFarm();
        yield return OpenShop();
        Object.FindAnyObjectByType<ShopTabs>().ShowEquipment();
        RowOf(Small).SetQuantity(2);
        ButtonNamed("Buy Small Sprinkler").onClick.Invoke();
        yield return null;
        Assert.AreEqual(2, FarmItems().GetSprinklers(Small));
        Assert.AreEqual(300, Fund, "2 x $50");
        ButtonNamed("Buy Medium Sprinkler").onClick.Invoke();
        yield return null;
        Assert.AreEqual(1, FarmItems().GetSprinklers(Medium));
        Assert.AreEqual(150, Fund, "$150");
        Assert.AreEqual(2, InBag("Small Sprinkler"), "they show in the bag");
        Assert.AreEqual(1, InBag("Medium Sprinkler"));
        StringAssert.Contains("You have 2", RowOf(Small).transform.Find("Owned").GetComponent<TMPro.TMP_Text>().text);

        Assert.IsTrue(Shop().BuySprinkler(Medium, 1), "the last $150 buys a second medium one");
        Assert.AreEqual(0, Fund);
        Assert.IsFalse(Shop().BuySprinkler(Small, 1), "no money left");
        Assert.AreEqual(2, FarmItems().GetSprinklers(Small), "nothing was added");
        Assert.AreEqual(2, FarmItems().GetSprinklers(Medium));
    }

    [UnityTest]
    public IEnumerator Hologram_SnapsToACorner_RedWithoutWellOrOutOfReachOrTaken()
    {
        StartBagSession(0);
        FarmItems().AddSprinklers(Small, 2);
        yield return LoadFarm();
        Assert.AreEqual(25, Field().GetCorners().Count, "a 4 x 4 field has 5 x 5 corner points");
        HoldSprinkler(Small);
        yield return StandNear(Centre, new Vector3(0.6f, 0f, -1.2f));
        Placer().SetAimOverride(Centre + new Vector3(-0.2f, 0f, 0.15f));
        yield return null;
        Assert.AreSame(Small, Placer().GetKindInHand());
        Assert.IsTrue(Placer().IsAimVisible(), "the hologram shows");
        Assert.Less(Vector3.Distance(Centre, Placer().GetAimCorner().position), 0.01f, "snapped to the corner");
        Assert.IsTrue(Placer().GetHologram().gameObject.activeInHierarchy);
        Assert.AreEqual(SprinklerField.Problem.NoWell, Placer().GetAimProblem());
        Assert.IsFalse(Placer().IsAimGood());
        Assert.Greater(Placer().GetHologramColor().r, Placer().GetHologramColor().g, "red");
        Assert.IsFalse(Placer().TryPlaceAtAim(), "nothing is placed");
        StringAssert.Contains("A well is required to use sprinklers", HudMessage());
        Assert.AreEqual(0, Field().PlacedCount);

        FarmItems().SetWell(true);
        yield return null;
        Assert.IsTrue(Placer().IsAimGood(), "green with the well, in reach, on a free corner");
        Assert.Greater(Placer().GetHologramColor().g, Placer().GetHologramColor().r, "green");

        yield return StandNear(Centre, new Vector3(6f, 0f, -3f));
        Assert.AreEqual(SprinklerField.Problem.TooFar, Placer().GetAimProblem(), "too far from the farmer");
        Assert.IsFalse(Placer().IsAimGood());

        Placer().ClearAimOverride();
        yield return PlaceAt(Small, Centre);
        Assert.AreEqual(1, Field().PlacedCount);
        Placer().SetAimOverride(Centre);
        yield return null;
        Assert.AreEqual(SprinklerField.Problem.Occupied, Placer().GetAimProblem(), "a sprinkler is already there");
        Assert.IsFalse(Placer().TryPlaceAtAim());
        Assert.AreEqual(1, FarmItems().GetSprinklers(Small), "the second one stays in the bag");
        Placer().ClearAimOverride();

        //the southwest field's corners count too once it is owned
        FarmItems().ownsSouthwestField = true;
        FarmItems().inventoryChangedEvent.Invoke();
        yield return null;
        Assert.AreEqual(50, Field().GetCorners().Count, "the southwest field adds its own 25 corners");
    }

    [UnityTest]
    public IEnumerator SmallSprinkler_OnAnInnerCorner_WatersExactlyItsFourPlots()
    {
        StartBagSession(0);
        FarmItems().ownsWell = true;
        FarmItems().AddSprinklers(Small, 1);
        yield return LoadFarm();
        TillAll();
        yield return PlaceAt(Small, Centre);
        Assert.AreEqual(4, Watered(6, 7, 10, 11), "the 2 x 2 around the corner are watered");
        Assert.AreEqual(4, Tiles().Count(t => Cond(t) == "Watered"), "and no other plot");
        Assert.AreEqual(0, FarmItems().GetSprinklers(Small), "it left the bag");
        Assert.AreEqual(0, InBag("Small Sprinkler"));
        Assert.AreEqual(1, FarmItems().placedSprinklers.Count, "the inventory remembers it");
        Assert.AreEqual(Small, FarmItems().placedSprinklers[0].sprinkler);
        PlacedSprinkler placed = Object.FindAnyObjectByType<PlacedSprinkler>();
        Assert.IsNotNull(placed);
        Assert.Less(Vector3.Distance(Centre, placed.transform.position), 0.01f, "it stands on the corner");
        Assert.IsTrue(placed.IsSpraying, "it sprays as it waters");
        Assert.IsFalse(placed.GetComponentsInChildren<Collider>().Any(c => !c.isTrigger), "it never blocks the farmer");
    }

    [UnityTest]
    public IEnumerator MediumSprinkler_OnTheFieldsMiddleCorner_WatersAllSixteen()
    {
        StartBagSession(0);
        FarmItems().ownsWell = true;
        FarmItems().AddSprinklers(Medium, 1);
        yield return LoadFarm();
        TillAll();
        yield return PlaceAt(Medium, Centre);
        Assert.AreEqual(16, Tiles().Count(t => Cond(t) == "Watered"), "the whole 4 x 4 field");
        Assert.AreEqual(16, Field().TilesCoveredBy(Medium, Centre).Count);
        Assert.AreEqual(4, Field().TilesCoveredBy(Small, Centre).Count);
        Assert.AreEqual(1, Field().TilesCoveredBy(Small, Field().NearestCorner(new Vector3(-0.55f, 0f, 2.45f), 0.2f).position).Count,
            "an outer corner waters fewer plots");
    }

    [UnityTest]
    public IEnumerator NewDay_WatersAgainAfterTheTilesDry()
    {
        StartBagSession(0);
        FarmItems().ownsWell = true;
        FarmItems().AddSprinklers(Small, 1);
        yield return LoadFarm();
        TillAll();
        yield return PlaceAt(Small, Centre);
        Water(Tile(1));//watered by hand, not covered
        int waterings = 0;
        Field().wateredEvent.AddListener(() => waterings++);
        PassDays(DaysUntilRevert());
        yield return null;
        yield return null;
        Assert.AreEqual("Tilled", Cond(Tile(1)), "an uncovered plot dried");
        Assert.AreEqual(4, Watered(6, 7, 10, 11), "the covered plots dried too and were watered again");
        Assert.GreaterOrEqual(waterings, 1, "the sprinkler ran in the morning");

        //without the well nothing waters (guarded, though it cannot be bought then)
        FarmItems().ownsWell = false;
        PassDays(DaysUntilRevert());
        yield return null;
        yield return null;
        Assert.AreEqual(0, Watered(6, 7, 10, 11), "no well, no water");
    }

    [UnityTest]
    public IEnumerator TillingACoveredPlot_GetsItWatered()
    {
        StartBagSession(0);
        FarmItems().ownsWell = true;
        FarmItems().AddSprinklers(Small, 1);
        yield return LoadFarm();
        yield return PlaceAt(Small, Centre);
        Assert.AreEqual(0, Tiles().Count(t => Cond(t) == "Watered"), "grass is not watered");
        Call(Tile(6), "InteractWithFarmTile");//tilled
        Call(Tile(1), "InteractWithFarmTile");
        yield return null;
        yield return null;
        Assert.AreEqual("Watered", Cond(Tile(6)), "a covered plot is watered as soon as it is tilled");
        Assert.AreEqual("Tilled", Cond(Tile(1)), "an uncovered one is not");
    }

    private static IEnumerator Press(Key key)
    {
        SendInputToGameView();
        yield return Task2MinimapAndEnergyTests.PressKey(Keyboard.current ?? InputSystem.AddDevice<Keyboard>(), key);
    }

    [UnityTest]
    public IEnumerator PickUp_WithF_ReturnsItToTheBag()
    {
        StartBagSession(0);
        FarmItems().ownsWell = true;
        FarmItems().AddSprinklers(Small, 1);
        yield return LoadFarm();
        yield return PlaceAt(Small, Centre);
        PlacedSprinkler placed = Object.FindAnyObjectByType<PlacedSprinkler>();
        Assert.IsNull(placed.GetComponent<WorldInteractable>(), "a sprinkler never takes E from the plots");

        yield return StandNear(placed.transform.position, new Vector3(3f, 0f, -3f));
        Assert.IsNull(Placer().SprinklerInReach(), "too far away");
        Assert.IsFalse(Placer().IsPickupHintShown());
        yield return Press(Key.X);
        Assert.AreEqual(1, Field().PlacedCount, "X far from it does nothing");

        Hold("Hoe");
        yield return StandNear(placed.transform.position, new Vector3(0.35f, 0f, -0.2f));
        Assert.AreSame(placed, Placer().SprinklerInReach(), "the sprinkler is in reach");
        Assert.IsTrue(Placer().IsPickupHintShown(), "the X hint shows");
        StringAssert.Contains("Pick up sprinkler", GameObject.Find("Sprinkler Pickup Hint").GetComponent<TMPro.TMP_Text>().text);
        StringAssert.Contains(">X<", GameObject.Find("Sprinkler Pickup Hint").GetComponent<TMPro.TMP_Text>().text);
        yield return Press(Key.F);
        Assert.AreEqual(1, Field().PlacedCount, "F fast-forwards the clock and leaves the sprinkler alone");
        yield return Press(Key.X);
        yield return null;
        Assert.AreEqual(1, FarmItems().GetSprinklers(Small), "back in the bag");
        Assert.AreEqual(1, InBag("Small Sprinkler"));
        Assert.AreEqual(0, FarmItems().placedSprinklers.Count);
        Assert.AreEqual(0, Field().PlacedCount);
        Assert.IsNull(Object.FindAnyObjectByType<PlacedSprinkler>(), "gone from the farm");
        Assert.IsFalse(Field().IsOccupied(Field().CornerKey(Centre)), "the corner is free again");
        Assert.IsFalse(Placer().IsPickupHintShown(), "the hint goes with it");
    }

    [UnityTest]
    public IEnumerator NextToASprinkler_SpaceAndEStillWorkThePlot()
    {
        StartBagSession(0);
        OwnTools();
        AddSeeds("Sunflower", 2);
        FarmItems().ownsWell = true;
        FarmItems().AddSprinklers(Small, 1);
        yield return LoadFarm();
        yield return PlaceAt(Small, Centre);
        PlacedSprinkler placed = Object.FindAnyObjectByType<PlacedSprinkler>();

        //on a plot beside the sprinkler's corner: the farmer's own tile check finds the plot, not the sprinkler
        yield return StandNear(Tile(6).transform.position, Vector3.zero);
        var cur = (GameObject)Call(InteractPoint(), "GetCurTile");
        Assert.IsNotNull(cur, "the interact point still finds a plot next to the sprinkler");
        FarmTileControl tile = cur.GetComponent<FarmTileControl>();
        Assert.Less(placed.GroundDistance(tile.transform.position), 1f, "a plot right beside the sprinkler");
        Assert.AreSame(placed, Placer().SprinklerInReach(), "X could pick it up from here");
        WorldInteractor player = Object.FindAnyObjectByType<WorldInteractor>();

        Hold("Hoe");
        Assert.IsFalse(player.ClaimsInteractKey(), "E is not taken by the sprinkler");
        yield return Press(Key.Space);
        yield return WaitForPlayerIdle();
        yield return null;
        Assert.AreNotEqual("Grass", Cond(tile), "Space tilled the plot");

        if (Cond(tile) != "Watered")
            Water(tile);//a plot outside the small sprinkler's 2 x 2
        int plants = PlantsParent().childCount;
        Hold("SeedBag");
        Assert.IsFalse(player.ClaimsInteractKey(), "E plants, the sprinkler does not take it");
        yield return Press(Key.E);
        yield return WaitForPlayerIdle();
        Assert.AreEqual(plants + 1, PlantsParent().childCount, "E planted next to the sprinkler");

        Hold("Sickle");
        Assert.IsFalse(player.ClaimsInteractKey(), "with the sickle E is left for harvesting");
        yield return Press(Key.E);
        yield return WaitForPlayerIdle();
        Assert.AreEqual(1, Field().PlacedCount, "E never picks the sprinkler up");
        Assert.AreEqual(0, FarmItems().GetSprinklers(Small));
    }

    [UnityTest]
    public IEnumerator PlacedSprinklers_StayAcrossASceneReload()
    {
        StartBagSession(0);
        FarmItems().ownsWell = true;
        FarmItems().AddSprinklers(Medium, 1);
        yield return LoadFarm();
        yield return PlaceAt(Medium, Centre);
        yield return LoadFarm();//a trip away and back
        PlacedSprinkler[] placed = Object.FindObjectsByType<PlacedSprinkler>(FindObjectsSortMode.None);
        Assert.AreEqual(1, placed.Length, "it stands again");
        Assert.AreSame(Medium, placed[0].Kind);
        Assert.Less(Vector3.Distance(Centre, placed[0].transform.position), 0.01f, "on its corner");
        Assert.AreEqual(0, FarmItems().GetSprinklers(Medium), "not back in the bag");
        Call(Tile(16), "InteractWithFarmTile");
        yield return null;
        yield return null;
        Assert.AreEqual("Watered", Cond(Tile(16)), "and it still waters");
    }
}
