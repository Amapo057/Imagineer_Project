using UnityEngine;

// Remote field is rendered from the synchronized board, in this headset's local table space.
public sealed class ProductionOpponentView : MonoBehaviour
{
    public int lane;
    public float modelScale = 0.1f;
    CardInstance displayed;
    GameObject model;
    internal GameObject ShownModel => model;
    internal bool IsModelCollider(Collider contact) => model != null && contact.transform.IsChildOf(model.transform) &&
        VRGameSession.Game.Board.opponent.lanes[lane]?.IsAlive == true;
    void Update()
    {
        var session = ProductionGameController.Current;
        var feedback = session?.TableFeedback;
        var card = feedback != null
            ? feedback.DisplayedCard(PlayerSide.Opponent, lane) : VRGameSession.Game.Board.opponent.lanes[lane];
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
        model = MinionSummon.Spawn(card.data, transform, modelScale, stats, session?.GetComponent<MinionSoundBank>());
    }
}
