using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

//the sprinklers of The Farm. It knows the corner points between the farm plots (the shared corners of the tiles that
//FarmTIleManager spawns at runtime, the southwest field's too once it is owned), puts back the sprinklers the Farm
//Fund's inventory remembers, places and picks them up, and waters with them:
//- when one is placed,
//- every new day, after the tiles' own day tick has dried them (at the end of that frame),
//- whenever a plot it covers is tilled.
//A sprinkler waters the plots whose centre lies less than 'reach' plots from its corner in both directions: the
//2 x 2 around it for a small one, the 4 x 4 for a medium one (the whole field from the field's middle corner).
//Nothing waters without the well.
[DefaultExecutionOrder(20)]//after the tile manager has laid out the field in its Start
public class SprinklerField : MonoBehaviour
{
    //one corner point between the plots
    public struct Corner
    {
        public Vector3 position;//on the ground
        public string key;//what the inventory remembers it by
        public bool IsValid { get { return key != null; } }
    }

    [SerializeField]
    private FarmTIleManager tileManager;
    [SerializeField]
    private DayNightControl dayNight;
    [Tooltip("Every kind of sprinkler the farm knows (the hand, the respawn and the shop rows use these)")]
    [SerializeField]
    private SprinklerData[] kinds;
    [Tooltip("The spray sound plays once for every batch of sprinklers watering together")]
    [SerializeField]
    private AudioSource sprayAudio;
    [SerializeField]
    private AudioClip spraySound;
    [SerializeField]
    private float keyStep = 0.05f;//corners closer than this are the same corner

    //the field in the scene that is playing (null away from The Farm)
    public static SprinklerField Active { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Active = null;
    }

    //this event gets fired every time a sprinkler waters (the tests and the HUD can listen)
    public UnityEvent wateredEvent = new UnityEvent();

    private readonly List<FarmTileControl> tiles = new List<FarmTileControl>();
    private readonly List<Corner> corners = new List<Corner>();
    private readonly Dictionary<FarmTileControl, UnityAction> tileListeners = new Dictionary<FarmTileControl, UnityAction>();
    private readonly Dictionary<string, PlacedSprinkler> placed = new Dictionary<string, PlacedSprinkler>();
    private readonly List<FarmTileControl> tilledToWater = new List<FarmTileControl>();
    private int tileCount = -1;
    private float pitch = 1.1f;//tile size + gap
    private bool dayToWater = false;
    private FarmInventory inventory;
    private bool spawned = false;

    public float Pitch { get { EnsureTiles(); return pitch; } }
    public SprinklerData[] Kinds { get { return kinds; } }
    public int PlacedCount { get { return placed.Count; } }

    private void Awake()
    {
        if (tileManager == null)
            tileManager = FindFirstObjectByType<FarmTIleManager>();
        if (dayNight == null)
        {
            GameObject controller = GameObject.Find("DayNightController");
            if (controller != null)
                dayNight = controller.GetComponent<DayNightControl>();
        }
    }

    private void OnEnable()
    {
        Active = this;
    }

    private void OnDisable()
    {
        if (Active == this)
            Active = null;
    }

    private void Start()
    {
        if (dayNight != null)
            dayNight.dayPassedEvent.AddListener(OnDayPassed);
        SpawnRemembered();
    }

    private void OnDestroy()
    {
        if (dayNight != null)
            dayNight.dayPassedEvent.RemoveListener(OnDayPassed);
        foreach (KeyValuePair<FarmTileControl, UnityAction> listener in tileListeners)
            if (listener.Key != null)
                listener.Key.tileCondChangedEvent.RemoveListener(listener.Value);
        tileListeners.Clear();
    }

    private FarmInventory Inventory()
    {
        if (inventory == null && FarmFund.Instance != null)
            inventory = FarmFund.Instance.Inventory;
        return inventory;
    }

    private bool OwnsWell()
    {
        FarmInventory items = Inventory();
        return items != null && items.ownsWell;
    }

    // ---------------------------------------------------------------- the plots and their corners

