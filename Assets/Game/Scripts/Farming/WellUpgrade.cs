using UnityEngine;

//the well by the cabin is an upgrade, like the southwest field: it is not on a new farm, and it goes up as soon as
//the player buys it from the trader or builds it at the workbench (FarmInventory.ownsWell). This sits on an object
//of its own in The Farm and shows or hides the well's parts (the model with its collider, and its water source).
//Until then the pond is the only place to fill the watering can.
public class WellUpgrade : MonoBehaviour
{
    [SerializeField] private GameObject[] wellParts;

    private FarmInventory inventory;

    public bool IsShown { get; private set; }

    //hidden before the first frame, unless the Farm Fund (Awake earlier, DefaultExecutionOrder -100) owns it already
    private void Awake()
    {
        Bind();
    }

    //a Farm Fund made after Awake (playing The Farm on its own, a test) is found here
    private void Start()
    {
        Bind();
    }

    //the depot parks the farm during deliveries; the well can be bought while the farm is away
    private void OnEnable()
    {
        Bind();
    }

    private void OnDisable()
    {
        Unbind();
    }

    private void OnDestroy()
    {
        Unbind();
    }

    private void Bind()
    {
        FarmInventory found = FarmFund.Instance != null ? FarmFund.Instance.Inventory : null;
        if (found != inventory)
        {
            Unbind();
            inventory = found;
            if (inventory != null)
                inventory.inventoryChangedEvent.AddListener(Refresh);
        }
        Refresh();
    }

    private void Unbind()
    {
        if (inventory != null)
            inventory.inventoryChangedEvent.RemoveListener(Refresh);
        inventory = null;
    }

    private void Refresh()
    {
        Show(inventory != null && inventory.ownsWell);
    }

    private void Show(bool shown)
    {
        IsShown = shown;
        if (wellParts == null)
            return;
        foreach (GameObject part in wellParts)
            if (part != null && part.activeSelf != shown)
                part.SetActive(shown);
    }
}
