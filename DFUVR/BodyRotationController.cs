using UnityEngine;

namespace DFUVR
{
    // Places the body (Var.body: the sheath, scabbards, belt, body slots and put-away weapons hang from it)
    // under the head, at the hips, facing where the player faces.
    //
    // Its yaw is kept in VRParent's frame, so snap and smooth turning carry it round with the player. It
    // follows the head's facing: never more than Deadzone off it (turning the head further drags the body
    // along at once), and easing the rest of the way at FollowSpeed, so looking around briefly doesn't swing
    // the hips but turning to face somewhere does. Looking straight up or down still gives a facing (from
    // the top of the head).
    public class BodyRotationController : MonoBehaviour
    {
        public Transform vrCamera;
        public Transform body;

        // Degrees: how far the head may turn before the body comes with it, and how fast it catches up
        const float Deadzone = 25f;
        const float FollowSpeed = 90f;
        // Metres (the player's own, scaled with the rig): the body's origin is this far straight below the eyes
        // (the body slots, back grips and the saved sheath position are all measured from it)
        const float HipsBelowEyes = 0.6f;

        float yaw;

        void Start()
        {
            vrCamera = Var.VRCamera.transform;
            body = GameObject.Find("Body").transform;
            body.transform.parent = GameObject.Find("VRParent").transform;
            yaw = HeadYaw();
        }

        // The head's facing, in degrees about VRParent's up
        float HeadYaw()
        {
            Transform parent = body.parent;
            Vector3 forward = parent != null ? parent.InverseTransformDirection(vrCamera.forward) : vrCamera.forward;
            Vector3 up = parent != null ? parent.InverseTransformDirection(vrCamera.up) : vrCamera.up;
            // Looking down, the top of the head points forward; looking up, the back of it does
            Vector3 flat = forward - up * forward.y;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1e-6f) return yaw;
            return Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        }

        void Update()
        {
            if (vrCamera == null || body == null) return;
            float head = HeadYaw();
            float difference = Mathf.DeltaAngle(yaw, head);
            if (Mathf.Abs(difference) > Deadzone)
                yaw += difference - Mathf.Sign(difference) * Deadzone;
            yaw = Mathf.MoveTowardsAngle(yaw, head, FollowSpeed * Time.deltaTime);
            body.localRotation = Quaternion.Euler(0f, yaw, 0f);

            Vector3 eyes = vrCamera.position;
            body.position = new Vector3(eyes.x, eyes.y - HipsBelowEyes * Var.worldScale, eyes.z);
        }

        // Faces the body where the head faces now (recentring)
        public void ResetRotation()
        {
            if (vrCamera == null || body == null) return;
            yaw = HeadYaw();
            body.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        // Snap turning turns VRParent, which carries the body with it: nothing to do
        public void ResetLastRotationY() { }
    }
}
