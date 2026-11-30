using UnityEngine;

// Replaces the legacy slot only in the production scene copy. A model follows board state,
// never an unaccepted marker. Removing a physical card does not undo a played card.
public sealed class ProductionCardSlot : MonoBehaviour
{
    public ProductionGameController session;
    public MarkerWorldPos marker;
    public int lane;
    public float modelScale = 0.1f;
    int candidate = -1;
    uint version;
    CardInstance displayed;
    GameObject model;
    GameManager previous;
    bool blockedUntilRemoved;
    void Update()
    {
        if (previous != session.Game)
        {
            if (previous != null && candidate >= 0) blockedUntilRemoved = true;
            previous = session.Game;
        }
        var card = session.TableFeedback != null
            ? session.TableFeedback.DisplayedCard(PlayerSide.Me, lane) : session.Game.Board.me.lanes[lane];
        if (displayed == card) return;
        displayed = card;
        if (model != null) Destroy(model);
        var stats = GetComponent<CardSlotRisingEnergy>();
        if (card == null || card.data.hologramPrefab == null)
        {
            stats?.SetStatsHeight(null);
            if (card != null) model = ProductionCardLabel.Create(card, transform, lane);
            return;
        }
        model = MinionSummon.Spawn(card.data, transform, modelScale, stats, session.GetComponent<MinionSoundBank>());
    }
    void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Card") || !other.TryGetComponent<TrackingMarker>(out var card)) return;
        blockedUntilRemoved = false; candidate = card.TargetCardId; version = marker.MarkerVersion;
    }
    void OnTriggerStay(Collider other)
    {
        if (blockedUntilRemoved || !other.CompareTag("Card") || !other.TryGetComponent<TrackingMarker>(out var card)) return;
        if (candidate != card.TargetCardId) { candidate = card.TargetCardId; version = marker.MarkerVersion; return; }
        if (version == marker.MarkerVersion) return;
        version = marker.MarkerVersion;
        if (!marker.TryGetTargetCardResult(candidate, out var detection) || detection.isBack) return;
        if (session.TryPlacePhysicalCard(candidate, lane, detection.worldPosition)) blockedUntilRemoved = true;
    }
    void OnTriggerExit(Collider other)
    {
        if (!other.TryGetComponent<TrackingMarker>(out var card) || card.TargetCardId != candidate) return;
        candidate = -1; blockedUntilRemoved = false;
    }
}

