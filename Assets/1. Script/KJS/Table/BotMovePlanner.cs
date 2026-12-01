using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

internal static class BotMovePlanner
{
    internal readonly struct Move
    {
        internal readonly CardData Card;
        internal readonly int Lane;
        internal bool End => Card == null && Lane < 0;
        internal bool Weapon => Card == null && Lane >= 0;
        internal Move(CardData card, int lane) { Card = card; Lane = lane; }
    }

    internal sealed class Plan
    {
        internal Move First;
        internal Move[] Moves;
        internal int Result, MyHp, EnemyHp, MyUnits, EnemyUnits, SafeHp, Score;
        internal bool Wins => Result == 2;
    }

    internal static List<Move> Legal(GameManager game, bool weapon) =>
        Legal(game.Board.opponent, game.Board.me, weapon, game.Rules.globalClear);

    private static List<Move> Legal(PlayerBoardState mine, PlayerBoardState enemy, bool weapon, bool globalClear)
    {
        var moves = new List<Move> { new(null, -1) };
        foreach (var card in mine.hand)
        {
            if (card == null || card.cost > mine.currentCost) continue;
            if (card.cardType == CardType.Spell && (!card.HasKeyword(CardKeyword.Remove) || globalClear))
            {
                moves.Add(new Move(card, -1));
                continue;
            }
            for (int i = 0; i < mine.lanes.Length; i++)
                if (card.cardType == CardType.Unit ? mine.lanes[i] == null : enemy.lanes[i]?.IsAlive == true)
                    moves.Add(new Move(card, i));
        }
        if (weapon)
            for (int i = 0; i < enemy.lanes.Length; i++)
                if (enemy.lanes[i]?.IsAlive == true) moves.Add(new Move(null, i));
        return moves;
    }

    internal static Plan[] ChooseCandidates(GameManager live, Move[] moves, CardData[] weapons)
    {
        var plans = new List<Plan>();
        var snapshot = new Projection(live, weapons);
        var immediate = new List<Plan>(moves.Length);
        foreach (var move in moves)
        {
            var first = new Projection(snapshot);
            first.Apply(move);
            var plan = first.Evaluate(new[] { move });
            if (move.End && plan.Wins) return new[] { plan };
            immediate.Add(plan);
        }
        immediate.Sort((a, b) => Compare(a, b, snapshot.Mine.HeroHealth));
        if (immediate[0].Wins) return new[] { immediate[0] };

        int expanded = 0;
        foreach (var plan in immediate)
        {
            var move = plan.First;
            var best = plan;
            bool tactical = move.Weapon || move.Card != null && move.Card.cardType == CardType.Spell;
            if (move.End || (expanded >= 8 && !tactical))
            {
                plans.Add(best);
                continue;
            }
            expanded++;
            var first = new Projection(snapshot);
            first.Apply(move);
            if (!move.End && !first.Game.IsGameOver && !best.Wins)
            {
                foreach (var next in Legal(first.Mine, first.Enemy, first.Weapons.Count > 0, first.Game.Rules.globalClear))
                {
                    if (next.End) continue;
                    var second = new Projection(first);
                    second.Apply(next);
                    var candidate = second.Evaluate(new[] { move, next });
                    if (Compare(candidate, best, snapshot.Mine.HeroHealth) < 0) best = candidate;
                    if (second.Game.IsGameOver || candidate.Wins || second.Weapons.Count == 0 ||
                        (next.Card != null && !next.Card.HasKeyword(CardKeyword.Weapon))) continue;
                    for (int i = 0; i < second.Enemy.lanes.Length; i++)
                    {
                        if (second.Enemy.lanes[i]?.IsAlive != true) continue;
                        var strike = new Move(null, i);
                        var third = new Projection(second);
                        third.Apply(strike);
                        candidate = third.Evaluate(new[] { move, next, strike });
                        if (Compare(candidate, best, snapshot.Mine.HeroHealth) < 0) best = candidate;
                    }
                }
            }
            plans.Add(best);
        }

        plans.Sort((a, b) => Compare(a, b, snapshot.Mine.HeroHealth));
        if (plans[0].Wins) return new[] { plans[0] };
        if (plans[0].Result >= 0) plans.RemoveAll(p => p.Result < 0);
        if (snapshot.Mine.HeroHealth <= 5 && plans[0].SafeHp > 0)
        {
            int safeHp = plans[0].SafeHp;
            plans.RemoveAll(p => p.SafeHp < safeHp);
        }
        return plans.Take(6).ToArray();
    }

