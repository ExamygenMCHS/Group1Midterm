using UnityEngine;

//milking a cow and shearing a sheep: E next to the animal with the bucket or the shears in the hand. The animal
//stands still while the farmer works; the milk or wool goes into the bag when the action's hit moment arrives.
//A shorn sheep wears the shorn meshes until its wool is back.
[RequireComponent(typeof(FarmAnimal))]
public class AnimalProduce : WorldInteractable
{
    [SerializeField] private ToolManager.ToolType tool = ToolManager.ToolType.Bucket;
    [SerializeField] private PlayerStateControl.PlayerState action = PlayerStateControl.PlayerState.Milking;
    [Tooltip("How far past the animal's body the farmer can still reach it")]
    [SerializeField, Min(0f)] private float reach = 0.7f;

    [Header("Fleece (sheep only): the wool pieces, and what each looks like when shorn")]
    [SerializeField] private SkinnedMeshRenderer[] fleece = new SkinnedMeshRenderer[0];
    [SerializeField] private Mesh[] shornMeshes = new Mesh[0];
    [SerializeField] private Material shornMaterial;

    private FarmAnimal animal;
    private Mesh[] woolMeshes;
    private Material woolMaterial;

    public ToolManager.ToolType Tool { get { return tool; } }
    public bool IsShorn { get; private set; }

    private void Awake()
    {
        animal = GetComponent<FarmAnimal>();
        woolMeshes = new Mesh[fleece.Length];
        for (int i = 0; i < fleece.Length; i++)
            woolMeshes[i] = fleece[i] != null ? fleece[i].sharedMesh : null;
        if (fleece.Length > 0 && fleece[0] != null)
            woolMaterial = fleece[0].sharedMaterial;
    }

    private void Start()
    {
        Refresh();
    }

    //grown, and long enough since the last time
    public bool IsReady()
    {
        return animal.IsAdult && AnimalHerd.Today() - animal.ProducedDay >= animal.Data.productDays;
    }

    //called after taking the product and every new day: the fleece shows whether there is wool to take
    public void Refresh()
    {
        if (animal == null || animal.Data == null)
            return;
        bool shorn = fleece.Length > 0 && animal.IsAdult && !IsReady();
        if (shorn == IsShorn)
            return;
        IsShorn = shorn;
        for (int i = 0; i < fleece.Length && i < shornMeshes.Length; i++)
        {
            if (fleece[i] == null)
                continue;
            fleece[i].sharedMesh = shorn ? shornMeshes[i] : woolMeshes[i];
            if (shornMaterial != null)
                fleece[i].sharedMaterial = shorn ? shornMaterial : woolMaterial;
        }
    }

    public override float DistanceOutsideReach(Vector3 playerPosition)
    {
        if (animal == null || animal.Data == null)
            return float.MaxValue;
        Vector3 offset = playerPosition - transform.position;
        offset.y = 0f;
        return offset.magnitude - animal.BodyRadius - reach;
    }

    public override string GetPrompt(WorldInteractor player)
    {
        if (animal == null || animal.Data == null)
            return null;
        string name = animal.Data.displayName.ToLower();
        if (!animal.IsAdult)
            return "A baby " + name;
        bool milking = tool == ToolManager.ToolType.Bucket;
        if (!IsReady())
            return milking ? "The " + name + " has been milked today" : "The wool is still growing back";
        Hotbar hotbar = player != null ? player.GetHotbar() : null;
        if (hotbar != null && !hotbar.IsHolding(tool))
            return milking ? "Hold the bucket to milk the " + name : "Hold the shears to shear the " + name;
        return (milking ? "Milk the " : "Shear the ") + name;
    }

    public override bool CanInteract(WorldInteractor player)
    {
        Hotbar hotbar = player != null ? player.GetHotbar() : null;
        return animal != null && animal.Data != null && IsReady() && hotbar != null && hotbar.IsHolding(tool);
    }

    public override void Interact(WorldInteractor player)
    {
        if (player == null || !CanInteract(player))
            return;
        PlayerStateControl state = player.GetPlayerStateControl();
        if (state == null || !state.CanStartAction())
            return;
        PlayerEnergy energy = player.GetPlayerEnergy();
        if (energy != null && !energy.TrySpendEnergy(energy.GetTileInteractionCost()))
            return;
        Hotbar hotbar = player.GetHotbar();
        if (!state.StartAction(action, () => Take(hotbar)))
            return;
        animal.Hold(state.GetActionSeconds() + 0.2f);
        PlayerMove move = player.GetPlayerMove();
        if (move != null)
            move.FaceToward(transform.position);
    }

    //the action's hit moment: the product goes into the bag
    private void Take(Hotbar hotbar)
    {
        FarmInventory inventory = AnimalHerd.Inventory();
        if (inventory == null || !IsReady())
            return;
        animal.ProducedDay = AnimalHerd.Today();
        inventory.AddResource(animal.Data.product, 1);
        Refresh();
        if (hotbar != null)
            hotbar.Tell("+1 " + animal.Data.product.displayName);
    }
}
