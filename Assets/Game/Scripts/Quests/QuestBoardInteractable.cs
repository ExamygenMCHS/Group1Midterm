using UnityEngine;

// Makes the quest board use the same "E" popup prompt as the tools, the well and the truck.
// QuestBoard adds this itself, so there is nothing to set up in the scene.
[RequireComponent(typeof(QuestBoard))]
public class QuestBoardInteractable : WorldInteractable
{
    [SerializeField, Min(0.1f)] private float reach = 3f;

    private QuestBoard board;

    private QuestBoard Board
    {
        get { if (board == null) board = GetComponent<QuestBoard>(); return board; }
    }

    public override float DistanceOutsideReach(Vector3 playerPosition)
    {
        Vector3 offset = playerPosition - transform.position;
        offset.y = 0f;
        return offset.magnitude - Mathf.Max(0.1f, reach);
    }

    public override string GetPrompt(WorldInteractor player)
    {
        if (FarmTrip.IsAway || !Board.HasClaimable())
            return null;
        return "Claim quest rewards";
    }

    public override void Interact(WorldInteractor player)
    {
        Board.ClaimAll();
    }
}
