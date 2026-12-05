using UnityEngine;

public class FarmTIleManager : MonoBehaviour
{
    public GameObject FarmTile;
    public Transform FarmTileSpawnStartLocation;
    public int numFarmTileX = 4;
    public int numFarmTileZ = 4;
    public float gapSizeBetweenTiles = 0.1f;
    [SerializeField] private Vector2 southwestFieldOffset = new Vector2(-7f, -11f);

    private FarmInventory inventory;
    private FarmTileControl firstTile;
    private bool fieldAdded;

    private void Start()
    {
        firstTile = MakeGrid(FarmTileSpawnStartLocation.position, numFarmTileX, numFarmTileZ, "Farm Tile ");
        BindInventory();
    }

    private void OnEnable()
    {
        // The depot parks this scene during deliveries. A deed can be bought while we are away.
        if (firstTile != null)
            BindInventory();
    }

    private void OnDisable()
    {
        if (inventory != null)
            inventory.inventoryChangedEvent.RemoveListener(CheckDeed);
    }

    private void BindInventory()
    {
        inventory = FarmFund.Instance != null ? FarmFund.Instance.Inventory : null;
        if (inventory == null)
            return;
        inventory.inventoryChangedEvent.AddListener(CheckDeed);
        CheckDeed();
    }

    private void CheckDeed()
    {
        if (fieldAdded || !inventory.ownsSouthwestField)
            return;
        fieldAdded = true;
        Vector3 offset = new Vector3(southwestFieldOffset.x, 0f, southwestFieldOffset.y);
        MakeGrid(FarmTileSpawnStartLocation.position + offset, 4, 4, "Southwest Tile ");
    }

    private FarmTileControl MakeGrid(Vector3 start, int columns, int rows, string prefix)
    {
        Vector3 size = FarmTile.transform.localScale;
        start.y = -size.y / 2f + 0.05f;
        FarmTileControl first = null;
        for (int z = 0; z < rows; z++)
        {
            for (int x = 0; x < columns; x++)
            {
                Vector3 position = start + new Vector3(x * (size.x + gapSizeBetweenTiles), 0f, z * (size.z + gapSizeBetweenTiles));
                GameObject tile = Instantiate(FarmTile, position, Quaternion.identity, transform);
                tile.name = prefix + (1 + z * columns + x);
                var control = tile.GetComponent<FarmTileControl>();
                if (firstTile != null)
                    control.daysUntilRevert = firstTile.daysUntilRevert;
                if (first == null)
                    first = control;
            }
        }
        return first;
    }
}
