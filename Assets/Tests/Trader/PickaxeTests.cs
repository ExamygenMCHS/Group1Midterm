//The pickaxe from the trader's Equipment tab: bought for 50, equipped from the hotbar, swung with Space.
public class PickaxeTests : ShopToolTestBase
{
    protected override ToolManager.ToolType ToolKind => ToolManager.ToolType.Pickaxe;
    protected override StoreItemRow.RowKind RowKind => StoreItemRow.RowKind.BuyPickaxe;
    protected override string ToolName => "Pickaxe";
    protected override PlayerStateControl.PlayerState SwingState => PlayerStateControl.PlayerState.Mining;
    protected override UnityEngine.Events.UnityEvent ImpactEvent(PlayerInteractPoint point) { return point.pickaxeImpactEvent; }
}
