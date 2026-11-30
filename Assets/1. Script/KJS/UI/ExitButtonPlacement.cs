using UnityEngine;

public sealed class ExitButtonPlacement : MonoBehaviour
{
    [SerializeField] private ProductionSeating seating;
    [SerializeField] private Transform label;

    private void LateUpdate()
    {
        if (!seating.IsReady) return;
        if (seating.PositiveSide) label.Rotate(0f, 0f, 180f, Space.Self);
        enabled = false;
    }
}
