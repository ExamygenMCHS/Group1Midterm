using UnityEngine;

//an egg lying in the pen: E picks it up and it goes into the bag. The herd remembers where the eggs lie.
public class EggPickup : WorldInteractable
{
    [SerializeField] private ResourceData egg;
    [SerializeField, Min(0.2f)] private float reachRadius = 0.9f;

    private Vector3 spot;//the position the inventory remembers it by
    private bool taken;

    public void Lay(Vector3 position)
    {
        spot = position;
        transform.position = position;
    }

    public override float DistanceOutsideReach(Vector3 playerPosition)
    {
        Vector3 offset = playerPosition - transform.position;
        offset.y = 0f;
        return offset.magnitude - reachRadius;
    }

    public override string GetPrompt(WorldInteractor player)
    {
        return taken ? null : "Pick up the egg";
    }

    public override void Interact(WorldInteractor player)
    {
        FarmInventory inventory = AnimalHerd.Inventory();
        if (taken || inventory == null || egg == null)
            return;
        taken = true;
        inventory.eggs.Remove(spot);
        inventory.AddResource(egg, 1);
        Hotbar hotbar = player != null ? player.GetHotbar() : null;
        if (hotbar != null)
            hotbar.Tell("+1 " + egg.displayName);
        Destroy(gameObject);
    }
}
