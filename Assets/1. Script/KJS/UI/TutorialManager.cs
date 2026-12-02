using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class TutorialManager : MonoBehaviour
{
    [SerializeField] private CanvasGroup markerPanel;
    [SerializeField] private CanvasGroup tutorialPanel;
    [SerializeField] private TMP_Text label;
    [SerializeField] private TMP_Text healthLabel;
    [SerializeField] private ProductionGameController session;
    [SerializeField] private DetailModeManager cardDetails;
    [SerializeField] private Transform previewPoint;
    [SerializeField] private RectTransform arrowTemplate;
    [SerializeField] private Transform deckPoint;
    [SerializeField] private Transform[] fieldPoints;
    [SerializeField] private Transform turnButtonPoint;
    [SerializeField, Min(0.01f)] private float fadeDuration = 0.3f;
    [SerializeField] private bool shortTutorial;

    private const float TipDuration = 3f;
    private const float OpeningDrawDuration = 6f;
    private const float OpponentTipDuration = 5f;
    private const float TurnDrawArrowDuration = 7f;
    private const string DeckHint = "카드 덱의 위치를 조정해주세요";
    private const string InspectHint = "카드를 얼굴에 가까이하면 카드의 능력을 볼 수 있습니다";
    private const string DrawHint = "카드를 6장 뽑으세요\n카드는 한장씩 뽑아주세요";
    private const string PlaceHint = "오른쪽 아래 코스트를 확인 후 카드를 필드에 배치해 주세요\n카드를 냈거나, 낼 카드가 없다면 턴 종료 버튼을 눌러주세요";
    private const string WeaponHint = "주황색 카드는 무기를 착용합니다\n주먹을 쥐면 무기가 착용되고 상대 하수인을 때려 공격할 수 있습니다";
    private const string SpellHint = "마법카드는 하수인을 소환하지 않고, 특수 능력이 작동합니다";
    private const string TurnDrawHint = "매 턴 시작시 카드를 한 장 뽑습니다";
    private const string ShortPlaceHint = "원하는 카드를 필드에 배치해주세요";
    private const string ShortEndTurnHint = "턴 종료 버튼을 눌러주세요";

    private enum Intro { Deck, Inspect, Draw, Play }
    private enum OpponentTip { Health, Log, Done }
    private Intro intro;
    private float introTime;
    private OpponentTip opponentTip;
    private float opponentTipTime;
    private float spellTime;
    private GameNetworkManager network;
    private GameManager match;
    private DeckManager deck;
    private Transform viewer;
    private TutorialArrow deckArrow;
    private TutorialArrow[] fieldArrows;
    private TutorialArrow turnArrow;
    private RectTransform preview;
    private int previewCardId;
    private bool panelAligned;
    private bool endedFirstTurn;
    private bool weaponUsed;
    private bool spellSeen;
    private float turnDrawUntil;
    private int confirmedAtTurnStart;
    private int effectDrawStart;
    private int effectDrawTarget;
    private bool returningToStart;
    private string resultHint = "";

    private void Awake()
    {
        if (tutorialPanel == null) return;
        tutorialPanel.alpha = 0f;
        viewer = session.seating.head.transform;
        deck = session.Deck;
        if (deckPoint != null) deckArrow = new TutorialArrow(arrowTemplate, transform, deckPoint, 0f);
        if (!shortTutorial)
        {
            preview = cardDetails.CreateTutorialCard(previewPoint);
            preview.gameObject.SetActive(false);
        }
        turnArrow = new TutorialArrow(arrowTemplate, transform, turnButtonPoint, 0.05f, red: true);
        fieldArrows = new TutorialArrow[fieldPoints.Length];
        for (int i = 0; i < fieldPoints.Length; i++)
            fieldArrows[i] = new TutorialArrow(arrowTemplate, transform, fieldPoints[i], 0.05f);
    }

    private void Start()
    {
        network = session.Network;
        network.OnLoadStartSceneReceived += LoadStartScene;
        if (network.StartSceneReturnPending) LoadStartScene();
        if (!shortTutorial && deck != null) deck.CardDrawn += OnCardDrawn;
        VRGameSession.PhysicalDrawsAllocated += OnDrawsAllocated;
    }

    private void Update() => Tick(Time.unscaledDeltaTime);

    private void Tick(float delta)
    {
        if (returningToStart || tutorialPanel == null) return;
        var game = session.Game;
        Bind(game);
        if (healthLabel != null)
        {
            int health = session.TableFeedback?.DisplayedHeroHealth(PlayerSide.Me) ?? game.Board.me.HeroHealth;
            healthLabel.SetText("체력: {0}", health);
        }

        float fadeStep = delta / fadeDuration;
        if (!session.anchor.IsReady) return;
        markerPanel.alpha = Mathf.MoveTowards(markerPanel.alpha, 0f, fadeStep);
        if (markerPanel.alpha > 0f) return;
        if (markerPanel.gameObject.activeSelf) markerPanel.gameObject.SetActive(false);
        if (!session.seating.IsReady || session.anchor.IsPresenting) return;
        if (!panelAligned)
        {
            panelAligned = true;
            if (session.seating.PositiveSide) tutorialPanel.transform.Rotate(0f, 180f, 0f, Space.Self);
        }

        int confirmed = VRGameSession.ConfirmedPhysicalDraws(PlayerSide.Me);
        bool myTurn = !game.IsGameOver && game.State.CurrentPlayer == PlayerSide.Me;
        bool turnDraw = myTurn && Time.unscaledTime < turnDrawUntil && confirmed == confirmedAtTurnStart;
        int effectDrawRemaining = myTurn ? Mathf.Max(0, effectDrawTarget - Mathf.Max(confirmed, effectDrawStart)) : 0;
        bool showingOpponentTip = (shortTutorial || effectDrawRemaining == 0) && ShowOpponentTurnHint(game, delta, fadeStep);
        if (shortTutorial)
        {
            deckArrow?.Tick(effectDrawRemaining > 0, viewer, fadeStep);
            TickShortTutorial(game, fadeStep, showingOpponentTip);
            return;
        }

        if (intro == Intro.Deck && deck.HasVisibleCardInSlot(session.Database)) intro = Intro.Inspect;
        if (intro == Intro.Play && game.Board.me.ownTurnCount >= 2 && !spellSeen)
            foreach (int id in deck.HeldCards) OnCardDrawn(id);

        bool firstPlayTurn = !showingOpponentTip && !game.IsGameOver && intro == Intro.Play && session.CanAct && !endedFirstTurn;
        bool placing = firstPlayTurn && !deck.HasPlayedCard;
        string hint = GetHint(game, placing, turnDraw, effectDrawRemaining);

        UpdatePreview(hint == PlaceHint);
        bool wasFullyVisible = !showingOpponentTip && label.text == hint && tutorialPanel.alpha == 1f;
        if (!showingOpponentTip) FadeTo(hint, fadeStep);
        if (wasFullyVisible)
        {
            if ((intro == Intro.Inspect && hint == InspectHint) || (intro == Intro.Draw && hint == DrawHint))
            {
                introTime += delta;
                if (introTime >= (intro == Intro.Draw ? OpeningDrawDuration : TipDuration))
                {
                    intro = intro == Intro.Inspect ? Intro.Draw : Intro.Play;
                    introTime = 0f;
                }
            }
            if (hint == SpellHint) spellTime += delta;
        }

        // Keep the recommendation and field arrows visible for their fade-out.
        preview.gameObject.SetActive(tutorialPanel.alpha > 0f && label.text == PlaceHint);
        deckArrow?.Tick(!game.IsGameOver && (intro == Intro.Deck || turnDraw || effectDrawRemaining > 0), viewer, fadeStep);
        foreach (var arrow in fieldArrows) arrow.Tick(placing, viewer, fadeStep);
        turnArrow.Tick(firstPlayTurn, viewer, fadeStep);
    }

    private void TickShortTutorial(GameManager game, float fadeStep, bool showingOpponentTip)
    {
        bool firstPlayTurn = !showingOpponentTip && session.CanAct && !endedFirstTurn;
        bool playedCard = deck.HasPlayedCard;
        string hint = firstPlayTurn ? (playedCard ? ShortEndTurnHint : ShortPlaceHint) : "";
        if (game.IsGameOver && !session.CombatPlaying) hint = resultHint;
        if (!showingOpponentTip) FadeTo(hint, fadeStep);
        foreach (var arrow in fieldArrows) arrow.Tick(firstPlayTurn && !playedCard, viewer, fadeStep);
        turnArrow.Tick(firstPlayTurn && playedCard, viewer, fadeStep);
    }

    private bool ShowOpponentTurnHint(GameManager game, float delta, float fadeStep)
    {
        if (opponentTip == OpponentTip.Done || !session.Ready || game.IsGameOver ||
            game.Board.opponent.ownTurnCount == 0 || (!shortTutorial && intro != Intro.Play))
            return false;

        bool reverse = session.seating.PositiveSide;
        string hint = opponentTip == OpponentTip.Health
            ? (reverse ? "왼쪽의 수정은 체력입니다" : "오른쪽의 수정은 체력입니다")
            : (reverse ? "행동시 오른쪽에 기록이 표시됩니다. 로그버튼을 눌러 전체 기록을 볼 수 있습니다"
                       : "행동시 왼쪽에 기록이 표시됩니다. 로그버튼을 눌러 전체 기록을 볼 수 있습니다");
        bool wasFullyVisible = label.text == hint && tutorialPanel.alpha == 1f;
        FadeTo(hint, fadeStep);
        if (wasFullyVisible)
        {
            opponentTipTime += delta;
            if (opponentTipTime >= OpponentTipDuration)
            {
                opponentTip = opponentTip == OpponentTip.Health ? OpponentTip.Log : OpponentTip.Done;
                opponentTipTime = 0f;
            }
        }
        return true;
    }

    private string GetHint(GameManager game, bool placing, bool turnDraw, int effectDrawRemaining)
    {
        if (game.IsGameOver) return session.CombatPlaying ? "" : resultHint;
        if (effectDrawRemaining > 0) return $"카드를 {effectDrawRemaining}장 뽑아주세요";
        if (intro == Intro.Deck) return DeckHint;
        if (intro == Intro.Inspect) return InspectHint;
        if (intro == Intro.Draw) return DrawHint;
        if (!weaponUsed && session.PendingWeapons > 0) return WeaponHint;
        if (placing) return PlaceHint;
        if (turnDraw && game.Board.me.ownTurnCount == 2) return TurnDrawHint;
        if (spellSeen && spellTime < TipDuration) return SpellHint;
        return "";
    }

    private void UpdatePreview(bool needed)
    {
        if (!needed) return;
        var recommend = session.Database.GetCardById(1);
        foreach (int id in deck.HeldCards)
        {
            var card = session.Database.GetCardById(id);
            if (card == null || card.cardType != CardType.Unit || card.cost != 1) continue;
            recommend = card;
            break;
        }
        if (recommend == null || recommend.cardId == previewCardId) return;
        previewCardId = recommend.cardId;
        cardDetails.PopulateCardFace(preview, recommend);
    }

    private void FadeTo(string hint, float fadeStep)
    {
        if (tutorialPanel.alpha == 0f && label.text != hint) label.text = hint;
        float goal = label.text == hint && hint.Length > 0 ? 1f : 0f;
        tutorialPanel.alpha = Mathf.MoveTowards(tutorialPanel.alpha, goal, fadeStep);
    }

    private void Bind(GameManager game)
    {
        if (match == game) return;
        Unbind();
        match = game;
        resultHint = "";
        opponentTip = OpponentTip.Health;
        opponentTipTime = 0f;
        endedFirstTurn = game.Board.me.ownTurnCount >= 2;
        weaponUsed = spellSeen = false;
        turnDrawUntil = 0f;
        effectDrawStart = effectDrawTarget = 0;
        spellTime = 0f;
        match.OnGameOver += CaptureResult;
        match.OnWeaponEquipped += OnWeaponUsed;
        match.State.OnPhaseEnter += OnPhase;
        OnPhase(TurnPhase.TurnStart);
    }

    private void OnPhase(TurnPhase phase)
    {
        if (match.State.CurrentPlayer != PlayerSide.Me) return;
        if (phase == TurnPhase.EndTurn)
        {
            endedFirstTurn = true;
            turnDrawUntil = 0f;
            effectDrawStart = effectDrawTarget = 0;
        }
        if (shortTutorial || phase != TurnPhase.TurnStart || match.Board.me.ownTurnCount < 2) return;
        confirmedAtTurnStart = VRGameSession.ConfirmedPhysicalDraws(PlayerSide.Me);
        if (VRGameSession.PendingPhysicalDraws(PlayerSide.Me) > 0)
            turnDrawUntil = Time.unscaledTime + TurnDrawArrowDuration;
    }

    private void OnDrawsAllocated(GameManager game, PlayerSide side, int count)
    {
        if (game != match || side != PlayerSide.Me || game.State.CurrentPhase != TurnPhase.Main) return;
        int confirmed = VRGameSession.ConfirmedPhysicalDraws(side);
        int turnDraw = Time.unscaledTime < turnDrawUntil && confirmed == confirmedAtTurnStart ? 1 : 0;
        if (effectDrawTarget <= confirmed) effectDrawStart = confirmed + turnDraw;
        effectDrawTarget = Mathf.Max(effectDrawTarget, confirmed + turnDraw) + count;
    }

    private void OnCardDrawn(int id)
    {
        if (match != null && match.Board.me.ownTurnCount >= 2 &&
            session.Database.GetCardById(id)?.cardType == CardType.Spell) spellSeen = true;
    }

    private void OnWeaponUsed(PlayerSide side, int damage)
    {
        if (side == PlayerSide.Me) weaponUsed = true;
    }

    private void CaptureResult(PlayerSide? winner)
    {
        resultHint = winner switch
        {
            PlayerSide.Me => "승리했습니다",
            PlayerSide.Opponent => "패배했습니다",
            _ => "무승부입니다"
        };
    }

    public void ReturnToStart()
    {
        if (returningToStart) return;
        if (network.Connected) network.SendLoadStartScene();
        LoadStartScene();
    }

    private void LoadStartScene()
    {
        if (returningToStart) return;
        returningToStart = true;
        session.PrepareToLeave();
        VRGameSession.ResetGame();
        SceneManager.LoadScene(0);
    }

    private void Unbind()
    {
        if (match == null) return;
        match.OnGameOver -= CaptureResult;
        match.OnWeaponEquipped -= OnWeaponUsed;
        match.State.OnPhaseEnter -= OnPhase;
    }

    private void OnDestroy()
    {
        VRGameSession.PhysicalDrawsAllocated -= OnDrawsAllocated;
        if (network != null) network.OnLoadStartSceneReceived -= LoadStartScene;
        if (!shortTutorial && deck != null) deck.CardDrawn -= OnCardDrawn;
        Unbind();
    }
}
