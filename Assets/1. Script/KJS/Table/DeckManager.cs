using System.Collections.Generic;
using UnityEngine;

public sealed class DeckManager : MonoBehaviour
{
    [SerializeField] private BoxCollider deckSlot;
    [SerializeField] private MarkerWorldPos marker;

    // 한 플레이어의 덱에는 같은 카드가 한 장만 있다. 앞뒷면은 동일한 cardId를 사용한다.
    private readonly HashSet<int> registeredCards = new();
    private readonly HashSet<int> drawnCards = new();
    private readonly List<int> pendingCards = new();
    private readonly List<int> heldCards = new();
    private GameManager match;
    private uint frameVersion;
    private int topCard;
    private int previousObservation;

    public int RegisteredCount
    {
        get { BindMatch(VRGameSession.Game); return registeredCards.Count; }
    }
    public int RemainingCount => VRGameSession.RemainingPhysicalDeck(PlayerSide.Me);
    internal IReadOnlyList<int> HeldCards => heldCards;
    internal bool HasPlayedCard { get; private set; }
    internal event System.Action<int> CardDrawn;

    internal bool HasVisibleCardInSlot(CardDatabase database) => FindTopCard(database) != 0;

    private int FindTopCard(CardDatabase database)
    {
        if (deckSlot == null || marker == null || database == null) return 0;
        var bounds = new Bounds(deckSlot.center, deckSlot.size);
        int best = 0;
        float highest = float.NegativeInfinity;
        foreach (var card in marker.FrameMarkers)
        {
            if (card.cardId <= 0) continue;
            var point = deckSlot.transform.InverseTransformPoint(card.worldPosition);
            if (point.y <= highest || !bounds.Contains(point) || database.GetCardById(card.cardId) == null) continue;
            best = card.cardId;
            highest = point.y;
        }
        return best;
    }

    void Update()
    {
        var flow = ProductionGameController.Current;
        if (flow == null || !flow.Ready || !flow.HardwareReady || flow.Game.IsGameOver ||
            !VRGameSession.NetworkPlayAllowed || deckSlot == null || marker == null) return;
        BindMatch(flow.Game);
        ConfirmPendingCards();
        if (frameVersion == marker.FrameVersion) return;
        frameVersion = marker.FrameVersion;

        ObserveTopCard(FindTopCard(flow.Database));
    }

    private void ObserveTopCard(int cardId)
    {
        int previous = previousObservation;
        previousObservation = cardId;
        // Keep the last known top card through occlusion and require two observations of its replacement.
        if (cardId == 0 || cardId == topCard || cardId != previous ||
            drawnCards.Contains(cardId) || pendingCards.Contains(cardId)) return;

        int removed = topCard;
        topCard = cardId;
        registeredCards.Add(cardId);
        if (removed == 0 || drawnCards.Contains(removed) ||
            pendingCards.Count >= VRGameSession.PendingPhysicalDraws(PlayerSide.Me)) return;

        pendingCards.Add(removed);
        ConfirmPendingCards();
    }

    public void RecordPlayedCard(int cardId)
    {
        BindMatch(VRGameSession.Game);
        RecordDrawnCard(cardId);
        heldCards.Remove(cardId);
        HasPlayedCard = true;
    }

    void RecordDrawnCard(int cardId)
    {
        registeredCards.Add(cardId);
        pendingCards.Remove(cardId);
        if (!drawnCards.Add(cardId)) return;
        // A missing marker may mean the deck moved or is covered. Count only identified cards.
        VRGameSession.SetPhysicalDeckRemaining(PlayerSide.Me, GameRules.DeckSize - drawnCards.Count);
    }

    void ConfirmPendingCards()
    {
        while (pendingCards.Count > 0)
        {
            if (MultiplayerManager.Current == null || !MultiplayerManager.Current.TryConfirmDraw()) return;
            int cardId = pendingCards[0];
            RecordDrawnCard(cardId);
            heldCards.Add(cardId);
            CardDrawn?.Invoke(cardId);
        }
    }

    void BindMatch(GameManager game)
    {
        if (match == game) return;
        match = game;
        registeredCards.Clear();
        drawnCards.Clear();
        pendingCards.Clear();
        heldCards.Clear();
        topCard = previousObservation = 0;
        HasPlayedCard = false;
        frameVersion = marker != null ? marker.FrameVersion : 0;
    }
}