    private static int Compare(Plan a, Plan b, int currentHp)
    {
        int result = b.Result.CompareTo(a.Result);
        if (result != 0) return result;
        if (a.Wins)
        {
            result = a.Moves.Length.CompareTo(b.Moves.Length);
            if (result != 0) return result;
        }
        if (currentHp <= 5)
        {
            result = b.SafeHp.CompareTo(a.SafeHp);
            if (result != 0) return result;
        }
        result = b.Score.CompareTo(a.Score);
        return result != 0 ? result : a.Moves.Length.CompareTo(b.Moves.Length);
    }

    internal static string Prompt(GameManager game, Plan[] plans)
    {
        var text = new StringBuilder().AppendLine(FieldState(game));
        for (int i = 0; i < plans.Length; i++)
        {
            var p = plans[i];
            text.Append((char)('A' + i)).Append(' ').Append(string.Join(" → ", p.Moves.Select(Label)));
            text.AppendLine($" | 영웅 {p.MyHp}/{p.EnemyHp}, 하수인 {p.MyUnits}/{p.EnemyUnits}, 다음 상대 기본 공격 뒤 내 체력 {p.SafeHp}");
        }
        return text.ToString();
    }

    internal static string FieldState(GameManager game)
    {
        var mine = game.Board.opponent;
        var enemy = game.Board.me;
        return $"턴 {game.TurnNumber} | 마나 {mine.currentCost} | 내/상대 영웅 {mine.HeroHealth}/{enemy.HeroHealth}\n" +
            $"내 필드 [{Lanes(mine)}] | 상대 [{Lanes(enemy)}]";
    }

    private static string Lanes(PlayerBoardState board) => string.Join(",", board.lanes.Select(c =>
        c == null ? "—" : $"{c.currentAttack}/{c.currentHealth}"));

    internal static string Label(Move move)
    {
        if (move.End) return "턴 종료";
        if (move.Weapon) return $"무기 {move.Lane + 1}칸";
        string name = move.Card.cardName;
        int prefix = name.IndexOf('-');
        if (prefix >= 0) name = name.Substring(prefix + 1);
        return move.Lane < 0 ? name : $"{name} {move.Lane + 1}칸";
    }

    private sealed class Projection
    {
        internal readonly GameManager Game;
        internal readonly Queue<CardData> Weapons;
        internal PlayerBoardState Mine => Game.Board.opponent;
        internal PlayerBoardState Enemy => Game.Board.me;

        internal Projection(Projection from) : this(from.Game, from.Weapons) { }

        internal Projection(GameManager from, IEnumerable<CardData> weapons)
        {
            // Bot always acts after global turn 1. Seed an isolated Main phase before copying public state.
            Game = new GameManager(false, from.Rules);
            Game.StartGame(PlayerSide.Opponent, dealCards: false);
            Game.EndTurn();
            Game.EndTurn();
            Copy(from.Board.opponent, Mine);
            Copy(from.Board.me, Enemy);
            Weapons = new Queue<CardData>(weapons);
            if (!Game.Rules.fatigueOnEmptyDraw)
            {
                int pending = 0;
                Game.OnDrawRequested += (side, count) =>
                {
                    if (side != PlayerSide.Opponent) return;
                    pending = Math.Max(0, Math.Min(count, Game.Rules.maxHandSize - Mine.hand.Count) - Mine.deck.Count);
                    if (Mine.deck.Count == 0) Fatigue();
                };
                Game.OnCardDrawn += (side, _) =>
                {
                    if (side == PlayerSide.Opponent && Mine.deck.Count == 0) Fatigue();
                };
                void Fatigue()
                {
                    while (pending-- > 0 && !Game.IsGameOver)
                    {
                        Mine.heroDamage += ++Mine.fatigueDamage;
                        Game.CheckGameOver();
                    }
                    pending = 0;
                }
            }
        }

