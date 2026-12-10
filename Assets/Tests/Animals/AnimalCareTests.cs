using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

// Looking after the animals: the bucket and shears from the trader, milking, shearing, the feeding trough and its
// babies, the eggs, selling it all, and the herd being the same after a trip.
public class AnimalCareTests : MidtermTestBase
{
    private static AnimalHerd Herd()
    {
        AnimalHerd herd = Object.FindAnyObjectByType<AnimalHerd>();
        Assert.IsNotNull(herd, "The Farm has an animal herd");
        return herd;
    }

    private static AnimalData Kind(FarmAnimal.Species species) { return Herd().Kinds.First(k => k.species == species); }

    private static int Count(FarmAnimal.Species species) { return Herd().Count(Kind(species)); }

    private static FarmAnimal First(FarmAnimal.Species species) { return Herd().Herd.First(a => a.Kind == species); }

    private static ResourceData Product(FarmAnimal.Species species) { return Kind(species).product; }

    private static WorldInteractor Farmer() { return Object.FindAnyObjectByType<WorldInteractor>(); }

    private static FeedingTrough Trough() { return Object.FindAnyObjectByType<FeedingTrough>(); }

    // a new game on the farm
    private static IEnumerator NewFarm()
    {
        StartSession(100, 0);
        yield return LoadFarm();
    }

    // one meal of each favorite crop out of the bag and into the trough
    private static void Feed()
    {
        AddHarvest("Wheat", 2);
        AddHarvest("Cabbage", 1);
        AddHarvest("Corn", 1);
        Trough().Interact(Farmer());
    }

    private static IEnumerator Take(FarmAnimal animal, ToolManager.ToolType tool)
    {
        FarmItems().AddTool(tool);
        yield return null;
        Hold(tool.ToString());
        yield return null;
        animal.GetComponent<AnimalProduce>().Interact(Farmer());
        yield return WaitForPlayerIdle();
    }

    [UnityTest]
    public IEnumerator TheTraderSellsTheBucketAndShears_ForFiftyEach()
    {
        StartSession(120, 0);
        yield return LoadFarm();
        yield return OpenShop();
        foreach (string name in new[] { "Bucket", "Shears" })
        {
            StoreItemRow row = Shop().Rows.FirstOrDefault(r => r != null && r.name == "Row - " + name);
            Assert.IsNotNull(row, "the shop has a " + name + " row");
            Assert.AreEqual(50, row.GetUnitPrice());
            Assert.AreEqual(ShopTabs.Tab.Equipment, ShopTabs.TabOf(row.GetKind()));
            Assert.AreSame(row, ButtonNamed("Buy " + name).onClick.GetPersistentTarget(0));
            ButtonNamed("Buy " + name).onClick.Invoke();
            ButtonNamed("Buy " + name).onClick.Invoke();//a second one is refused
        }
        Assert.AreEqual(20, Fund);
        yield return null;
        Hotbar hotbar = Object.FindAnyObjectByType<Hotbar>();
        ToolManager tools = Object.FindAnyObjectByType<ToolManager>();
        foreach (ToolManager.ToolType tool in new[] { ToolManager.ToolType.Bucket, ToolManager.ToolType.Shears })
        {
            Assert.IsTrue(hotbar.SelectItem(tool), tool + " is in the hotbar");
            yield return null;
            Assert.AreEqual(tool, tools.GetCurToolObject().GetComponent<HeldTool>().toolType, "the farmer carries it");
        }
    }

    [UnityTest]
    public IEnumerator MilkingACow_TakesTheBucket_AndWorksOnceADay()
    {
        yield return NewFarm();
        FarmAnimal cow = First(FarmAnimal.Species.Cow);
        AnimalProduce udder = cow.GetComponent<AnimalProduce>();
        Assert.IsFalse(udder.CanInteract(Farmer()), "not with the hoe");
        StringAssert.Contains("Hold the bucket", udder.GetPrompt(Farmer()));

        yield return Take(cow, ToolManager.ToolType.Bucket);
        Assert.AreEqual(1, FarmItems().GetResource(Product(FarmAnimal.Species.Cow)));
        Assert.AreEqual(1, InBag("Milk"));
        Assert.IsFalse(udder.CanInteract(Farmer()), "already milked today");

        AdvanceDays(1);
        Assert.IsTrue(udder.CanInteract(Farmer()), "milk again the next day");
    }

