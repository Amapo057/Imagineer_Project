using UnityEngine;

public sealed class ExitButtonPlacement : MonoBehaviour
{
    [SerializeField] private ProductionSeating seating;
    [SerializeField] private Transform label;
    private Pose tablePose;
    private bool waitingForTable;

    private void Awake()
    {
        tablePose = new Pose(transform.localPosition, transform.localRotation);
        if (seating.anchor.IsReady) return;

        // FieldRoot is hidden until the center marker is aligned.
        waitingForTable = true;
        transform.SetParent(seating.head.transform, false);
        transform.SetLocalPositionAndRotation(new Vector3(-0.18f, -0.19f, 0.42f), Quaternion.Euler(-45f, 0f, 0f));
    }

    private void LateUpdate()
    {
        if (waitingForTable && seating.anchor.IsReady)
        {
            waitingForTable = false;
            transform.SetParent(seating.field, false);
            transform.SetLocalPositionAndRotation(tablePose.position, tablePose.rotation);
        }

        if (!seating.IsReady) return;
        if (seating.PositiveSide) label.Rotate(0f, 0f, 180f, Space.Self);
        enabled = false;
    }
}
