using UnityEngine;

/// <summary>
/// Turns a world space sprite to face the camera.
///
/// Anything parented under this transform is carried by its rotation, so a child sitting at a local
/// offset swings through the world as the camera moves. Keep offset children out of a billboarded
/// transform, or the point they mark looks like it is drifting.
/// </summary>
public class CameraFacingUIHandler : MonoBehaviour
{
    public enum FacingMode
    {
        /// <summary>Faces the camera fully. For a badge that should read flat on screen.</summary>
        Full,

        /// <summary>Turns around the world Y axis only, so an upright part stays upright.</summary>
        YawOnly,
    }

    [SerializeField] private FacingMode _mode = FacingMode.Full;

    private Camera _camera;

    private void Awake()
    {
        _camera = Camera.main;
    }

    private void Update()
    {
        LookAtCamera();
    }

    private void LookAtCamera()
    {
        if (_camera == null) { return; }

        Vector3 oppositeCameraDirection = _camera.transform.forward * -1f;

        if (_mode == FacingMode.YawOnly)
        {
            oppositeCameraDirection.y = 0f;
            if (oppositeCameraDirection.sqrMagnitude < 0.0001f) { return; }
        }
        else
        {
            //LookAt keeps world up as the up axis, which is undefined when the look direction is
            //parallel to it. Looking almost straight down makes the rotation snap, so the last
            //degrees are held back.
            const float minHorizontal = 0.08f;
            Vector2 horizontal = new Vector2(oppositeCameraDirection.x, oppositeCameraDirection.z);
            if (horizontal.sqrMagnitude < minHorizontal * minHorizontal)
            {
                if (horizontal.sqrMagnitude < 0.0000001f) { return; }
                horizontal = horizontal.normalized * minHorizontal;
                oppositeCameraDirection.x = horizontal.x;
                oppositeCameraDirection.z = horizontal.y;
            }
        }

        transform.LookAt(oppositeCameraDirection + transform.position);
    }
}
