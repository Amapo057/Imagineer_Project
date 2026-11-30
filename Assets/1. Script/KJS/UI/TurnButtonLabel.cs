using TMPro;
using UnityEngine;

[RequireComponent(typeof(TextMeshProUGUI))]
public sealed class TurnButtonLabel : MonoBehaviour
{
    [SerializeField] private ProductionSeating seating;
    private TextMeshProUGUI label;
    private Quaternion initialRotation;
    private bool flipped;

    private void Awake()
    {
        label = GetComponent<TextMeshProUGUI>();
        initialRotation = transform.localRotation;
    }

    private void LateUpdate()
    {
        string caption = VRGameSession.Game.State.CurrentPlayer == PlayerSide.Me ? "턴 종료" : "상대턴";
        if (label.text != caption) label.text = caption;

        bool reverse = seating != null && seating.PositiveSide;
        if (flipped == reverse) return;
        flipped = reverse;
        transform.localRotation = flipped
            ? initialRotation * Quaternion.AngleAxis(180f, Vector3.forward)
            : initialRotation;
    }
}
