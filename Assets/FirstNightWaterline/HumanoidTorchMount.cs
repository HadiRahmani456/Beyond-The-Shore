using UnityEngine;

namespace FirstNight
{
    [DisallowMultipleComponent]
    public sealed class HumanoidTorchMount : MonoBehaviour
    {
        [SerializeField] Animator body;
        [SerializeField] Transform heldTorch;
        [SerializeField] Vector3 gripPosition;
        [SerializeField] Vector3 gripEulerAngles;
        Transform hand;

        void OnEnable()
        {
            hand = body != null && body.avatar != null && body.avatar.isValid && body.avatar.isHuman
                ? body.GetBoneTransform(HumanBodyBones.RightHand) : null;
            if (hand == null || heldTorch == null || hand.IsChildOf(heldTorch))
            {
                Debug.LogWarning("Humanoid Torch Mount: assign a valid humanoid Animator and Held torch. The body must not be under the torch.", this);
                enabled = false;
            }
        }

        void LateUpdate()
        {
            if (hand == null || heldTorch == null || !heldTorch.gameObject.activeInHierarchy) return;
            heldTorch.SetPositionAndRotation(hand.TransformPoint(gripPosition),
                hand.rotation * Quaternion.Euler(gripEulerAngles));
        }
    }
}
