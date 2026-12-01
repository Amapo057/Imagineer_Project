using UnityEngine;

internal static class ArrowFacing
{
    internal static void FaceViewer(Transform arrow, Transform viewer, float spriteRoll = 0f)
    {
        if (viewer == null) return;
        Vector3 forward = arrow.position - viewer.position;
        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
            forward = Vector3.ProjectOnPlane(arrow.forward, Vector3.up);
        if (forward.sqrMagnitude <= 0.0001f) forward = Vector3.forward;
        arrow.rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(0f, 0f, spriteRoll);
    }
}
