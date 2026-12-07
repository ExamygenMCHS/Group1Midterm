using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// The well by the cabin is an upgrade, like the southwest field: a new farm has none (the pond fills the can), and it
// goes up at once when it is bought from the trader ($100, Equipment tab) or built at the workbench (5 wood + 10
// stone). Either way blocks the other, and once it stands it fills the watering can.
public class WellTests : MidtermTestBase
{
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

    private static WellUpgrade Upgrade()
    {
        WellUpgrade upgrade = Object.FindAnyObjectByType<WellUpgrade>();
        Assert.IsNotNull(upgrade, "The Farm has the well upgrade");
        return upgrade;
    }

    private static GameObject WellModel()
    {
        return GameObject.Find("FarmScenery").transform.Find("Props/Well").gameObject;
    }

    private static WaterSource WellWater()
    {
        return FindInScene("Well Water").GetComponent<WaterSource>();
    }

    private static Workbench Bench()
    {
        Workbench bench = Object.FindAnyObjectByType<Workbench>();
        Assert.IsNotNull(bench, "The Farm's cabin has a workbench");
        return bench;
    }

    private static CraftingRecipe WellRecipe()
    {
        CraftingRecipe well = Bench().Recipes.FirstOrDefault(r => r != null && r.result == CraftingRecipe.Result.Well);
        Assert.IsNotNull(well, "the workbench has the well recipe");
        return well;
    }

    private static StoreItemRow WellRow()
    {
        StoreItemRow row = Shop().Rows.FirstOrDefault(r => r != null && r.GetKind() == StoreItemRow.RowKind.BuyWell);
        Assert.IsNotNull(row, "the trader has a well row");
        return row;
    }

    private static void AssertWellStands(string why)
    {
        Assert.IsTrue(Upgrade().IsShown, why);
        Assert.IsTrue(WellModel().activeInHierarchy, why + ": the well model");
        Assert.IsTrue(WellModel().GetComponent<Collider>().enabled, why + ": its collider");
        Assert.IsTrue(WellWater().isActiveAndEnabled, why + ": its water");
    }

    private static void EmptyTheCan()
    {
        WateringCanTank tank = Object.FindAnyObjectByType<WateringCanTank>();
        while (!tank.IsEmpty())
            tank.TryUseWater();
    }

    //E at a water source, with the can in the hand
    private static IEnumerator FillAt(Vector3 spot)
    {
        Hold("WateringCan");
        yield return StandNear(spot, Vector3.zero);
        WorldInteractor player = Object.FindAnyObjectByType<WorldInteractor>();
        Assert.IsInstanceOf<WaterSource>(player.GetTarget(), "a water source is in reach");
        Assert.IsTrue(player.Interact(), "E fills the can");
        yield return null;
    }

    private static IEnumerator OpenBench()
    {
        Workbench bench = Bench();
        BoxCollider box = bench.GetComponent<BoxCollider>();
        yield return StandNear(bench.transform.TransformPoint(new Vector3(box.center.x, 0f, -box.size.z / 2f - 0.45f)), Vector3.zero);
        WorldInteractor player = Object.FindAnyObjectByType<WorldInteractor>();
        Assert.AreSame(bench, player.GetTarget(), "standing in front of the bench");
        Assert.IsTrue(player.Interact(), "E opens the crafting window");
        yield return null;
        Assert.IsTrue(bench.IsOpen);
    }

    [UnityTest]
    public IEnumerator NewFarm_HasNoWell_AndThePondStillFillsTheCan()
    {
        StartBagSession(0);
        yield return LoadFarm();
        Assert.IsFalse(FarmItems().ownsWell, "a new farm owns no well");
        Assert.IsFalse(Upgrade().IsShown);
        Assert.IsFalse(WellModel().activeInHierarchy, "the well model is gone");
        Assert.IsFalse(WellWater().gameObject.activeInHierarchy, "and so is its water");
        var sources = Object.FindObjectsByType<WaterSource>(FindObjectsSortMode.None);
        Assert.AreEqual(1, sources.Length, "only the pond");
        Assert.AreEqual("Pond Water", sources[0].name);
        Assert.AreEqual("the pond", WaterSource.WhereToFill(), "the hints point at the pond only");

        //no invisible wall: nothing solid is left where the well stood
        Collider[] there = Physics.OverlapSphere(WellModel().transform.position + Vector3.up * 0.8f, 0.5f);
        Assert.IsFalse(there.Any(c => !c.isTrigger && c.transform.IsChildOf(WellModel().transform)), "the well's collider went with it");

        EmptyTheCan();
        yield return FillAt(new Vector3(7.2f, 0f, 7.0f));
        Assert.AreEqual(CanCapacity(), CanWater(), "filled at the pond");
    }

