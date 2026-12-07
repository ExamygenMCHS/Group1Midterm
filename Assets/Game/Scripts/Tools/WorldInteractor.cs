using UnityEngine;
using UnityEngine.InputSystem;

//sits on the player. Every frame it looks for the closest WorldInteractable in reach (a tool on the ground,
//the well, the pond), shows its popup prompt above the hotbar, and uses it when E is pressed.
//E also plants and harvests (PlantManager); when a prompt is up, E belongs to the prompt.
//Some things are worked by holding E (a tree, a rock, a bush): while E stays down, the next swing starts as soon as
//the last one has finished, until E is let go, the object is gone or the player walks out of reach.
[DefaultExecutionOrder(-10)]//decides who gets E before the PlantManager reads it
public class WorldInteractor : MonoBehaviour
{
    [SerializeField]
    private Hotbar hotbar;
    [SerializeField]
    private WateringCanTank wateringCanTank;
    [SerializeField]
    private PlayerStateControl playerStateControl;
    [SerializeField]
    private InteractionPrompt prompt;
    [SerializeField]
    private Key interactKey = Key.E;
    //found on the player when empty (scenes saved before these fields were added)
    [SerializeField]
    private PlayerEnergy playerEnergy;
    [SerializeField]
    private PlayerMove playerMove;

    //the player in this scene (harvestables wait for them to step away before they grow back)
    public static WorldInteractor Active { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Active = null;
    }

    private WorldInteractable target;
    private int usedFrame = -1;
    private WorldInteractable holdTarget;//the object E is held on (it repeats while E stays down)
    private bool holdRefused = false;//a swing was refused during this press (wrong tool, no energy): wait for a new press

    private void Awake()
    {
        if (playerStateControl == null)
            playerStateControl = GetComponentInParent<PlayerStateControl>();
        if (playerEnergy == null)
            playerEnergy = GetComponentInParent<PlayerEnergy>();
        if (playerMove == null)
            playerMove = GetComponentInParent<PlayerMove>();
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

    private void Update()
    {
        WorldInteractable closest = FindClosest();
        if (closest != target)
        {
            if (target != null)
                target.SetTargeted(false);
            target = closest;
            if (target != null)
                target.SetTargeted(true);
        }

        Keyboard keyboard = Keyboard.current;
        bool pressed = keyboard != null && keyboard[interactKey].wasPressedThisFrame;
        bool held = keyboard != null && keyboard[interactKey].isPressed;
        if (!held || holdTarget != target)//let go, or walked away from it: holding stops
        {
            holdTarget = null;
            holdRefused = false;
        }
        if (pressed)
            holdRefused = false;

        //while a swing on the held object plays the prompt stays up, so it does not blink off between swings
        bool working = holdTarget != null && holdTarget == target && playerStateControl != null && playerStateControl.IsBusy();
        string text = target != null && (CanAct() || working) ? target.GetPrompt(this) : null;
        bool usable = text != null && target.CanInteract(this);
        if (prompt != null)
        {
            if (text != null)
                prompt.Show(text, usable);
            else
                prompt.Hide();
        }
        if (!usable)
            return;
        if (pressed)
            InteractAndHold();
        else if (held && target == holdTarget && !holdRefused && CanAct())
            InteractAndHold();
    }

    //E on the object; for one worked by holding E, remember it so the next swing follows while E stays down
    private void InteractAndHold()
    {
        WorldInteractable used = target;
        bool tried = Interact();
        if (used == null || !used.RepeatsWhileHeld)
            return;
        holdTarget = used;
        //it was asked but no swing started (it told the player why): no more tries until E is pressed again
        if (tried && CanAct())
            holdRefused = true;
    }

    //uses the object in reach (what E does); returns false when there is nothing to use
    public bool Interact()
    {
        if (target == null || !CanAct() || target.GetPrompt(this) == null || !target.CanInteract(this))
            return false;
        usedFrame = Time.frameCount;
        target.Interact(this);
        return true;
    }

    //true when E belongs to the prompt this frame (the PlantManager then leaves it alone)
    public bool ClaimsInteractKey()
    {
        if (usedFrame == Time.frameCount)
            return true;
        return target != null && CanAct() && target.GetPrompt(this) != null && target.CanInteract(this);
    }

    private WorldInteractable FindClosest()
    {
        WorldInteractable best = null;
        float bestDistance = 0f;
        Vector3 position = transform.position;
        var all = WorldInteractable.All;
        for (int i = 0; i < all.Count; i++)//indexed: no enumerator over the interface each frame
        {
            WorldInteractable thing = all[i];
            float distance = thing.DistanceOutsideReach(position);
            if (distance > 0f || (best != null && distance >= bestDistance) || thing.GetPrompt(this) == null)
                continue;
            best = thing;
            bestDistance = distance;
        }
        return best;
    }

    //not in the middle of an action, not in bed
    private bool CanAct()
    {
        return playerStateControl == null || playerStateControl.CanStartAction();
    }

    public WorldInteractable GetTarget()
    {
        return target;
    }
    public Hotbar GetHotbar()
    {
        return hotbar;
    }
    public WateringCanTank GetWateringCanTank()
    {
        return wateringCanTank;
    }
    public PlayerStateControl GetPlayerStateControl()
    {
        return playerStateControl;
    }
    public PlayerEnergy GetPlayerEnergy()
    {
        return playerEnergy;
    }
    public PlayerMove GetPlayerMove()
    {
        return playerMove;
    }
}
