//The axe from the trader's Equipment tab: bought for 50, equipped from the hotbar, chopped with Space.
public class AxeTests : ShopToolTestBase
{
    protected override ToolManager.ToolType ToolKind => ToolManager.ToolType.Axe;
    protected override StoreItemRow.RowKind RowKind => StoreItemRow.RowKind.BuyAxe;
    protected override string ToolName => "Axe";
    protected override PlayerStateControl.PlayerState SwingState => PlayerStateControl.PlayerState.Chopping;
    protected override UnityEngine.Events.UnityEvent ImpactEvent(PlayerInteractPoint point) { return point.axeImpactEvent; }
}