    [UnityTest]
    public IEnumerator BuyingTheWell_AtTheTrader_PutsItUp_AndTheRowSaysOwned()
    {
        StartBagSession(130);
        yield return LoadFarm();
        yield return OpenShop();
        Object.FindAnyObjectByType<ShopTabs>().ShowEquipment();
        StoreItemRow row = WellRow();
        Assert.AreEqual(ShopTabs.Tab.Equipment, ShopTabs.TabOf(row.GetKind()));
        Assert.IsTrue(row.gameObject.activeInHierarchy, "on the Equipment tab");
        Assert.AreEqual(100, global::FarmFund.WellPrice);
        Assert.AreEqual(100, row.GetUnitPrice());
        Assert.IsNotNull(row.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>().sprite);
        Assert.AreEqual("IconWell", row.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>().sprite.texture.name);

        ButtonNamed("Buy Well").onClick.Invoke();
        yield return null;
        Assert.IsTrue(FarmItems().ownsWell, "bought");
        Assert.AreEqual(30, Fund, "$100 is paid");
        AssertWellStands("the well goes up at once");
        Assert.AreEqual("Owned", WellRow().transform.Find("Owned").GetComponent<TMPro.TMP_Text>().text);
        Assert.AreEqual("Owned", TextOf("Buy WellText"));

        ButtonNamed("Buy Well").onClick.Invoke();//a second well is refused
        Assert.AreEqual(30, Fund, "nothing more is paid");
        Object.FindAnyObjectByType<TraderShopPanel>().Close();
        yield return null;
        yield return null;

        //the workbench cannot build it any more
        FarmItems().AddResource(Resource("Wood"), 5);
        FarmItems().AddResource(Resource("Stone"), 10);
        yield return OpenBench();
        CraftingRecipe recipe = WellRecipe();
        WorkbenchPanel.Row benchRow = Bench().Window.RowOf(recipe);
        Assert.AreEqual("Owned", benchRow.craftLabel.text);
        Assert.IsFalse(benchRow.craftButton.interactable);
        Assert.IsFalse(Bench().Window.Craft(recipe));
        Assert.AreEqual(5, FarmItems().GetResource(Resource("Wood")), "nothing is taken");
        Assert.AreEqual(10, FarmItems().GetResource(Resource("Stone")));
        Bench().Window.Close();
        yield return null;
    }

    [UnityTest]
    public IEnumerator CraftingTheWell_AtTheWorkbench_PutsItUp_AndTheTraderSaysOwned()
    {
        StartBagSession(500);
        ResourceData wood = Resource("Wood"), stone = Resource("Stone");
        FarmItems().AddResource(wood, 5);
        FarmItems().AddResource(stone, 10);
        yield return LoadFarm();
        Assert.IsFalse(Upgrade().IsShown);
        CraftingRecipe recipe = WellRecipe();
        Assert.AreSame(recipe, Bench().Recipes[1], "the second recipe, after the field deed");
        Assert.AreEqual("Well", recipe.displayName);
        Assert.AreEqual(2, recipe.ingredients.Count);
        Assert.IsTrue(recipe.ingredients.Any(i => i.resource == wood && i.amount == 5), "5 wood");
        Assert.IsTrue(recipe.ingredients.Any(i => i.resource == stone && i.amount == 10), "10 stone");
        Assert.IsNotNull(recipe.icon);
        Assert.AreEqual("IconWell", recipe.icon.texture.name);

        yield return OpenBench();
        WorkbenchPanel.Row row = Bench().Window.RowOf(recipe);
        Assert.IsTrue(row.craftButton.interactable, "Craft is ready");
        row.craftButton.onClick.Invoke();
        yield return null;
        Assert.IsTrue(FarmItems().ownsWell, "built");
        Assert.AreEqual(0, FarmItems().GetResource(wood), "the wood is used up");
        Assert.AreEqual(0, FarmItems().GetResource(stone), "the stone is used up");
        Assert.AreEqual(500, Fund, "no money is involved");
        Assert.AreEqual("Owned", row.craftLabel.text);
        Assert.IsFalse(row.craftButton.interactable);
        StringAssert.Contains("Well built", Bench().Window.Message);
        AssertWellStands("the well goes up at once");
        Assert.IsFalse(FarmItems().ownsSouthwestField, "the field deed is a recipe of its own");
        Bench().Window.Close();
        yield return null;
        yield return null;

        //the trader does not sell it any more
        yield return OpenShop();
        Object.FindAnyObjectByType<ShopTabs>().ShowEquipment();
        Assert.AreEqual("Owned", WellRow().transform.Find("Owned").GetComponent<TMPro.TMP_Text>().text);
        Assert.IsFalse(Shop().BuyWell(), "a second well is refused");
        Assert.AreEqual(500, Fund);
    }

    [UnityTest]
    public IEnumerator OwnedWell_FillsTheCan_AndStaysAcrossTrips()
    {
        StartBagSession(0);
        FarmItems().ownsWell = true;//bought on an earlier visit: the Farm Fund keeps it
        yield return LoadFarm();
        AssertWellStands("an owned well stands when the farm loads");
        Assert.AreEqual("the well or the pond", WaterSource.WhereToFill());
        EmptyTheCan();
        Hold("WateringCan");
        yield return StandNear(WellWater().transform.position, new Vector3(1.2f, 0f, -0.6f));
        WorldInteractor player = Object.FindAnyObjectByType<WorldInteractor>();
        Assert.AreSame(WellWater(), player.GetTarget(), "the well is in reach");
        Assert.AreEqual("Fill the watering can at the well", WellWater().GetPrompt(player));
        Assert.IsTrue(player.Interact());
        yield return null;
        Assert.AreEqual(CanCapacity(), CanWater(), "filled at the well");
    }
}