    //collects the tiles again when the tile manager has more (or fewer) of them: the field is laid out in its Start and
    //the southwest field is added when its deed is bought
    private void EnsureTiles()
    {
        if (tileManager == null || tileManager.transform.childCount == tileCount)
            return;
        tileCount = tileManager.transform.childCount;
        tileManager.GetComponentsInChildren(tiles);
        if (tileManager.FarmTile != null)
            pitch = tileManager.FarmTile.transform.localScale.x + tileManager.gapSizeBetweenTiles;
        corners.Clear();
        var seen = new HashSet<string>();
        float half = pitch / 2f;
        foreach (FarmTileControl tile in tiles)
        {
            if (!tileListeners.ContainsKey(tile))
            {
                FarmTileControl t = tile;
                UnityAction listener = () => OnTileChanged(t);
                tile.tileCondChangedEvent.AddListener(listener);
                tileListeners.Add(tile, listener);
            }
            Vector3 centre = tile.transform.position;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 point = new Vector3(centre.x + sx * half, 0f, centre.z + sz * half);
                    string key = CornerKey(point);
                    if (seen.Add(key))
                        corners.Add(new Corner { position = PositionOf(key), key = key });
                }
        }
    }

    //what the inventory remembers a corner by: its ground position in steps of 'keyStep'
    public string CornerKey(Vector3 point)
    {
        return Mathf.RoundToInt(point.x / keyStep) + "," + Mathf.RoundToInt(point.z / keyStep);
    }

    //the ground position of a remembered corner
    public Vector3 PositionOf(string key)
    {
        string[] parts = key.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int z))
            return Vector3.zero;
        return new Vector3(x * keyStep, 0f, z * keyStep);
    }

    //the corner point closest to 'point' on the ground, if one lies within 'within' metres (no corner otherwise)
    public Corner NearestCorner(Vector3 point, float within)
    {
        EnsureTiles();
        Corner best = new Corner();
        float bestDistance = within * within;
        for (int i = 0; i < corners.Count; i++)
        {
            float dx = corners[i].position.x - point.x, dz = corners[i].position.z - point.z;
            float distance = dx * dx + dz * dz;
            if (distance <= bestDistance)
            {
                best = corners[i];
                bestDistance = distance;
            }
        }
        return best;
    }

    public IReadOnlyList<Corner> GetCorners()
    {
        EnsureTiles();
        return corners;
    }

    //true when a sprinkler of this reach on this corner waters the tile
    public bool Covers(Vector3 corner, int reach, FarmTileControl tile)
    {
        float limit = reach * Pitch;
        Vector3 centre = tile.transform.position;
        return Mathf.Abs(centre.x - corner.x) < limit && Mathf.Abs(centre.z - corner.z) < limit;
    }

    //the plots a sprinkler of this kind on this corner waters (for the tests and the footprint)
    public List<FarmTileControl> TilesCoveredBy(SprinklerData kind, Vector3 corner)
    {
        EnsureTiles();
        var covered = new List<FarmTileControl>();
        if (kind != null)
            foreach (FarmTileControl tile in tiles)
                if (tile != null && Covers(corner, kind.reach, tile))
                    covered.Add(tile);
        return covered;
    }

    // ---------------------------------------------------------------- placing and picking up

    public enum Problem
    {
        None,
        NoCorner,//the aim is not near a corner point between the plots
        NoWell,
        TooFar,
        Occupied,//a sprinkler stands there already
        NoneInBag
    }

    public static string Explain(Problem problem)
    {
        switch (problem)
        {
            case Problem.NoWell: return SprinklerData.WellRequired + ".";
            case Problem.TooFar: return "Too far: walk closer to place the sprinkler.";
            case Problem.Occupied: return "A sprinkler is already there.";
            case Problem.NoneInBag: return "You have no sprinkler of that kind left.";
            case Problem.NoCorner: return "Place it on a corner between the plots.";
        }
        return "";
    }

    //why this kind cannot go on this corner, for a player standing at 'from' who reaches 'reach' metres
    public Problem ProblemAt(SprinklerData kind, Corner corner, Vector3 from, float reach)
    {
        if (!corner.IsValid)
            return Problem.NoCorner;
        if (!OwnsWell())
            return Problem.NoWell;
        Vector3 offset = corner.position - from;
        offset.y = 0f;
        if (offset.magnitude > reach)
            return Problem.TooFar;
        if (IsOccupied(corner.key))
            return Problem.Occupied;
        FarmInventory items = Inventory();
        if (kind == null || items == null || items.GetSprinklers(kind) <= 0)
            return Problem.NoneInBag;
        return Problem.None;
    }

    public bool IsOccupied(string key)
    {
        if (placed.ContainsKey(key))
            return true;
        FarmInventory items = Inventory();
        return items != null && items.SprinklerAt(key) != null;
    }

    public PlacedSprinkler SprinklerAt(string key)
    {
        return key != null && placed.TryGetValue(key, out PlacedSprinkler sprinkler) ? sprinkler : null;
    }

    //one sprinkler from the bag onto the corner (the inventory checks the well, the count and the corner again);
    //it waters at once
    public PlacedSprinkler Place(SprinklerData kind, Corner corner)
    {
        FarmInventory items = Inventory();
        if (!corner.IsValid || items == null || placed.ContainsKey(corner.key) || !items.TryPlaceSprinkler(kind, corner.key))
            return null;
        PlacedSprinkler sprinkler = Spawn(kind, corner.key);
        if (sprinkler != null)
            WaterAround(sprinkler, true);
        return sprinkler;
    }

    //the placed sprinkler closest to 'position' on the ground, if one stands within 'within' metres (null otherwise)
    public PlacedSprinkler NearestPlaced(Vector3 position, float within)
    {
        PlacedSprinkler best = null;
        float bestDistance = within;
        foreach (PlacedSprinkler sprinkler in placed.Values)//a handful at most
        {
            if (sprinkler == null)
                continue;
            float distance = sprinkler.GroundDistance(position);
            if (distance <= bestDistance)
            {
                best = sprinkler;
                bestDistance = distance;
            }
        }
        return best;
    }

    //X next to a placed sprinkler: it goes back into the bag
    public bool PickUp(PlacedSprinkler sprinkler)
    {
        if (sprinkler == null)
            return false;
        FarmInventory items = Inventory();
        if (items == null || items.TryPickUpSprinkler(sprinkler.CornerKey) == null)
            return false;
        placed.Remove(sprinkler.CornerKey);
        sprinkler.gameObject.SetActive(false);//gone at once, not at the end of the frame
        Destroy(sprinkler.gameObject);
        return true;
    }

    //the sprinklers the inventory remembers stand again when The Farm loads
    private void SpawnRemembered()
    {
        if (spawned)
            return;
        FarmInventory items = Inventory();
        if (items == null)
            return;
        spawned = true;
        foreach (FarmInventory.SprinklerSpot spot in items.placedSprinklers)
            if (spot != null && spot.sprinkler != null && !placed.ContainsKey(spot.corner))
                Spawn(spot.sprinkler, spot.corner);
    }

    private PlacedSprinkler Spawn(SprinklerData kind, string key)
    {
        if (kind == null || kind.prefab == null)
            return null;
        GameObject go = Instantiate(kind.prefab, PositionOf(key), Quaternion.identity, transform);
        go.name = kind.displayName + " " + key;
        PlacedSprinkler sprinkler = go.GetComponent<PlacedSprinkler>();
        if (sprinkler == null)
            sprinkler = go.AddComponent<PlacedSprinkler>();
        sprinkler.Setup(this, kind, key);
        placed[key] = sprinkler;
        return sprinkler;
    }

    // ---------------------------------------------------------------- watering

    //the day passed: the tiles dry in their own listeners, so the sprinklers water at the end of the frame
    private void OnDayPassed()
    {
        dayToWater = true;
    }

    //a plot turned Tilled (the hoe, or it dried): a sprinkler that covers it waters it at the end of the frame
    private void OnTileChanged(FarmTileControl tile)
    {
        if (tile != null && tile.tileCond == FarmTileControl.FarmTileCond.Tilled && placed.Count > 0 && !tilledToWater.Contains(tile))
            tilledToWater.Add(tile);
    }

    private void LateUpdate()
    {
        EnsureTiles();//new tiles get their listener (a count check when nothing changed)
        if (!spawned)
            SpawnRemembered();//a Farm Fund made after Start (a test)
        if (dayToWater)
        {
            dayToWater = false;
            tilledToWater.Clear();//the day's watering covers them
            WaterAll();
        }
        if (tilledToWater.Count > 0)
        {
            bool sound = true;
            for (int i = 0; i < tilledToWater.Count; i++)
            {
                FarmTileControl tile = tilledToWater[i];
                if (tile == null || tile.tileCond != FarmTileControl.FarmTileCond.Tilled || !OwnsWell())
                    continue;
                foreach (PlacedSprinkler sprinkler in placed.Values)
                    if (sprinkler != null && Covers(sprinkler.transform.position, sprinkler.Kind.reach, tile))
                    {
                        tile.WaterTile(false);
                        sprinkler.Spray();
                        if (sound)
                            PlaySpray();
                        sound = false;
                        wateredEvent.Invoke();
                        break;
                    }
            }
            tilledToWater.Clear();
        }
    }

    //every sprinkler waters its plots (one spray sound for all of them)
    public void WaterAll()
    {
        bool sound = true;
        foreach (PlacedSprinkler sprinkler in placed.Values)
            if (sprinkler != null)
            {
                WaterAround(sprinkler, sound);
                sound = false;
            }
    }

    //waters the tilled plots this sprinkler covers; returns how many it watered (0 without the well)
    public int WaterAround(PlacedSprinkler sprinkler, bool withSound)
    {
        if (sprinkler == null || !OwnsWell())
            return 0;
        EnsureTiles();
        Vector3 corner = sprinkler.transform.position;
        int reach = sprinkler.Kind != null ? sprinkler.Kind.reach : 1;
        int watered = 0;
        for (int i = 0; i < tiles.Count; i++)
        {
            FarmTileControl tile = tiles[i];
            if (tile == null || tile.tileCond == FarmTileControl.FarmTileCond.Grass || !Covers(corner, reach, tile))
                continue;
            tile.WaterTile(false);//a watered plot stays wet for longer
            watered++;
        }
        sprinkler.Spray();
        if (withSound)
            PlaySpray();
        wateredEvent.Invoke();
        return watered;
    }

    private void PlaySpray()
    {
        if (sprayAudio != null && spraySound != null)
            sprayAudio.PlayOneShot(spraySound);
    }
}
