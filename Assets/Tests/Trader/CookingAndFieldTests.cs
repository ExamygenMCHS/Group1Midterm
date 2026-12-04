using System.Collections;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public class CookingAndFieldTests : HW6TestBase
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

    [UnityTest]
    public IEnumerator StovePacksBothRecipesAndEatingKeepsEnergyFull()
    {
        StartSession(0, 0);
        yield return Load(Farm, false);
        var inventory = global::FarmFund.Instance.Inventory;
        var stove = Object.FindAnyObjectByType<CabinStove>();
        var player = Object.FindAnyObjectByType<WorldInteractor>();
        var energy = player.GetComponent<PlayerEnergy>();
        var potato = (PlantData)Crop("Potato");
        var tomato = (PlantData)Crop("Tomato");
        // The trader's catalog references the same fish assets as the fishing rig.
        yield return OpenShop();
        var bluegill = Shop().Rows.Select(row => row.GetFish()).First(fish => fish != null && fish.fishName == "Bluegill");
        Object.FindAnyObjectByType<TraderShopPanel>().Close();
        yield return null;
        yield return StandNear(stove.transform.position, Vector3.right);
        Assert.AreSame(stove, player.GetTarget());
        Assert.IsTrue(stove.transform.Find("Recipe card").gameObject.activeInHierarchy);
        inventory.AddFish(bluegill, 0.9f);
        inventory.AddFish(bluegill, 0.3f);
        inventory.AddSeeds(potato, 1);
        inventory.AddHarvested(potato, 1);
        Assert.IsTrue(inventory.StoreInChest(potato, true, 1));
        yield return Press(Key.E);
        Assert.AreEqual(0, inventory.PackedMeals, "Seeds and stored crops are not ingredients.");
        Assert.AreEqual(2, inventory.GetFishCount(bluegill));
        Assert.IsTrue(inventory.TakeFromChest(potato, true, 1));
        yield return Press(Key.E);
        Assert.AreEqual(1, inventory.PackedMeals);
        Assert.AreEqual(0, inventory.GetHarvested(potato));
        var stock = inventory.fish.Single(s => s.fish == bluegill);
        Assert.That(stock.weights, Is.EqualTo(new[] { 0.9f }));
        inventory.AddHarvested(tomato, 1);
        yield return Press(Key.R);
        yield return Press(Key.E);
        Assert.AreEqual(2, inventory.PackedMeals);
        Assert.AreEqual(0, inventory.GetHarvested(tomato));
        Assert.AreEqual(0, inventory.GetFishCount(bluegill));
        Assert.AreEqual(0.9f, inventory.GetBestFish(bluegill));
        yield return StandNear(Vector3.zero, Vector3.zero);
        Assert.IsFalse(stove.transform.Find("Recipe card").gameObject.activeInHierarchy);
        Assert.IsTrue(energy.TrySpendEnergy(75));
        yield return Press(Key.G);
        Assert.AreEqual(1, inventory.PackedMeals);
        Assert.AreEqual(FarmInventory.Meal.PotatoChowder, energy.LastMeal);
        Assert.AreEqual(energy.GetMaxEnergy(), energy.GetCurEnergy());
        Assert.That(energy.WellFedSeconds, Is.InRange(59f, 60f));
        Assert.IsFalse(energy.TryEatMeal(), "A second keypress cannot waste a meal during the effect.");
        Assert.AreEqual(1, inventory.PackedMeals);
        // Advance the simulation clock to test both sides of the full sixty-second duration.
        try
        {
            Time.timeScale = 10f;
            yield return new WaitForSeconds(55f);
            Assert.IsTrue(energy.TrySpendEnergy(80f));
            Assert.AreEqual(energy.GetMaxEnergy(), energy.GetCurEnergy());
            yield return new WaitForSeconds(6f);
            Assert.IsTrue(energy.TrySpendEnergy(10f));
            Assert.AreEqual(energy.GetMaxEnergy() - 10f, energy.GetCurEnergy());
            Assert.IsTrue(energy.TryEatMeal());
            Assert.AreEqual(FarmInventory.Meal.TomatoSkillet, energy.LastMeal);
            Assert.AreEqual(0, inventory.PackedMeals);
        }
        finally { Time.timeScale = 1f; }
    }

    [UnityTest]
    public IEnumerator WholesaleDeedUnlocksSixteenWorkableTilesOnReturn()
    {
        int price = global::FarmFund.FieldDeedPrice;
        StartSession(price - 1, 1);
        yield return Load(Farm);
        var manager = Object.FindAnyObjectByType<FarmTIleManager>();
        var original = manager.GetComponentsInChildren<FarmTileControl>();
        Assert.AreEqual(16, original.Length);
        var crop = (PlantData)Crop("Sunflower");
        global::FarmFund.Instance.Inventory.AddHarvested(crop, 1);
        Assert.AreEqual(1, DeliveryCargo.Load(global::FarmFund.Instance.Inventory));
        FarmTrip.Leave("Wholesale Market");
        yield return WaitForScene("Wholesale Market");
        var deed = ButtonNamed("Field Deed");
        Assert.IsFalse(deed.interactable);
        deed.onClick.Invoke();
        Assert.AreEqual(price - 1, Fund);
        ButtonNamed("Sell").onClick.Invoke();
        Assert.IsTrue(deed.interactable);
        int before = Fund;
        deed.onClick.Invoke();
        deed.onClick.Invoke();
        Assert.AreEqual(before - price, Fund);
        Assert.IsFalse(deed.interactable);
        StringAssert.Contains("owned", deed.GetComponentInChildren<TMP_Text>().text);
        ButtonNamed("Back to the Farm").onClick.Invoke();
        yield return WaitForScene(Farm);
        var all = manager.GetComponentsInChildren<FarmTileControl>();
        var extra = all.Except(original).ToArray();
        Assert.AreEqual(32, all.Length);
        Assert.AreEqual(4, extra.Select(c => c.transform.position.x).Distinct().Count());
        Assert.AreEqual(4, extra.Select(c => c.transform.position.z).Distinct().Count());
        Assert.AreEqual(original[0].daysUntilRevert, extra[0].daysUntilRevert);
        Assert.IsTrue(extra.All(c => c.transform.position.z < original[0].transform.position.z));
        foreach (var tile in extra)
        {
            var headroom = tile.transform.position + Vector3.up * 1.35f;
            Assert.IsEmpty(Physics.OverlapBox(headroom, new Vector3(.48f, .65f, .48f), Quaternion.identity,
                Physics.AllLayers, QueryTriggerInteraction.Ignore), tile.name + " has an obstruction");
        }
        yield return SpaceOn(extra[0]);
        yield return SpaceOn(extra[0]);
        yield return EOn(extra[0]);
        Assert.IsNotNull(PlantOnTile(extra[0]));
        yield return OpenShop();
        Object.FindAnyObjectByType<ShopTabs>().ShowEquipment();
        ButtonNamed("Buy Field Deed").onClick.Invoke();
        Assert.AreEqual(before - price, Fund, "The trader recognizes the market's deed.");
        Assert.AreEqual(32, manager.GetComponentsInChildren<FarmTileControl>().Length);
    }

    [UnityTest]
    public IEnumerator TraderDeedOpensTheFieldImmediately()
    {
        StartSession(global::FarmFund.FieldDeedPrice, 0);
        yield return Load(Farm);
        yield return OpenShop();
        Object.FindAnyObjectByType<ShopTabs>().ShowEquipment();
        ButtonNamed("Buy Field Deed").onClick.Invoke();
        yield return null;
        Assert.AreEqual(0, Fund);
        Assert.AreEqual(32, Object.FindObjectsByType<FarmTileControl>().Length);
    }
}
