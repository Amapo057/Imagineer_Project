using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

internal sealed class BotSpeech : IDisposable
{
    private readonly BotModelConnection model;
    private readonly Action<string> showLine;
    private readonly HashSet<string> used = new();
    private GameManager game;
    private Snapshot previous;
    private int lastTurn = -2, pendingTurn;
    private Cue pending, speaking;
    private Task<string> request;
    private string lastLine;
    private bool playerWeapon, playerWipe, botWipe, faceHit, ended;
    private PlayerSide? winner;

    internal BotSpeech(BotModelConnection model, Action<string> showLine)
    {
        this.model = model;
        this.showLine = showLine;
    }

    internal void Tick(GameManager current, bool ready, bool visualsPlaying)
    {
        if (game != current)
        {
            Dispose();
            game = current;
            previous = new Snapshot(game);
            pending = speaking = null;
            request = null;
            lastLine = null;
            lastTurn = -2;
            playerWeapon = playerWipe = botWipe = faceHit = ended = false;
            used.Clear();
            game.OnSpellCast += Spell;
            game.OnWeaponEquipped += Weapon;
            game.OnFaceHit += FaceHit;
            game.OnGameOver += End;
        }

        var now = new Snapshot(game);
        if (ready) Observe(previous, now);
        previous = now;
        playerWeapon = playerWipe = botWipe = faceHit = false;
        if (!ready || visualsPlaying) return;

        if (request != null && request.IsCompleted)
        {
            var reply = request.Status == TaskStatus.RanToCompletion ? request.Result : null;
            if (!ended) Display(speaking, reply);
            request = null;
            speaking = null;
        }
        if (pending == null || (request != null && pending.Priority < 100)) return;
        var next = pending;
        pending = null;
        lastTurn = pendingTurn;
        used.Add(next.Event);
        if (next.Fixed || !model.Available)
        {
            Display(next, null);
            return;
        }

        speaking = next;
        string input = $"사건: {next.Event}\n의도: {next.Mood}";
        if (!string.IsNullOrEmpty(lastLine)) input += $"\n직전 대사: {lastLine}";
        request = model.Ask("speech", input, 900);
    }

    private void Observe(Snapshot before, Snapshot after)
    {
        if (ended)
        {
            if (pending?.Priority != 100 && !used.Contains("종료"))
            {
                pending = new Cue(100, "종료", "", winner == null ? "팽팽한 대전이었어요."
                    : winner == PlayerSide.Opponent ? "좋은 대전이었어요." : "한 수 배웠어요.", true);
                pendingTurn = game.TurnNumber;
            }
            return;
        }
        if (before.Fatigue == 0 && after.Fatigue > 0)
            Offer(85, "내 덱이 비어 처음으로 탈진 피해를 입음", "난감함", "카드가 다 떨어졌네요.", true);
        if (playerWipe && before.Mine - after.Mine >= 2)
            Offer(85, "상대 광역 마법에 내 하수인 여러 기가 쓰러짐", "상대의 좋은 수를 인정", "탁월하네요.");
        if (before.MyHp <= 7 && before.EnemyHp >= before.MyHp + 4 && before.EnemyHp - after.EnemyHp >= 6 &&
            after.EnemyHp <= after.MyHp)
            Offer(82, "내가 반격해서 상대와의 체력 차이를 따라잡음", "자신감", "아직 끝난 게 아니네요.", true);
        if (faceHit && before.MyHp > 5 && after.MyHp <= 5)
            Offer(80, "상대의 공격을 받고 내 영웅 체력이 얼마 남지 않음", "위기가 버거움", "이거 어렵네요…");
        if (playerWeapon && before.Mine > after.Mine)
            Offer(70, "상대 무기 한 방에 내 하수인이 쓰러짐", "타격에 놀람", "와, 묵직하네요.");
        if (before.MyHp <= 7 && after.MyHp - before.MyHp >= 3)
            Offer(70, "위기에 몰렸던 내 영웅 체력이 회복됨", "안도", "휴, 한숨 돌렸네요.");
        if (botWipe && before.Enemy - after.Enemy >= 2)
            Offer(63, "내 광역 마법에 상대 하수인 여러 기가 쓰러짐", "조용한 만족", "후, 통했네요.");
        if (faceHit && before.MyHp - after.MyHp >= 6)
            Offer(62, "상대의 공격에 내 영웅이 큰 피해를 입음", "아파서 놀람", "아, 이건 아프네요.");
        if (before.Mine > 0 && before.Enemy > 0 && after.Mine == 0 && after.Enemy == 0)
            Offer(55, "전투 뒤 내 필드와 상대 필드가 모두 비었음", "놀람", "둘 다 비어 버렸네요.");
    }

    private void Offer(int priority, string description, string mood, string fallback, bool fixedLine = false)
    {
        int turn = game.TurnNumber;
        if (turn - lastTurn < 2 || used.Contains(description) || (pending != null && pending.Priority >= priority)) return;
        pending = new Cue(priority, description, mood, fallback, fixedLine);
        pendingTurn = turn;
    }

    private void Display(Cue cue, string reply)
    {
        bool generated = Valid(reply);
        lastLine = generated ? reply : cue.Fallback;
        string source = generated ? "E4B" : cue.Fixed ? "고정" : "기본 대사";
        model.Report("speech_shown", $"{BotMovePlanner.FieldState(game)}\n사건: {cue.Event}\n대사: {lastLine} ({source})");
        MultiplayerManager.Current?.LogAction($"봇 · {lastLine}");
        showLine?.Invoke(lastLine);
    }

    private bool Valid(string line) => !string.IsNullOrEmpty(line) && line.Length <= 18 && line != lastLine &&
        !line.Contains("어머") && !line.Contains("정말") &&
        Regex.IsMatch(line, @"^[가-힣 ,…]+(?:요|죠|습니다|세요)[.!?…]*$");

    private void Spell(PlayerSide side, CardData card)
    {
        if (!card.HasKeyword(CardKeyword.Remove)) return;
        if (side == PlayerSide.Me) playerWipe = true;
        else botWipe = true;
    }

    private void Weapon(PlayerSide side, int damage)
    {
        if (side == PlayerSide.Me) playerWeapon = true;
    }

    private void FaceHit(PlayerSide side) { if (side == PlayerSide.Opponent) faceHit = true; }

    private void End(PlayerSide? result) { ended = true; winner = result; }

    public void Dispose()
    {
        if (game == null) return;
        game.OnSpellCast -= Spell;
        game.OnWeaponEquipped -= Weapon;
        game.OnFaceHit -= FaceHit;
        game.OnGameOver -= End;
        game = null;
    }

    private sealed class Cue
    {
        internal readonly int Priority;
        internal readonly string Event, Mood, Fallback;
        internal readonly bool Fixed;
        internal Cue(int priority, string description, string mood, string fallback, bool fixedLine)
        { Priority = priority; Event = description; Mood = mood; Fallback = fallback; Fixed = fixedLine; }
    }

    private readonly struct Snapshot
    {
        internal readonly int MyHp, EnemyHp, Mine, Enemy, Fatigue;
        internal Snapshot(GameManager game)
        {
            MyHp = game.Board.opponent.HeroHealth;
            EnemyHp = game.Board.me.HeroHealth;
            Mine = game.Board.opponent.lanes.Count(c => c?.IsAlive == true);
            Enemy = game.Board.me.lanes.Count(c => c?.IsAlive == true);
            Fatigue = game.Board.opponent.fatigueDamage;
        }
    }
}
