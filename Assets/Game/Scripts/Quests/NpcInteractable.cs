using UnityEngine;

// Makes an NPC use the same "E" popup prompt as the tools, the well and the quest board.
// NpcQuestGiver adds this itself, so there is nothing to set up on the prefab or in the scene.
[RequireComponent(typeof(NpcQuestGiver))]
public class NpcInteractable : WorldInteractable
{
    private NpcQuestGiver giver;

    private NpcQuestGiver Giver
    {
        get { if (giver == null) giver = GetComponent<NpcQuestGiver>(); return giver; }
    }

    public override float DistanceOutsideReach(Vector3 playerPosition)
    {
        Vector3 offset = playerPosition - transform.position;
        offset.y = 0f;
        return offset.magnitude - Mathf.Max(0.1f, Giver.talkDistance);
    }

    public override string GetPrompt(WorldInteractor player)
    {
        if (FarmTrip.IsAway)
            return null;
        return Giver.GetPromptText();
    }

    public override void Interact(WorldInteractor player)
    {
        Giver.Interact();
    }
}