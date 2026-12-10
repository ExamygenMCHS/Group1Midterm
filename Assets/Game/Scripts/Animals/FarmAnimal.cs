using UnityEngine;
using UnityEngine.Events;

//a farm animal roaming its pen: it stands, walks to a random free spot, or grazes. A small state machine; the
//animator plays the clip named for the state, so each species only differs in numbers and clip names.
public class FarmAnimal : MonoBehaviour
{
    public enum AnimalState { Idle, Walking, Eating }

    public enum Species { Cow, Sheep, Chicken }

    [SerializeField] private Species species;
    [SerializeField] private Animator animator;

    [Header("Animator state names")]
    [SerializeField] private string idleAnimation = "Idle";
    [SerializeField] private string walkAnimation = "Walk";
    [SerializeField] private string eatAnimation = "Eat";

    [Header("Movement")]
    [SerializeField, Min(0.05f)] private float walkSpeed = 0.6f;
    [SerializeField, Min(1f)] private float turnSpeed = 160f;
    [Tooltip("Room the animal takes on the ground; it keeps this far from the fence and from others")]
    [SerializeField, Min(0.05f)] private float bodyRadius = 0.5f;

    [Header("Behaviour (seconds, min and max)")]
    [SerializeField] private Vector2 idleSeconds = new Vector2(1.5f, 4f);
    [SerializeField] private Vector2 eatSeconds = new Vector2(3f, 6f);
    [Tooltip("How often a rest ends in grazing instead of a walk")]
    [SerializeField, Range(0f, 1f)] private float eatChance = 0.35f;

    private const float FarmerRadius = 0.45f;
    private const float Arrived = 0.1f;
    private const float Blend = 0.2f;
    private const float BabySize = 0.55f;

    //fired with the new state every time it changes
    public UnityEvent<AnimalState> stateChanged = new UnityEvent<AnimalState>();

    private AnimalPen pen;
    private Vector3 target;
    private float timeLeft;
    private float held;//the farmer is milking or shearing it
    private FarmInventory.AnimalRecord record;

    public Species Kind { get { return species; } }
    public AnimalState State { get; private set; }
    public float BodyRadius { get { return bodyRadius * transform.localScale.x; } }
    public AnimalPen Pen { get { return pen; } }
    public AnimalData Data { get; private set; }
    public bool IsAdult { get; private set; } = true;

    //the day it was last milked, shorn or laid an egg (remembered by the Farm Fund)
    public int ProducedDay
    {
        get { return record != null ? record.producedDay : FarmInventory.LongAgo; }
        set
        {
            if (record != null)
                record.producedDay = value;
        }
    }

    //the herd tells the animal what kind it is and where the inventory remembers it
    public void Join(AnimalData kind, FarmInventory.AnimalRecord remembered)
    {
        Data = kind;
        record = remembered;
        Grow();
    }

    //a baby is small until its kind's growing days have passed
    public void Grow()
    {
        IsAdult = record == null || Data == null || AnimalHerd.Today() - record.bornDay >= Data.growDays;
        transform.localScale = Vector3.one * (IsAdult ? 1f : BabySize);
    }

    //stand still for this long
    public void Hold(float seconds)
    {
        held = seconds;
        ChangeState(AnimalState.Idle);
    }

    private void OnEnable()
    {
        pen = GetComponentInParent<AnimalPen>();
        if (pen != null)
            pen.Add(this);
        ChangeState(AnimalState.Idle);
    }

    private void OnDisable()
    {
        if (pen != null)
            pen.Remove(this);
    }

    private void Update()
    {
        if (pen == null)
            return;
        if (held > 0f)
        {
            held -= Time.deltaTime;
            return;
        }
        timeLeft -= Time.deltaTime;
        if (State == AnimalState.Walking)
            Walk();
        else if (timeLeft <= 0f)
            ChooseNext();
    }

    private void ChooseNext()
    {
        if (State == AnimalState.Idle && Random.value < eatChance)
            ChangeState(AnimalState.Eating);
        else if (!TryStartWalk())
            ChangeState(AnimalState.Idle);//nowhere free right now: rest and try again
    }

    private bool TryStartWalk()
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector3 point = pen.RandomPoint(bodyRadius);
            point.y = transform.position.y;
            Vector3 step = Vector3.MoveTowards(transform.position, point, bodyRadius);
            if ((point - transform.position).sqrMagnitude < 1f || Blocked(step))
                continue;
            target = point;
            ChangeState(AnimalState.Walking);
            return true;
        }
        return false;
    }

    //turns toward the target and walks once it roughly faces it
    private void Walk()
    {
        Vector3 toTarget = target - transform.position;
        toTarget.y = 0f;
        if (toTarget.magnitude <= Arrived || timeLeft <= 0f)
        {
            ChangeState(AnimalState.Idle);
            return;
        }
        Quaternion look = Quaternion.LookRotation(toTarget);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
        if (Quaternion.Angle(transform.rotation, look) > 40f)
            return;
        Vector3 next = Vector3.MoveTowards(transform.position, target, walkSpeed * Time.deltaTime);
        if (Blocked(next))
            ChangeState(AnimalState.Idle);
        else
            transform.position = next;
    }

    private bool Blocked(Vector3 to)
    {
        Transform farmer = WorldInteractor.Active != null ? WorldInteractor.Active.transform : null;
        return pen.IsBlocked(this, transform.position, to, farmer, FarmerRadius);
    }

    private void ChangeState(AnimalState next)
    {
        State = next;
        switch (next)
        {
            case AnimalState.Idle:
                timeLeft = Random.Range(idleSeconds.x, idleSeconds.y);
                Play(idleAnimation);
                break;
            case AnimalState.Eating:
                timeLeft = Random.Range(eatSeconds.x, eatSeconds.y);
                Play(eatAnimation);
                break;
            case AnimalState.Walking:
                //long enough to turn round and get there; gives up after that
                timeLeft = Vector3.Distance(transform.position, target) / walkSpeed + 360f / turnSpeed;
                Play(walkAnimation);
                break;
        }
        stateChanged.Invoke(next);
    }

    private void Play(string state)
    {
        if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            animator.CrossFadeInFixedTime(state, Blend);
    }
}
