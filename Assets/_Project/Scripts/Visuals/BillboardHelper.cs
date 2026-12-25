using UnityEngine;

namespace IssizOrman.Visuals
{
    /// <summary>
    /// Keeps 2.5D sprites and world-space UI (such as enemy HP bars) oriented toward the camera.
    /// Defaults to Y-axis cylindrical billboarding so sprites stay vertical and never clip into the ground
    /// under angled 3/4 cameras.
    /// </summary>
    [DisallowMultipleComponent]
    public class BillboardHelper : MonoBehaviour
    {
        [Tooltip("When true, rotates only around the world Y axis (cylindrical). When false, fully matches camera orientation.")]
        public bool lockYAxisOnly = true;

        [Tooltip("Optional camera override. Uses Camera.main when left unassigned.")]
        public Camera targetCamera;

        [Tooltip("Flips forward direction 180 degrees if the attached visual faces -Z.")]
        public bool invertForward = false;

        private Camera _cachedCamera;

        private void LateUpdate()
        {
            Camera cam = targetCamera != null ? targetCamera : _cachedCamera;
            if (cam == null)
            {
                cam = Camera.main;
                _cachedCamera = cam;
            }

            if (cam == null)
                return;

            if (lockYAxisOnly)
            {
                Vector3 forward = cam.transform.forward;
                forward.y = 0f;

                if (forward.sqrMagnitude < 0.0001f)
                    return;

                if (invertForward)
                    forward = -forward;

                transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            }
            else
            {
                Vector3 forward = invertForward ? -cam.transform.forward : cam.transform.forward;
                transform.rotation = Quaternion.LookRotation(forward, cam.transform.up);
            }
        }
    }
}
