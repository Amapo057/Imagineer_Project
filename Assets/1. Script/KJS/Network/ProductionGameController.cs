using System.Collections.Generic;
using UnityEngine;

// Physical-card input and match readiness for the shared game session.
[DefaultExecutionOrder(-400)]
public sealed class ProductionGameController : MonoBehaviour
{
    public CardDatabase Database;
    public GameHUDController hud;
    public MarkerDetecter detector;
    public AnchorManager anchor;
    public ProductionSeating seating;
    [field: SerializeField] public DeckManager Deck { get; private set; }
    [SerializeField] private CardData developerWeaponTarget;
    [SerializeField, Range(1, GameRules.MaxCost)] private int developerStartingMana = 1;
    public bool waitForPeerScene;
    public bool useExistingSlotVisuals;
    public static ProductionGameController Current { get; private set; }
    public bool HardwareReady => (detector == null || detector.CameraReady) &&
        (anchor == null || (anchor.IsReady && !anchor.IsPresenting)) && (seating == null || seating.IsReady);
    public GameNetworkManager Network { get; private set; }
    public GameManager Game => VRGameSession.Game;
    internal int DeveloperStartingMana => developerStartingMana;
    internal ProductionTableFeedback TableFeedback { get; set; }
    public bool CombatPlaying => TableFeedback != null && TableFeedback.IsPlaying;
    public bool Ready { get; private set; }
    public bool CanAct => HardwareReady && Ready && (IsBotMatch || Network.DeveloperMode ||
        (Network.Connected && Network.PeerGameplayReady)) && !CombatPlaying && !Game.IsGameOver && Game.State.CurrentPlayer == PlayerSide.Me;
    public int Starts { get; private set; }
    public string BuildLabel => Application.version;
    public string LastAction { get; private set; } = "같은 APK를 실행하고 중앙 마커 0번으로 각자의 테이블을 맞추세요.";
    public string ReadinessHint => !IsBotMatch && !Network.Connected && !Network.DeveloperMode ? "시작 화면에서 상대를 연결해 주세요." :
        detector != null && !detector.CameraReady ? "카메라를 준비하고 있습니다. 카메라 권한을 확인해 주세요." :
        anchor != null && !anchor.IsReady ? "중앙 0번 마커를 계속 바라봐 테이블을 맞춰 주세요." :
        seating != null && !seating.IsReady ? "테이블 한쪽에 자리 잡아 주세요. 내 필드를 맞추고 있습니다." :
        !Ready ? "상대가 플레이 준비를 마치기를 기다리고 있습니다." : "";
    readonly HashSet<int> used = new HashSet<int>();
    private const int DeveloperTargetLane = 2;
    private BotOpponent botOpponent;
    internal bool IsBotMatch => botOpponent != null;
    ProductionWeaponState weapons = new ProductionWeaponState();
    public int PendingWeapons => Ready ? weapons.Pending(Game, PlayerSide.Me) : 0;
    public int EquippedWeaponCardId => Ready ? weapons.Source(Game, PlayerSide.Me) : -1;
    internal int OpponentWeaponCardId => Ready ? weapons.Source(Game, PlayerSide.Opponent) : -1;
    internal IEnumerable<int> BotWeaponSources => weapons.Sources(Game, PlayerSide.Opponent);
    public void ArmWeapon(PlayerSide side, CardData card) => weapons.Arm(Game, side, card);
    public bool TryStrikeWeapon(int lane, Vector3? contactPoint = null)
    {
        if (!CanAct) return false;
        int source = weapons.Source(Game, PlayerSide.Me), turn = Game.TurnNumber;
        if (!weapons.CanStrike(Game, PlayerSide.Me, source, lane, turn)) return false;
        var field = seating != null ? seating.field : null;
        Vector3? fieldPoint = contactPoint.HasValue && field != null
            ? field.InverseTransformPoint(contactPoint.Value) : null;
        if (!IsBotMatch && !Network.DeveloperMode && !Network.SendWeaponStrike(source, lane, turn, fieldPoint)) { LastAction = "무기 타격을 전송하지 못했습니다. 연결을 확인해 주세요."; return false; }
        var target = Game.Board.opponent.lanes[lane];
        if (!weapons.Strike(Game, PlayerSide.Me, source, lane, turn)) return false;
        LastAction = $"무기로 상대 {lane + 1}번 칸을 타격했습니다.";
        GetComponent<ProductionGameUI>()?.ShowFeedback(LastAction);
        TableFeedback?.WeaponImpact(PlayerSide.Opponent, lane, target, Database.GetCardById(source).attack, contactPoint);
        return true;
    }
    void ReceiveWeapon(int source, int lane, int turn, Vector3? fieldPoint)
    {
        if (!Ready || !Network.Connected || !weapons.CanStrike(Game, PlayerSide.Opponent, source, lane, turn)) return;
        var target = Game.Board.me.lanes[lane];
        if (!weapons.Strike(Game, PlayerSide.Opponent, source, lane, turn)) return;
        GetComponent<ProductionGameUI>()?.ShowFeedback($"상대 무기가 내 {lane + 1}번 칸을 타격했습니다!");
        var field = seating != null ? seating.field : null;
        Vector3? contactPoint = fieldPoint.HasValue && field != null ? field.TransformPoint(fieldPoint.Value) : null;
        TableFeedback?.WeaponImpact(PlayerSide.Me, lane, target, Database.GetCardById(source).attack, contactPoint);
    }
    bool initialized;
    public void Initialize()
    {
        if (initialized) return;
        initialized = true; Current = this;
        botOpponent = GetComponent<BotOpponent>();
        VRGameSession.RequireNetwork = true; VRGameSession.NetworkReady = false;
        MultiplayerManager.GetOrCreate(Database);
        Network = GameNetworkManager.Instance;
        if (IsBotMatch) Network.SuspendForBotMatch();
        if (waitForPeerScene) Network.EnableGameplayReadiness();
        Network.ConfigureMatch(Database);
        Network.OnGameStartReceived += OnStarted;
        Network.OnDisconnected += OnDisconnected;
        Network.OnRematchReceived += OnReset;
        Network.OnWeaponStrikeReceived += ReceiveWeapon;
        Network.OnDefeatedCardRemoved += ReceiveDefeatedCardRemoved;
        Network.OnPeerGameplayReadyChanged += OnPeerReadyChanged;
        if (Network.Connected && !waitForPeerScene) Network.RetryConnection();
    }
    void Awake()
    {
        Initialize();
        if (Deck == null && GetComponent<AutomaticPhysicalDraw>() == null) gameObject.AddComponent<AutomaticPhysicalDraw>();
    }
    void Start()
    {
        if (IsBotMatch) StartBotMatch();
        else if (Network.DeveloperMode)
        {
            VRGameSession.ApplyNetworkFirstPlayer(PlayerSide.Me, Deck != null, DeveloperStartingMana);
            OnStarted(PlayerSide.Me);
        }
        if (!useExistingSlotVisuals) return;
        var feedback = GetComponent<ProductionTableFeedback>() ?? gameObject.AddComponent<ProductionTableFeedback>();
        feedback.Build(this, null);
    }
    void Update()
    {
        if (waitForPeerScene && !IsBotMatch && !Network.DeveloperMode) Network.SetGameplayReady(HardwareReady);
    }
    void OnStarted(PlayerSide first)
    {
        Ready = true;
        VRGameSession.NetworkReady = true;
        used.Clear();
        weapons = new ProductionWeaponState();
        Starts++;
        LastAction = IsBotMatch ? "봇 대전. 실물 카드를 내 필드에 놓으세요." : "연결 완료. 실물 카드를 내 필드에 놓으세요.";
        if (Network.DeveloperMode) RestoreDeveloperTarget();
    }

