using UnityEngine;

//a sprinkler standing on a corner point between the plots (spawned by the SprinklerField). X picks it up again
//(it goes back into the bag; the SprinklerPlacer reads the key). It is not a WorldInteractable on purpose: E and Space
//stay with the plots around it (till, water, plant, harvest), and their prompts are never hidden by it.
//Its head turns slowly and spins up for a moment while it sprays.
//Its collider is a small untagged trigger in the gap between the plots: it never blocks the farmer or the tile check.
public class PlacedSprinkler : MonoBehaviour
{
    [SerializeField]
    private Transform head;//turns around its local Y axis
    [SerializeField]
    private float idleSpin = 25f;//degrees per second
    [SerializeField]
    private float spraySpin = 540f;
    [SerializeField]
    private float spraySeconds = 1.4f;
    [SerializeField]
    private ParticleSystem spray;
    [SerializeField]
    private int sprayParticles = 40;

    private SprinklerField field;
    private float sprayLeft = 0f;

    public SprinklerData Kind { get; private set; }
    public string CornerKey { get; private set; }
    public bool IsSpraying { get { return sprayLeft > 0f; } }

    public void Setup(SprinklerField owner, SprinklerData kind, string cornerKey)
    {
        field = owner;
        Kind = kind;
        CornerKey = cornerKey;
    }

    //metres on the ground from 'position' to this sprinkler
    public float GroundDistance(Vector3 position)
    {
        Vector3 offset = position - transform.position;
        offset.y = 0f;
        return offset.magnitude;
    }

    //X next to it: back into the bag, with a message and the item sound
    public bool PickUp(Hotbar hotbar)
    {
        if (field == null || !field.PickUp(this))
            return false;
        if (hotbar != null)
        {
            hotbar.Tell((Kind != null ? Kind.displayName : "Sprinkler") + " picked up.");
            if (hotbar.TryGetComponent(out FarmPlayerAudio playerAudio) && Kind != null)
                playerAudio.PlayItemSound(Kind.item);
        }
        return true;
    }

    //a burst of water and a quick spin of the head (no allocation: the particles are emitted from the pool)
    public void Spray()
    {
        sprayLeft = spraySeconds;
        if (spray != null)
            spray.Emit(sprayParticles);
    }

    private void Update()
    {
        if (head == null)
            return;
        float speed = idleSpin;
        if (sprayLeft > 0f)
        {
            sprayLeft -= Time.deltaTime;
            speed = Mathf.Lerp(idleSpin, spraySpin, Mathf.Clamp01(sprayLeft / spraySeconds * 2f));
        }
        head.Rotate(0f, speed * Time.deltaTime, 0f, Space.Self);
    }
}
