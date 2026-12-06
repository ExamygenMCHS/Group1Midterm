using UnityEngine;

//one kind of sprinkler (small, medium). The player buys it from the wandering trader once the well stands, carries it
//in the bag like any item, and places it on a corner point between the farm plots (SprinklerPlacer). There it waters
//the plots around that corner: 'reach' plots out in each direction, so 1 waters the 2 x 2 around it and 2 the 4 x 4.
//Counts and placed sprinklers live in the Farm Fund's inventory (FarmInventory.sprinklers, placedSprinklers).
[CreateAssetMenu(fileName = "SprinklerData", menuName = "Farm Game/Sprinkler Data")]
public class SprinklerData : ScriptableObject
{
    //why the shop rows are locked and why one cannot be placed without the well
    public const string WellRequired = "A well is required to use sprinklers";

    public string displayName = "Small Sprinkler";
    [Tooltip("One line for the trader's row")]
    public string description = "Waters the 4 plots around it";
    [Tooltip("The item in the bag (its itemName must be unique)")]
    public InventoryItemData item;
    [Tooltip("What the trader asks for one")]
    public int price = 50;
    [Tooltip("Plots it waters in each direction from its corner: 1 = the 2 x 2 around it, 2 = the 4 x 4")]
    [Min(1)]
    public int reach = 1;
    [Tooltip("The placed sprinkler (PlacedSprinkler on its root, the look in its \"Model\" child)")]
    public GameObject prefab;

    //how many plots it waters when every plot around it is there
    public int PlotsWatered { get { return 4 * reach * reach; } }

    //"small sprinkler" / "small sprinklers" in messages
    public string LowerName(int amount)
    {
        string name = string.IsNullOrEmpty(displayName) ? this.name : displayName;
        return name.ToLower() + (amount == 1 ? "" : "s");
    }
}