    private void RestoreDeveloperTarget()
    {
        if (developerWeaponTarget != null && !Game.IsGameOver)
            Game.Board.opponent.lanes[DeveloperTargetLane] ??= new CardInstance(developerWeaponTarget, PlayerSide.Opponent);
    }

    internal void PassDeveloperOpponentTurn()
    {
        var lanes = Game.Board.opponent.lanes;
        var target = lanes[DeveloperTargetLane];
        bool isPracticeTarget = target != null && target.data == developerWeaponTarget;
        // The dummy can take damage, but does not participate in the auto-pass combat.
        if (isPracticeTarget) lanes[DeveloperTargetLane] = null;
        Game.EndTurn();
        if (isPracticeTarget) lanes[DeveloperTargetLane] = target;
        RestoreDeveloperTarget();
    }
    void OnDisconnected() { Ready = false; VRGameSession.NetworkReady = false; LastAction = "연결이 끊겼습니다. 재연결 뒤 새 판으로 시작합니다."; }
    void OnPeerReadyChanged(bool ready) { if (!ready) OnReset(); }
    void OnReset() { Ready = false; VRGameSession.NetworkReady = false; used.Clear(); weapons = new ProductionWeaponState(); }
    internal void PrepareToLeave()
    {
        enabled = false;
        OnReset();
        Network.LeaveStartSceneRound();
    }
    public void EndTurn() { if (CanAct) MultiplayerManager.Current.EndTurn(); }
    public void UseCoin() { if (CanAct) MultiplayerManager.Current.UseCoin(); }
    public void ConfirmDraw() { if (HardwareReady && Ready && VRGameSession.NetworkPlayAllowed && !CombatPlaying) MultiplayerManager.Current.ConfirmDraw(); }
    public void Rematch()
    {
        if (!Ready || !VRGameSession.NetworkPlayAllowed || CombatPlaying) return;
        if (IsBotMatch) { StartBotMatch(); return; }
        MultiplayerManager.Current.Rematch();
        if (Network.DeveloperMode) OnStarted(PlayerSide.Me);
        else OnReset();
    }