        private static void Copy(PlayerBoardState source, PlayerBoardState target)
        {
            target.isSecondPlayer = source.isSecondPlayer;
            target.ownTurnCount = source.ownTurnCount;
            target.currentCost = source.currentCost;
            target.maxCost = source.maxCost;
            target.maxHeroHealth = source.maxHeroHealth;
            target.heroDamage = source.heroDamage;
            target.fatigueDamage = source.fatigueDamage;
            target.hand.AddRange(source.hand);
            // Preserve draw counts and fatigue without giving the model a look at the deck order.
            for (int i = 0; i < source.deck.Count; i++) target.deck.Add(null);
            for (int i = 0; i < source.lanes.Length; i++)
            {
                var unit = source.lanes[i];
                if (unit == null) continue;
                target.lanes[i] = new CardInstance(unit.data, target.side)
                {
                    currentAttack = unit.currentAttack,
                    currentHealth = unit.currentHealth,
                    tempAttackBonus = unit.tempAttackBonus
                };
            }
        }

        internal void Apply(Move move)
        {
            var card = move.Card;
            if (move.End) return;
            if (move.Weapon)
            {
                Game.EquipAndSwingWeapon(PlayerSide.Opponent, Weapons.Dequeue().attack, PlayerSide.Me, move.Lane);
                return;
            }
            if (card.cardType == CardType.Spell)
            {
                Game.TryCastSpell(card, PlayerSide.Opponent, move.Lane);
                return;
            }
            var unit = new CardInstance(card, PlayerSide.Opponent);
            Mine.TryPlaceOnLane(unit, move.Lane);
            Mine.hand.Remove(card);
            Mine.currentCost -= card.cost;
            if (card.HasKeyword(CardKeyword.Draw)) Game.DrawCards(PlayerSide.Opponent, 1);
            if (card.HasKeyword(CardKeyword.Heal)) Game.ApplyHealToLeftAlly(PlayerSide.Opponent, move.Lane, card.attack);
            if (card.HasKeyword(CardKeyword.FrontDamage)) Game.ApplyFrontDamage(PlayerSide.Opponent, move.Lane, card.attack);
            if (card.HasKeyword(CardKeyword.Weapon)) Weapons.Enqueue(card);
        }

        internal Plan Evaluate(Move[] path)
        {
            var p = new Projection(this);
            p.Game.CheckGameOver();
            if (!p.Game.IsGameOver) p.Game.EndTurn();
            var me = p.Mine;
            var enemy = p.Enemy;
            int myHp = me.HeroHealth, enemyHp = enemy.HeroHealth;
            int material = Material(me) - Material(enemy);
            int myCount = Units(me), enemyCount = Units(enemy);
            int hand = me.hand.Count;
            // Copying the board after a candidate that already caused lethal fatigue needs no extra combat.
            if (!p.Game.IsGameOver && myHp > 0 && enemyHp > 0)
            {
                p.Game.State.AdvancePhase(); // Main -> EndTurn
                p.Game.State.AdvancePhase(); // EndTurn -> Combat, without the bot's next draw.
            }
            int after = me.HeroHealth;
            return new Plan
            {
                First = path[0], Moves = path, Result = myHp <= 0 ? -2 : enemyHp <= 0 ? 2 : after <= 0 ? -1 : 0,
                MyHp = myHp, EnemyHp = enemyHp, MyUnits = myCount, EnemyUnits = enemyCount, SafeHp = after,
                Score = 4 * (myHp - enemyHp) + 3 * material + 2 * hand + 5 * after
            };
        }

        private static int Material(PlayerBoardState b) => b.lanes.Sum(c => c == null ? 0 : 2 * c.currentAttack + c.currentHealth + 3);
        private static int Units(PlayerBoardState b) => b.lanes.Count(c => c?.IsAlive == true);
    }
}
