using UnityEngine;
using UnityEngine.Events;

//the little double gate in the animal pen's way in. It swings open by itself as the farmer comes up, always away
//from the side they are on, and shuts behind them. The animals never use it: they keep clear of the doorway.
public class PenGate : MonoBehaviour
{
    public enum GateState { Closed, Opening, Open, Closing }

    [Tooltip("Hinged at the west post; its own x axis runs to the middle of the gate")]
    [SerializeField] private Transform westLeaf;
    [Tooltip("Hinged at the east post, turned half way round so it also reaches to the middle")]
    [SerializeField] private Transform eastLeaf;

    [Header("The farmer's distance from the middle of the gate")]
    [SerializeField, Min(0.5f)] private float openDistance = 1.9f;
    [Tooltip("Larger than the open distance, so the gate does not flap at the edge")]
    [SerializeField, Min(0.5f)] private float closeDistance = 2.3f;

    [Header("Swing")]
    [SerializeField, Range(45f, 120f)] private float openAngle = 95f;
    [SerializeField, Min(0.05f)] private float swingSeconds = 0.45f;

    //fired with the new state every time it changes
    public UnityEvent<GateState> stateChanged = new UnityEvent<GateState>();

    private float swing;//0 shut, 1 open
    private float side = 1f;//+1 swings into the pen (south), -1 out of it

    public GateState State { get; private set; }

    private void Start()
    {
        Pose();
    }

    private void Update()
    {
        bool near = FarmerIsNear();
        if (near && (State == GateState.Closed || State == GateState.Closing))
        {
            if (swing <= 0f)//a half-shut gate opens again the way it was going
                side = transform.InverseTransformPoint(WorldInteractor.Active.transform.position).z > 0f ? 1f : -1f;
            ChangeState(GateState.Opening);
        }
        else if (!near && (State == GateState.Open || State == GateState.Opening))
            ChangeState(GateState.Closing);

        if (State != GateState.Opening && State != GateState.Closing)
            return;
        float target = State == GateState.Opening ? 1f : 0f;
        swing = Mathf.MoveTowards(swing, target, Time.deltaTime / swingSeconds);
        Pose();
        if (swing == target)
            ChangeState(State == GateState.Opening ? GateState.Open : GateState.Closed);
    }

    private bool FarmerIsNear()
    {
        if (WorldInteractor.Active == null)
            return false;
        Vector3 offset = WorldInteractor.Active.transform.position - transform.position;
        offset.y = 0f;
        bool opened = State == GateState.Opening || State == GateState.Open;
        return offset.magnitude < (opened ? closeDistance : openDistance);
    }

    private void Pose()
    {
        float angle = Mathf.SmoothStep(0f, openAngle, swing) * side;
        if (westLeaf != null)
            westLeaf.localRotation = Quaternion.Euler(0f, angle, 0f);
        if (eastLeaf != null)
            eastLeaf.localRotation = Quaternion.Euler(0f, 180f - angle, 0f);
    }

    private void ChangeState(GateState next)
    {
        State = next;
        stateChanged.Invoke(next);
    }
}