    private void StartBotMatch()
    {
        VRGameSession.StartBotMatch(Deck != null, botOpponent.CreateDeck());
        OnStarted(PlayerSide.Me);
    }
    public bool TryPlacePhysicalCard(int id, int lane, Vector3? cardPosition = null)
    {
        if (!CanAct) { LastAction = ReadinessHint.Length > 0 ? ReadinessHint : Game.IsGameOver ? "게임이 끝났습니다. 재대결을 선택해 주세요." : "상대 턴입니다. 내 턴에 카드를 놓아 주세요."; return false; }
        var data = Database.GetCardById(id);
        if (data == null || lane < 0 || lane >= GameRules.LaneCount) return false;
        if (data.cardType == CardType.Spell)
        {
            bool cast = MultiplayerManager.Current.TryUseSpell(id, lane, cardPosition);
            LastAction = cast ? data.cardName + " 사용" : "이미 사용한 마법이거나 코스트가 부족합니다.";
            return cast;
        }
        var board = Game.Board.me;
        if (used.Contains(id)) { LastAction = data.cardName + ": 이번 판에 이미 사용한 카드입니다."; return false; }
        if (board.lanes[lane] != null) { LastAction = (lane + 1) + "번 칸에 기물이 있습니다. 빈 칸에 놓아 주세요."; return false; }
        if (board.currentCost < data.cost) { LastAction = $"코스트가 {data.cost - board.currentCost} 부족합니다. 필요 {data.cost} / 남음 {board.currentCost}"; return false; }
        var card = new CardInstance(data, PlayerSide.Me);
        if (!IsBotMatch && !Network.DeveloperMode && !Network.SendCardPlayed(id, lane)) { LastAction = "카드 배치를 전송하지 못했습니다. 연결을 확인해 주세요."; return false; }
        if (!board.TryPlaceOnLane(card, lane)) return false;
        board.currentCost -= data.cost;
        used.Add(id);
        VRGameSession.ConsumePhysicalCard(PlayerSide.Me);
        Deck?.RecordPlayedCard(id);
        ApplyUnitEffects(PlayerSide.Me, lane, card);
        LastAction = data.cardName + " 배치";
        MultiplayerManager.Current.LogAction($"내 {data.cardName} · {lane + 1}번 칸 배치");
        return true;
    }

    internal void ApplyFrontDamage(PlayerSide attacker, int lane, int damage)
    {
        var defender = attacker == PlayerSide.Me ? PlayerSide.Opponent : PlayerSide.Me;
        var target = Game.Board.GetBoard(defender).lanes[lane];
        if (target?.IsAlive != true || damage <= 0) return;
        int previousHealth = target.currentHealth;
        Game.ApplyFrontDamage(attacker, lane, damage);
        if (target.currentHealth < previousHealth) TableFeedback?.FrontDamageImpact(defender, lane, target);
    }

    internal void ApplyUnitEffects(PlayerSide side, int lane, CardInstance card)
    {
        if (card.data.HasKeyword(CardKeyword.Draw)) Game.DrawCards(side, 1);
        if (card.data.HasKeyword(CardKeyword.Heal)) Game.ApplyHealToLeftAlly(side, lane, card.currentAttack);
        if (card.data.HasKeyword(CardKeyword.FrontDamage)) ApplyFrontDamage(side, lane, card.currentAttack);
        ArmWeapon(side, card.data);
    }

    internal bool TryStrikeBotWeapon(int lane)
    {
        int source = weapons.Source(Game, PlayerSide.Opponent);
        var target = Game.Board.me.lanes[lane];
        if (!weapons.Strike(Game, PlayerSide.Opponent, source, lane, Game.TurnNumber)) return false;
        TableFeedback?.WeaponImpact(PlayerSide.Me, lane, target, Database.GetCardById(source).attack);
        return true;
    }

    internal bool NotifyDefeatedCardRemoved(int lane, int cardId)
    {
        if (TableFeedback?.AwaitsCardRemoval(PlayerSide.Me, lane, cardId) != true) return false;
        if (!IsBotMatch && !Network.DeveloperMode && !Network.SendDefeatedCardRemoved(cardId, lane)) return false;
        TableFeedback.CardRemoved(PlayerSide.Me, lane, cardId);
        return true;
    }

    private void ReceiveDefeatedCardRemoved(int cardId, int lane) =>
        TableFeedback?.CardRemoved(PlayerSide.Opponent, lane, cardId);

    void OnDestroy()
    {
        if (!initialized) return;
        if (Current == this) Current = null;
        if (waitForPeerScene) Network.SetGameplayReady(false);
        Network.OnGameStartReceived -= OnStarted; Network.OnDisconnected -= OnDisconnected; Network.OnRematchReceived -= OnReset;
        Network.OnWeaponStrikeReceived -= ReceiveWeapon;
        Network.OnDefeatedCardRemoved -= ReceiveDefeatedCardRemoved;
        Network.OnPeerGameplayReadyChanged -= OnPeerReadyChanged;
        VRGameSession.RequireNetwork = false; VRGameSession.NetworkReady = false;
    }
}



