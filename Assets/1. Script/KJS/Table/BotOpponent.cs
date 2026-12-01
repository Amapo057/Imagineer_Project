using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

[RequireComponent(typeof(ProductionGameController))]
public sealed class BotOpponent : MonoBehaviour
{
    [SerializeField] private CardData[] deck;
    [SerializeField, Min(0.1f)] private float actionDelay = 0.65f;
    private ProductionGameController session;
    private float nextAction, requestDeadline;
    private BotModelConnection model;
    private BotSpeech speech;
    private GameManager requestedGame;
    private int requestedTurn;
    private BotMovePlanner.Plan[] offered;
    private Task<string> request;
    private bool? connected;
    internal event System.Action<string> LineSpoken;

    private void Awake() => session = GetComponent<ProductionGameController>();

    private void OnEnable()
    {
        model = new BotModelConnection();
        speech = new BotSpeech(model, line => LineSpoken?.Invoke(line));
    }

    private void OnDisable()
    {
        speech.Dispose();
        model.Dispose();
        request = null;
        nextAction = 0f;
        connected = null;
    }

    internal CardData[] CreateDeck()
    {
        var cards = (CardData[])deck.Clone();
        for (int i = cards.Length - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
        return cards;
    }

    private void Update()
    {
        var game = session.Game;
        bool ready = session.isActiveAndEnabled && session.Ready && session.HardwareReady;
        if (!session.isActiveAndEnabled) return;
        model.Tick();
        speech.Tick(game, ready, session.CombatPlaying);
        if (!ready || session.CombatPlaying || game.IsGameOver || game.State.CurrentPlayer != PlayerSide.Opponent)
        {
            nextAction = 0f;
            if (!ready || game.IsGameOver || game.State.CurrentPlayer != PlayerSide.Opponent) request = null;
            return;
        }

        float now = Time.realtimeSinceStartup;
        if (nextAction == 0f) nextAction = now + actionDelay;
        if (now < nextAction) return;

        var legal = BotMovePlanner.Legal(game, session.OpponentWeaponCardId > 0);
        if (request != null)
        {
            if (requestedGame != game || requestedTurn != game.TurnNumber) request = null;
            else if (!request.IsCompleted && now < requestDeadline) return;
            else
            {
                string reply = request.Status == TaskStatus.RanToCompletion ? request.Result : null;
                request = null;
                int index = reply?.Length == 1 ? reply[0] - 'A' : -1;
                if (index >= 0 && index < offered.Length)
                {
                    SetConnected(true);
                    var move = offered[index].First;
                    if (legal.Any(candidate => candidate.Card == move.Card && candidate.Lane == move.Lane) &&
                        Play(game, move, $"E4B {reply}"))
                    {
                        nextAction = now + actionDelay;
                        return;
                    }
                }
                else
                {
                    model.Retry();
                    SetConnected(false);
                }
                PlayRandom(game, legal);
                nextAction = now + actionDelay;
                return;
            }
        }

        if (legal.Count == 1) Play(game, legal[0], "유일한 행동");
        else if (!model.Available) PlayRandom(game, legal);
        else
        {
            var weapons = session.BotWeaponSources.Select(session.Database.GetCardById).Where(card => card != null).ToArray();
            offered = BotMovePlanner.ChooseCandidates(game, legal.ToArray(), weapons);
            if (offered.Length == 1) Play(game, offered[0].First, "게임 로직");
            else
            {
                requestedTurn = game.TurnNumber;
                requestedGame = game;
                requestDeadline = now + 1.5f;
                request = model.Ask("move", BotMovePlanner.Prompt(game, offered), 1500);
                return;
            }
        }
        nextAction = now + actionDelay;
    }

    private void SetConnected(bool online)
    {
        if (connected == online) return;
        connected = online;
        Debug.Log(online ? "[BotModel] E4B 응답 확인" : "[BotModel] 랜덤 플레이 · 모델 재연결 중");
    }

    private void PlayRandom(GameManager game, System.Collections.Generic.List<BotMovePlanner.Move> legal)
    {
        const string source = "랜덤 대체";
        var strikes = legal.Where(move => move.Weapon).ToArray();
        if (strikes.Length != 0 && Play(game, strikes[Random.Range(0, strikes.Length)], source)) return;
        var groups = legal.Where(move => move.Card != null).GroupBy(move => move.Card).ToArray();
        if (groups.Length != 0)
        {
            var moves = groups[Random.Range(0, groups.Length)].ToArray();
            if (Play(game, moves[Random.Range(0, moves.Length)], source)) return;
        }
        Play(game, legal[0], source);
    }

    private bool Play(GameManager game, BotMovePlanner.Move move, string source)
    {
        string field = BotMovePlanner.FieldState(game);
        if (!ApplyMove(game, move)) return false;
        model.Report("move_applied", $"{field}\n행동: {BotMovePlanner.Label(move)} ({source})");
        return true;
    }

    private bool ApplyMove(GameManager game, BotMovePlanner.Move move)
    {
        if (move.End)
        {
            session.TableFeedback?.BindGame();
            game.EndTurn();
            return true;
        }
        if (move.Weapon) return session.TryStrikeBotWeapon(move.Lane);
        var board = game.Board.opponent;
        var card = move.Card;
        if (card.cardType == CardType.Spell)
        {
            int lane = move.Lane >= 0 ? move.Lane : Random.Range(0, GameRules.LaneCount);
            return session.TableFeedback != null
                ? session.TableFeedback.CastSpell(card, PlayerSide.Opponent, lane, null)
                : game.TryCastSpell(card, PlayerSide.Opponent, lane);
        }
        var unit = new CardInstance(card, PlayerSide.Opponent);
        if (!board.TryPlaceOnLane(unit, move.Lane)) return false;
        board.hand.Remove(card);
        board.currentCost -= card.cost;
        session.ApplyUnitEffects(PlayerSide.Opponent, move.Lane, unit);
        MultiplayerManager.Current?.LogAction($"상대 {card.cardName} · {move.Lane + 1}번 칸 배치");
        return true;
    }
}
