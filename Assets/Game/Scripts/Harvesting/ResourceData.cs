using UnityEngine;

//a raw material the farmer gathers from the land: wood from the trees (axe), stone from the rocks (pickaxe).
//It is counted in the Farm Fund's inventory (FarmInventory.resources), shown in the bag through its item, can be put
//in the chest, and the wandering trader buys it for 'sellPrice' a piece.
[CreateAssetMenu(fileName = "ResourceData", menuName = "Farm Game/Resource Data")]
public class ResourceData : ScriptableObject
{
    public string displayName = "Wood";//"Wood", "Stone"
    [Tooltip("The item in the bag (its itemName must be unique: \"Wood\", \"Stone\")")]
    public InventoryItemData item;
    [Tooltip("What the trader pays for one")]
    public int sellPrice = 2;

    //"wood" / "stone" in messages (both are counted the same in the singular and plural)
    public string LowerName()
    {
        return string.IsNullOrEmpty(displayName) ? name.ToLower() : displayName.ToLower();
    }
}
