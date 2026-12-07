using UnityEngine;

//the workbench in the cabin (a small smithy: bench, tool board, anvil and forge). E opens its crafting window
//(WorkbenchPanel), which turns wood and stone from the bag and the chest into the things in its recipe list.
//The prompt only shows inside the cabin, and only while no other window is open.
public class Workbench : WorldInteractable
{
    [SerializeField, Min(0.1f)]
    private float reach = 1.4f;
    [Tooltip("The middle of the bench and anvil, in the bench's local space (reach is measured from here)")]
    [SerializeField]
    private Vector3 reachCentre = Vector3.zero;
    [SerializeField]
    private string promptText = "Use the workbench";
    [SerializeField]
    private CraftingRecipe[] recipes = new CraftingRecipe[0];
    [SerializeField]
    private AudioSource benchAudio;
    [SerializeField]
    private AudioClip craftSound;
    [SerializeField]
    private ChestPanel.Style windowStyle = new ChestPanel.Style();

    private WorkbenchPanel window;
    private FarmCabin cabin;

    public bool IsOpen { get { return window != null && window.IsOpen && window.Owner == this; } }
    public WorkbenchPanel Window { get { return window; } }
    public CraftingRecipe[] Recipes { get { return recipes; } }

    private void Awake()
    {
        cabin = GetComponentInParent<FarmCabin>();
    }

    public override float DistanceOutsideReach(Vector3 playerPosition)
    {
        Vector3 offset = playerPosition - transform.TransformPoint(reachCentre);
        offset.y = 0f;
        return offset.magnitude - Mathf.Max(0.1f, reach);
    }

    public override string GetPrompt(WorldInteractor player)
    {
        if (FarmFund.Instance == null || (cabin != null && !cabin.Contains(player.transform.position)) ||
            WorkbenchPanel.IsAnyOpen || ChestPanel.IsAnyOpen || TraderShopPanel.IsAnyOpen)
            return null;
        return promptText;
    }

    public override void Interact(WorldInteractor player)
    {
        Open(player);
    }

    public bool Open(WorldInteractor player)
    {
        if (window == null)
            window = WorkbenchPanel.Create(transform, windowStyle, recipes);
        return window.TryOpen(player, this);
    }

    public void PlayCraftSound()
    {
        if (benchAudio != null && craftSound != null)
            benchAudio.PlayOneShot(craftSound);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.95f, 0.78f, 0.26f);
        Gizmos.DrawWireSphere(transform.TransformPoint(reachCentre), Mathf.Max(0.1f, reach));
    }
}
