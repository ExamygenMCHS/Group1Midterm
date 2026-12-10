using UnityEngine;

//keeps a hanging thing in the farmer's hand level (the bucket): it turns with the farmer but never tips with the arm
[DefaultExecutionOrder(200)]//after the FarmerAnimator has posed the arm in LateUpdate
public class HangUpright : MonoBehaviour
{
    private Transform farmer;

    private void LateUpdate()
    {
        if (farmer == null)
        {
            PlayerStateControl player = GetComponentInParent<PlayerStateControl>();
            farmer = player != null ? player.transform : transform.root;
        }
        Vector3 forward = Vector3.ProjectOnPlane(farmer.forward, Vector3.up);
        if (forward.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(forward);
    }
}
