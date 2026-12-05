using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

//A one-time tool sold by the trader (the pickaxe, the axe): bought from its shop row, equipped from the hotbar,
//and swung with Space. The fixtures below fill in which tool, row and action.
public abstract class ShopToolTestBase : HW6TestBase
{
    protected abstract ToolManager.ToolType ToolKind { get; }
    protected abstract StoreItemRow.RowKind RowKind { get; }
    protected abstract string ToolName { get; }//"Pickaxe": row "Row - Pickaxe", button "Buy Pickaxe"
    protected abstract PlayerStateControl.PlayerState SwingState { get; }
    protected abstract UnityEngine.Events.UnityEvent ImpactEvent(PlayerInteractPoint point);

    private const int Price = 50;

    private static FarmInventory Items() { return global::FarmFund.Instance.Inventory; }

    private void ClickBuy()
    {
        ButtonNamed("Buy " + ToolName).onClick.Invoke();
    }

    [UnityTest]
    public IEnumerator Buying_CostsFifty_AndGivesTheTool()
    {
        StartSession(120, 0);
        yield return Load(Farm);
        yield return OpenShop();
        Assert.IsFalse(Items().HasTool(ToolKind));
        ClickBuy();
        Assert.AreEqual(120 - Price, Fund);
        Assert.IsTrue(Items().HasTool(ToolKind), "the " + ToolName + " is owned after buying it");
        StringAssert.Contains("Owned", RowText("Row - " + ToolName, "Owned"));
    }

    [UnityTest]
    public IEnumerator BuyingASecondTime_IsRejected_AndChargesNothing()
    {
        StartSession(200, 0);
        yield return Load(Farm);
        yield return OpenShop();
        ClickBuy();
        int after = Fund;
        Assert.AreEqual(false, Shop().GetType().GetMethod("Buy" + ToolName).Invoke(Shop(), new object[] { Price }), "a second purchase is refused");
        ClickBuy();
        Assert.AreEqual(after, Fund, "nothing is charged for a tool already owned");
        Assert.IsTrue(Items().HasTool(ToolKind));
    }

    [UnityTest]
    public IEnumerator NotEnoughMoney_IsRejected()
    {
        StartSession(Price - 1, 0);
        yield return Load(Farm);
        yield return OpenShop();
        ClickBuy();
        Assert.AreEqual(Price - 1, Fund);
        Assert.IsFalse(Items().HasTool(ToolKind));
    }

    [UnityTest]
    public IEnumerator TheShop_HasARow_WiredIntoTheStore()
    {
        StartSession(100, 0);
        yield return Load(Farm);
        yield return OpenShop();
        StoreItemRow row = null;
        foreach (StoreItemRow r in Shop().Rows)
            if (r != null && r.GetKind() == RowKind)
                row = r;
        Assert.IsNotNull(row, "StoreControl.rows has the " + ToolName + " row");
        Assert.AreEqual("Row - " + ToolName, row.name);
        Assert.AreEqual(Price, row.GetUnitPrice());
        Assert.AreEqual(ShopTabs.Tab.Equipment, ShopTabs.TabOf(row.GetKind()));
        var button = ButtonNamed("Buy " + ToolName);
        Assert.AreEqual(1, button.onClick.GetPersistentEventCount());
        Assert.AreSame(row, button.onClick.GetPersistentTarget(0), "the button buys through its own row");
    }

    [UnityTest]
    public IEnumerator Owned_ShowsInTheHotbar_AndSelectingItPutsItInTheHand()
    {
        StartSession(100, 0);
        yield return Load(Farm);
        Items().AddTool(ToolKind);
        yield return null;
        Hotbar hotbar = Object.FindAnyObjectByType<Hotbar>();
        Assert.GreaterOrEqual(hotbar.SlotOf(ToolKind), 0, "the " + ToolName + " has a hotbar slot");
        FarmBag bag = Object.FindAnyObjectByType<FarmBag>();
        Assert.IsNotNull(bag.ToolItem(ToolKind), "the bag knows the " + ToolName + " item");
        Assert.IsTrue(hotbar.SelectItem(ToolKind));
        yield return null;
        ToolManager tools = Object.FindAnyObjectByType<ToolManager>();
        Assert.AreEqual(ToolKind, tools.GetCurTool());
        GameObject held = tools.GetCurToolObject();
        Assert.IsNotNull(held, "the farmer carries the " + ToolName);
        Assert.AreEqual(ToolKind, held.GetComponent<HeldTool>().toolType);
    }

    [UnityTest]
    public IEnumerator Space_SwingsOnce_WithoutEnergy_AndFiresTheImpactOnce()
    {
        StartSession(100, 0);
        yield return Load(Farm);
        FreezeCalendar();
        Items().AddTool(ToolKind);
        yield return null;
        Hold(ToolName);
        yield return null;
        var point = Object.FindAnyObjectByType<PlayerInteractPoint>();
        int impacts = 0;
        ImpactEvent(point).AddListener(() => impacts++);
        Component tile = Tiles()[0];
        PointAt(tile);
        string cond = Cond(tile);
        float energy = CurEnergy();

        Assert.IsTrue(point.SwingHeldTool(), "Space with the " + ToolName + " in the hand swings it");
        Assert.AreEqual(SwingState.ToString(), State());
        Assert.AreEqual(ToolKind.ToString(), Tool());
        point.SwingHeldTool();//a second press during the swing starts nothing
        yield return WaitForPlayerIdle();
        Assert.AreEqual("Idle", State());
        Assert.AreEqual(1, impacts, "the impact fires once per swing");
        Assert.AreEqual(energy, CurEnergy(), 0.0001f, "a swing costs no energy");
        Assert.AreEqual(cond, Cond(tile), "the swing does not change the tile");
        Assert.AreEqual(ToolKind.ToString(), Tool(), "the tool is still in the hand");
    }
}