    [UnityTest]
    public IEnumerator ShearingASheep_LeavesItShorn_ForThreeDays()
    {
        yield return NewFarm();
        FarmAnimal sheep = First(FarmAnimal.Species.Sheep);
        AnimalProduce fleece = sheep.GetComponent<AnimalProduce>();
        var wool = sheep.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name == "SheepWhite23");
        var skin = sheep.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.name == "Shorn Body");
        Assert.IsTrue(wool.enabled && !skin.enabled, "woolly to begin with");

        yield return Take(sheep, ToolManager.ToolType.Shears);
        Assert.AreEqual(1, FarmItems().GetResource(Product(FarmAnimal.Species.Sheep)));
        Assert.IsTrue(fleece.IsShorn);
        Assert.IsTrue(skin.enabled && !wool.enabled, "the shorn body shows instead of the wool");

        AdvanceDays(2);
        Assert.IsTrue(fleece.IsShorn, "still growing back");
        AdvanceDays(1);
        Assert.IsFalse(fleece.IsShorn);
        Assert.IsTrue(wool.enabled && !skin.enabled, "the wool is back");
        Assert.IsTrue(fleece.CanInteract(Farmer()));
    }

    [UnityTest]
    public IEnumerator AFedTrough_GivesEachKindABaby_ThatGrowsUp()
    {
        yield return NewFarm();
        AdvanceDays(1);
        Assert.AreEqual(2, Count(FarmAnimal.Species.Cow), "no babies from an empty trough");

        Feed();
        Assert.AreEqual(0, FarmItems().GetHarvested((PlantData)Crop("Wheat")), "the wheat left the bag");
        Assert.AreEqual(2, FarmItems().GetTrough((PlantData)Crop("Wheat")));
        AdvanceDays(1);
        Assert.AreEqual(3, Count(FarmAnimal.Species.Cow));
        Assert.AreEqual(3, Count(FarmAnimal.Species.Sheep));
        Assert.AreEqual(4, Count(FarmAnimal.Species.Chicken));
        Assert.AreEqual(0, FarmItems().GetTrough((PlantData)Crop("Wheat")), "the food was eaten");

        FarmAnimal calf = Herd().Herd.Last(a => a.Kind == FarmAnimal.Species.Cow);
        Assert.IsFalse(calf.IsAdult);
        Assert.Less(calf.transform.localScale.x, 0.8f, "a baby is small");
        Assert.IsFalse(calf.GetComponent<AnimalProduce>().IsReady(), "a calf gives no milk");
        AdvanceDays(2);
        Assert.IsTrue(calf.IsAdult);
        Assert.AreEqual(1f, calf.transform.localScale.x);
    }

    [UnityTest]
    public IEnumerator ThePenNeverHoldsMoreThanSixOfAKind()
    {
        yield return NewFarm();
        for (int day = 0; day < 14; day++)
        {
            Feed();
            AdvanceDays(1);
        }
        foreach (FarmAnimal.Species species in new[] { FarmAnimal.Species.Cow, FarmAnimal.Species.Sheep, FarmAnimal.Species.Chicken })
            Assert.AreEqual(6, Count(species), species.ToString());
    }

    [UnityTest]
    public IEnumerator ChickensLayEggsOvernight_ThatCanBePickedUp()
    {
        yield return NewFarm();
        AdvanceDays(1);
        EggPickup[] eggs = Object.FindObjectsByType<EggPickup>();
        Assert.AreEqual(3, eggs.Length, "one egg per grown chicken");
        Assert.AreEqual(3, FarmItems().eggs.Count);
        eggs[0].Interact(Farmer());
        yield return null;
        Assert.AreEqual(1, FarmItems().GetResource(Product(FarmAnimal.Species.Chicken)));
        Assert.AreEqual(2, FarmItems().eggs.Count);
        Assert.AreEqual(2, Object.FindObjectsByType<EggPickup>().Length);
    }

    [UnityTest]
    public IEnumerator TheHerdIsTheSameAfterATrip()
    {
        yield return NewFarm();
        Feed();
        AdvanceDays(1);
        Feed();//waits in the trough: no kind breeds two days in a row
        yield return Take(First(FarmAnimal.Species.Sheep), ToolManager.ToolType.Shears);

        yield return LoadFarm();//the Farm Fund stays, the scene is loaded afresh
        yield return null;
        Assert.AreEqual(3, Count(FarmAnimal.Species.Cow));
        Assert.AreEqual(3, Count(FarmAnimal.Species.Sheep));
        Assert.AreEqual(4, Count(FarmAnimal.Species.Chicken));
        Assert.AreEqual(10, Object.FindAnyObjectByType<AnimalPen>().Animals.Count, "no leftover starting animals");
        Assert.AreEqual(3, Object.FindObjectsByType<EggPickup>().Length);
        Assert.AreEqual(2, FarmItems().GetTrough((PlantData)Crop("Wheat")));
        Assert.AreEqual(1, Herd().Herd.Count(a => a.Kind == FarmAnimal.Species.Sheep && a.GetComponent<AnimalProduce>().IsShorn));
        Assert.AreEqual(1, Herd().Herd.Count(a => a.Kind == FarmAnimal.Species.Cow && !a.IsAdult));
    }

    [UnityTest]
    public IEnumerator TheTraderBuysMilkWoolAndEggs()
    {
        StartSession(0, 0);
        yield return LoadFarm();
        FarmItems().AddResource(Product(FarmAnimal.Species.Cow), 2);
        FarmItems().AddResource(Product(FarmAnimal.Species.Sheep), 1);
        FarmItems().AddResource(Product(FarmAnimal.Species.Chicken), 3);
        yield return OpenShop();
        foreach (string name in new[] { "Milk", "Wool", "Egg" })
        {
            StoreItemRow row = Shop().Rows.FirstOrDefault(r => r != null && r.name == "Row - Sell " + name);
            Assert.IsNotNull(row, "the shop has a Sell " + name + " row");
            Assert.AreEqual(ShopTabs.Tab.SellCrops, ShopTabs.TabOf(row.GetKind()));
            ButtonNamed("Sell " + name).onClick.Invoke();
            yield return null;
        }
        Assert.AreEqual(2 * 15 + 35 + 3 * 10, Fund);
    }
}
