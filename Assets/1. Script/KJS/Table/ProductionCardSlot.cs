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
    BoxCollider slotCollider;
    int placedCardId;
    uint removalFrame;
    Vector3 placedPosition;
    bool removalSeen;
    float missingSince = -1f, lastRemovalFrameAt;
    GameManager previous;
    bool blockedUntilRemoved;
    internal GameObject ShownModel => model;

    void Awake() => slotCollider = GetComponent<BoxCollider>();

    void Update()
    {
        if (previous != session.Game)
        {
            if (previous != null && candidate >= 0) blockedUntilRemoved = true;
            previous = session.Game;
            placedCardId = 0;
        }
        if (placedCardId != 0 && CardHasLeftSlot() && session.NotifyDefeatedCardRemoved(lane, placedCardId))
            placedCardId = 0;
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
    private bool CardHasLeftSlot()
    {
        if (slotCollider == null || removalFrame == marker.FrameVersion) return removalSeen;
        removalFrame = marker.FrameVersion;
        var bounds = new Bounds(slotCollider.center, slotCollider.size);
        bounds.Expand(0.04f);
        foreach (var observation in marker.FrameMarkers)
        {
            if (observation.cardId != placedCardId) continue;
            missingSince = -1f;
            removalSeen = !bounds.Contains(slotCollider.transform.InverseTransformPoint(observation.worldPosition));
            if (!removalSeen) placedPosition = observation.worldPosition;
            return removalSeen;
        }
        if (removalSeen) return true;
        if (!marker.IsInLatestFrame(placedPosition))
        {
            missingSince = -1f;
            return false;
        }
        float now = Time.unscaledTime;
        if (missingSince < 0f || now - lastRemovalFrameAt > 0.5f) missingSince = now;
        lastRemovalFrameAt = now;
        // A deactivated tracking collider by itself does not prove the card was removed.
        removalSeen = now - missingSince >= 3f;
        return removalSeen;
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
        if (session.TryPlacePhysicalCard(candidate, lane, detection.worldPosition))
        {
            blockedUntilRemoved = true;
            if (session.Game.Board.me.lanes[lane]?.data.cardId != candidate) return;
            previous = session.Game;
            placedCardId = candidate;
            placedPosition = detection.worldPosition;
            removalFrame = marker.FrameVersion;
            missingSince = -1f;
            removalSeen = false;
        }
    }
    void OnTriggerExit(Collider other)
    {
        if (!other.TryGetComponent<TrackingMarker>(out var card)) return;
        if (card.TargetCardId != candidate) return;
        candidate = -1; blockedUntilRemoved = false;
    }
}

