using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

// The trees, rocks and bushes of The Farm: each swing of the right tool (axe, pickaxe, sickle) costs energy like
// tilling and gives 1-3 wood, stone or seeds; small ones are gone after 1 swing, medium after 2, large after 3.
// Holding E keeps swinging. A cleared one stays gone across scene loads until it grows back days later, counted on
// the Farm Fund's own day count. The trader buys the wood and stone; the chest keeps them.
public class HarvestingTests : MidtermTestBase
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

    private static WorldInteractor Player()
    {
        return Object.FindAnyObjectByType<WorldInteractor>();
    }

    private static Harvestable[] All()
    {
        return Object.FindObjectsByType<Harvestable>(FindObjectsInactive.Exclude);
    }

    private static Harvestable Find(Harvestable.Kind kind, Harvestable.Size size)
    {
        Harvestable found = All().Where(h => h.GetKind() == kind && h.GetSize() == size).OrderBy(h => h.GetId()).FirstOrDefault();
        Assert.IsNotNull(found, "The Farm has a " + size + " " + kind);
        return found;
    }

    private static Harvestable WithId(string id)
    {
        return All().FirstOrDefault(h => h.GetId() == id);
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

    private static bool Visible(Harvestable h)
    {
        return h.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled);
    }

    private static int Gathered()
    {
        FarmInventory items = FarmItems();
        return items.GetResource(Resource("Wood")) + items.GetResource(Resource("Stone")) + items.GetTotalSeeds();
    }

    // one swing through the interactable itself (what E does once); returns what it gave
    private static IEnumerator Swing(Harvestable h, System.Action<int> gave)
    {
        int before = Gathered();
        h.Interact(Player());
        Assert.IsTrue((bool)Call(PlayerState(), "IsBusy"), "the swing starts");
        yield return WaitForPlayerIdle();
        gave(Gathered() - before);
    }

    private static IEnumerator ClearWith(string tool, Harvestable.Kind kind, Harvestable.Size size, int runs)
    {
        StartBagSession(0);
        OwnTools();
        FarmItems().AddTool(ToolManager.ToolType.Axe);
        FarmItems().AddTool(ToolManager.ToolType.Pickaxe);
        yield return LoadFarm();
        Hold(tool);
        yield return null;
        Harvestable h = Find(kind, size);
        Assert.AreEqual(runs, h.GetRunsNeeded());
        PlayerEnergy energy = Object.FindAnyObjectByType<PlayerEnergy>();
        float cost = energy.GetTileInteractionCost();
        for (int run = 1; run <= runs; run++)
        {
            Assert.IsFalse(h.IsCleared(), "still standing before swing " + run);
            float before = energy.GetCurEnergy();
            int gave = 0;
            yield return Swing(h, g => gave = g);
            Assert.That(gave, Is.InRange(1, 3), "swing " + run + " gives 1-3");
            Assert.AreEqual(before - cost, energy.GetCurEnergy(), 0.001f, "each swing costs energy like tilling");
        }
        Assert.IsTrue(h.IsCleared(), "gone after " + runs + " swing(s)");
        Assert.IsTrue(FarmItems().IsHarvestableCleared(h.GetId(), out _), "the Farm Fund remembers it");
        yield return new WaitForSeconds(1.2f);//the fall or shrink plays
        Assert.IsFalse(Visible(h), "hidden once cleared");
        Assert.IsTrue(h.GetComponentsInChildren<Collider>(true).All(c => !c.enabled), "the player can walk through");
    }

    [UnityTest]
    public IEnumerator SmallTree_FallsAfterOneSwing_AndGivesWood()
    {
        yield return ClearWith("Axe", Harvestable.Kind.Tree, Harvestable.Size.Small, 1);
        Assert.That(FarmItems().GetResource(Resource("Wood")), Is.InRange(1, 3));
        Assert.AreEqual(FarmItems().GetResource(Resource("Wood")), InBag("Wood"), "the bag shows the wood");
    }

    [UnityTest]
    public IEnumerator MediumRock_BreaksAfterTwoSwings_AndGivesStone()
    {
        yield return ClearWith("Pickaxe", Harvestable.Kind.Rock, Harvestable.Size.Medium, 2);
        Assert.That(FarmItems().GetResource(Resource("Stone")), Is.InRange(2, 6));
    }

    [UnityTest]
    public IEnumerator LargeBush_IsCutAfterThreeSwings_AndGivesSeeds()
    {
        yield return ClearWith("Sickle", Harvestable.Kind.Bush, Harvestable.Size.Large, 3);
        Assert.That(FarmItems().GetTotalSeeds(), Is.InRange(3, 9), "bushes give random crop seeds");
        Assert.AreEqual(0, FarmItems().GetResource(Resource("Wood")) + FarmItems().GetResource(Resource("Stone")));
    }

    [UnityTest]
    public IEnumerator WrongTool_OrNoEnergy_StartsNoSwing()
    {
        StartBagSession(0);
        OwnTools();
        FarmItems().AddTool(ToolManager.ToolType.Axe);
        yield return LoadFarm();
        Harvestable tree = Find(Harvestable.Kind.Tree, Harvestable.Size.Small);
        PlayerEnergy energy = Object.FindAnyObjectByType<PlayerEnergy>();

        Hold("Hoe");
        yield return null;
        float before = energy.GetCurEnergy();
        tree.Interact(Player());
        Assert.IsFalse((bool)Call(PlayerState(), "IsBusy"), "the hoe does not chop");
        Assert.AreEqual(before, energy.GetCurEnergy(), 0.001f, "and costs nothing");
        Assert.AreEqual(0, tree.GetRunsDone());

        Hold("Axe");
        yield return null;
        DrainEnergy();
        tree.Interact(Player());
        Assert.IsFalse((bool)Call(PlayerState(), "IsBusy"), "out of energy, no swing");
        Assert.AreEqual(0, tree.GetRunsDone());
        Assert.IsFalse(tree.IsCleared());
        Assert.AreEqual(0, Gathered());
    }

    [UnityTest]
    public IEnumerator HoldingE_KeepsSwinging_UntilTheTreeIsDown()
    {
        StartBagSession(0);
        OwnTools();
        FarmItems().AddTool(ToolManager.ToolType.Axe);
        yield return LoadFarm();
        SendInputToGameView();
        Hold("Axe");
        yield return null;
        //a medium tree that is the only thing in reach from one side of it
        Harvestable tree = null;
        foreach (Harvestable h in All().Where(h => h.GetKind() == Harvestable.Kind.Tree && h.GetSize() == Harvestable.Size.Medium).OrderBy(h => h.GetId()))
        {
            Bounds b = h.GetComponentsInChildren<Collider>().First(c => !c.isTrigger).bounds;
            float r = Mathf.Max(b.extents.x, b.extents.z) + 0.45f;
            foreach (Vector3 dir in new[] { Vector3.back, Vector3.left, Vector3.right, Vector3.forward })
            {
                yield return Teleport(b.center + dir * r);
                yield return null;
                if (Player().GetTarget() == h)
                {
                    tree = h;
                    break;
                }
            }
            if (tree != null)
                break;
        }
        Assert.IsNotNull(tree, "found a medium tree to stand at");

        Keyboard keyboard = Keyboard.current ?? InputSystem.AddDevice<Keyboard>();
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
        float giveUp = Time.time + 12f;
        while (!tree.IsCleared() && Time.time < giveUp)
            yield return null;
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        yield return WaitForPlayerIdle();
        Assert.IsTrue(tree.IsCleared(), "holding E chopped swing after swing until the tree fell");
        Assert.That(FarmItems().GetResource(Resource("Wood")), Is.InRange(2, 6), "two swings of 1-3 wood");
    }

    [UnityTest]
    public IEnumerator Cleared_StaysGoneAfterAReload_AndGrowsBackAfterItsDays()
    {
        yield return ClearWith("Pickaxe", Harvestable.Kind.Rock, Harvestable.Size.Small, 1);
        Harvestable rock = Find(Harvestable.Kind.Rock, Harvestable.Size.Small);
        string id = rock.GetId();
        HarvestableSettings settings = (HarvestableSettings)Get(rock, "settings");
        int regrow = settings.rock.regrowDays;
        Assert.GreaterOrEqual(regrow, 2);
        int start = FarmItems().farmDaysPassed;

        AdvanceDays(1);
        Assert.AreEqual(start + 1, FarmItems().farmDaysPassed, "the Farm Fund counts the day");

        //a trip away and back: the scene's own day count starts again, the Farm Fund's does not
        yield return LoadFarm();
        Assert.AreEqual(start + 1, FarmItems().farmDaysPassed);
        rock = WithId(id);
        Assert.IsNotNull(rock);
        Assert.IsTrue(rock.IsCleared(), "still gone after the reload");
        Assert.IsFalse(Visible(rock));
        yield return Teleport(rock.transform.position + new Vector3(6f, 0f, 6f));

        AdvanceDays(regrow - 2);
        yield return null;
        Assert.IsTrue(rock.IsCleared(), "one day short of growing back");
        AdvanceDays(1);
        yield return new WaitForSeconds(0.8f);
        Assert.IsFalse(rock.IsCleared(), "grown back after " + regrow + " days");
        Assert.IsTrue(Visible(rock));
        Assert.IsFalse(FarmItems().IsHarvestableCleared(id, out _), "and forgotten by the Farm Fund");
    }

    [UnityTest]
    public IEnumerator Trader_BuysWoodAndStone_OnTheCropsTab()
    {
        StartBagSession(0);
        ResourceData wood = Resource("Wood"), stone = Resource("Stone");
        FarmItems().AddResource(wood, 5);
        FarmItems().AddResource(stone, 4);
        yield return LoadFarm();
        yield return OpenShop();
        foreach (string name in new[] { "Wood", "Stone" })
        {
            StoreItemRow row = Shop().Rows.FirstOrDefault(r => r != null && r.name == "Row - Sell " + name);
            Assert.IsNotNull(row, "the shop has a Sell " + name + " row");
            Assert.AreEqual(StoreItemRow.RowKind.SellResource, row.GetKind());
            Assert.AreEqual(ShopTabs.Tab.SellCrops, ShopTabs.TabOf(row.GetKind()));
            Assert.AreSame(row, ButtonNamed("Sell " + name).onClick.GetPersistentTarget(0));
        }
        Assert.AreEqual(2, wood.sellPrice);
        Assert.AreEqual(3, stone.sellPrice);

        ButtonNamed("Sell Wood").onClick.Invoke();
        yield return null;
        Assert.AreEqual(5 * 2, Fund, "five wood at $2");
        Assert.AreEqual(0, FarmItems().GetResource(wood));
        ButtonNamed("Sell Stone").onClick.Invoke();
        yield return null;
        Assert.AreEqual(5 * 2 + 4 * 3, Fund, "and four stone at $3");
        Assert.AreEqual(0, FarmItems().GetResource(stone));
    }

    [UnityTest]
    public IEnumerator Chest_KeepsWoodAndStone()
    {
        StartBagSession(0);
        ResourceData wood = Resource("Wood"), stone = Resource("Stone");
        FarmItems().AddResource(wood, 3);
        FarmItems().AddResource(stone, 2);
        yield return LoadFarm();
        Assert.IsTrue(FarmItems().StoreResourceInChest(stone, 2));
        Assert.IsTrue(FarmItems().StoreResourceInChest(wood, 1));
        Assert.AreEqual(0, FarmItems().GetResource(stone));
        Assert.AreEqual(2, FarmItems().GetResource(wood));
        Assert.AreEqual(2, FarmItems().GetChestResource(stone));
        Assert.AreEqual(0, InBag("Stone"), "the bag shows only what it holds");
        Assert.IsFalse(FarmItems().TakeResourceFromChest(stone, 3), "only two are in the chest");
        Assert.IsTrue(FarmItems().TakeResourceFromChest(stone, 2));
        Assert.AreEqual(2, FarmItems().GetResource(stone));
        Assert.AreEqual(2, InBag("Stone"));
    }
}
