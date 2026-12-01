using System.Collections;
using System.Collections.Generic;
using KJH.Characters;
using TMPro;
using UnityEngine;

// Presentation only. All damage and card ownership remain in the game session.
public sealed class ProductionTableFeedback : MonoBehaviour
{
    sealed class Lane
    {
        public Transform anchor;
        public PlayerSide side;
        public int index;
        public LineRenderer outline;
        public TextMeshPro label;
        public CardInstance card;
        public float pulseUntil;
        public Color pulse;
        public CardInstance combatCard;
        public int combatAttack, combatHealth;
        public CardInstance defeating;
        public int deadCardId;
        public int removedCardId;
        public float botRemovalAt;
        public CardInstance spellCard;
        public int spellHealth;
    }
    sealed class Strike
    {
        public Lane attacker, defender;
        public int attackPower;
        public int? attackerHealth, defenderHealth, heroHealth;
    }
    readonly List<Lane> lanes = new List<Lane>();
    readonly List<Strike> strikes = new List<Strike>();
    readonly List<TextMeshPro> damagePopups = new List<TextMeshPro>();
    readonly int[] heroHealth = new int[2];
    readonly HeroHealthCrystal[] heroCrystals = new HeroHealthCrystal[2];
    Coroutine playback;
    Coroutine spellPlayback;
    bool deferringSpellHit;
    int combatTurn;
    PlayerSide? combatWinner;
    ProductionGameController session;
    ProductionGameUI ui;
    ProductionSpellEffects spells;
    MinionSoundBank sounds;
    GameManager game;
    int lastTurn = -1;
    readonly Color mine = new Color(0.15f, 0.85f, 0.82f), enemy = new Color(1f, 0.57f, 0.25f);
    public int LaneCount => lanes.Count;
    internal bool IsCombatPlaying => strikes.Count > 0 && game == session.Game;
    public bool IsPlaying => IsCombatPlaying || spellPlayback != null;
    internal event System.Action<PlayerSide> HeroHitShown;
    internal event System.Action<string> LogShown;
    internal bool HandlesCombat(GameManager target) =>
        Application.isPlaying && isActiveAndEnabled && session != null && session.Ready &&
        session.HardwareReady && game == target && target == session.Game;
    internal bool DefersSpellHit(GameManager target) => deferringSpellHit && game == target;
    public void Build(ProductionGameController flow, ProductionGameUI menu)
    {
        if (session != null) return;
        session = flow; ui = menu;
        spells = GetComponent<ProductionSpellEffects>();
        sounds = GetComponent<MinionSoundBank>();
        session.TableFeedback = this;
        foreach (var slot in FindObjectsByType<ProductionCardSlot>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Add(slot.transform, PlayerSide.Me, slot.lane);
        foreach (var slot in FindObjectsByType<ProductionOpponentView>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Add(slot.transform, PlayerSide.Opponent, slot.lane);
        BindGame();
    }
    void Add(Transform anchor, PlayerSide side, int index)
    {
        if (ui == null)
        {
            lanes.Add(new Lane { anchor = anchor, side = side, index = index });
            return;
        }
        var root = new GameObject("Lane Feedback " + side + " " + index); root.transform.SetParent(transform, false);
        var line = root.AddComponent<LineRenderer>(); line.sharedMaterial = ui.tableMaterial;
        line.useWorldSpace = true; line.loop = true; line.positionCount = 4; line.widthMultiplier = 0.0025f;
        line.numCornerVertices = 3;
        var text = new GameObject("Card Status").AddComponent<TextMeshPro>(); text.transform.SetParent(root.transform, false);
        text.font = ui.font; text.fontSize = 0.14f; text.alignment = TextAlignmentOptions.Center;
        text.rectTransform.sizeDelta = new Vector2(0.24f, 0.10f); text.color = side == PlayerSide.Me ? mine : enemy;
        text.outlineWidth = 0.15f; text.outlineColor = Color.black;
        lanes.Add(new Lane { anchor = anchor, side = side, index = index, outline = line, label = text });
    }
    internal void BindGame()
    {
        if (game == session.Game) return;
        Unbind();
        CancelPlayback();
        CancelSpell();
        ClearDamagePopups();
        game = session.Game;
        lastTurn = -1;
        game.OnMinionAttacked += Attack; game.OnMinionHit += Hit; game.OnFaceHit += FaceHit;
        game.OnSpellCast += Spell; game.OnGameOver += End;
        foreach (var lane in lanes)
        {
            lane.card = null;
            lane.pulseUntil = 0;
            lane.defeating = null;
            lane.deadCardId = lane.removedCardId = 0;
            lane.botRemovalAt = 0f;
        }
    }
    void LateUpdate()
    {
        if (session == null) return;
        BindGame();
        if (!IsCombatPlaying) CancelPlayback();
        else if (playback == null) playback = StartCoroutine(PlayCombat());
        if (session.IsBotMatch) RemoveDefeatedBotCards();
        if (ui == null) return;
        if (!IsPlaying && session.Ready && !game.IsGameOver && lastTurn != game.TurnNumber)
        { lastTurn = game.TurnNumber; ui.ShowFeedback(game.State.CurrentPlayer == PlayerSide.Me ? "내 턴 시작 · 카드를 뽑고 행동하세요" : "상대 턴 · 전투를 지켜보세요"); }
        foreach (var lane in lanes)
        {
            bool visible = session.Ready && session.HardwareReady;
            lane.outline.enabled = visible; lane.label.gameObject.SetActive(visible);
            if (!visible || lane.anchor == null) continue;
            var card = DisplayedCard(lane.side, lane.index);
            if (card != lane.card)
            {
                if (card != null) Pulse(lane, new Color(0.95f, 0.84f, 0.38f));
                else if (lane.card != null) Pulse(lane, Color.red);
                lane.card = card;
            }
            var color = lane.side == PlayerSide.Me ? mine : enemy;
            if (Time.unscaledTime < lane.pulseUntil) color = lane.pulse;
            else if (card != null && lane.side == PlayerSide.Opponent && session.CanAct && session.PendingWeapons > 0)
                color = Color.Lerp(enemy, new Color(1f, 0.9f, 0.35f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3));
            else if (card == null) color *= lane.side == PlayerSide.Me && session.CanAct ? 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 3) : 0.32f;
            color.a = 1;
            lane.outline.startColor = lane.outline.endColor = color;
            var t = lane.anchor; var center = t.position + t.up * 0.006f;
            lane.outline.SetPosition(0, center - t.right * 0.075f - t.forward * 0.09f);
            lane.outline.SetPosition(1, center + t.right * 0.075f - t.forward * 0.09f);
            lane.outline.SetPosition(2, center + t.right * 0.075f + t.forward * 0.09f);
            lane.outline.SetPosition(3, center - t.right * 0.075f + t.forward * 0.09f);
            lane.label.transform.position = center + t.up * 0.06f - t.forward * 0.10f;
            lane.label.transform.rotation = ui.viewCamera.transform.rotation;
            string owner = lane.side == PlayerSide.Me ? "내" : "상대";
            if (card == null) lane.label.text = owner + " 필드 " + (lane.index + 1) + "\n빈 칸";
            else
            {
                DisplayedStats(lane.side, lane.index, card, out int attack, out int health);
                lane.label.text = card.data.cardName + "\n공격 " + attack + "   체력 " + health;
            }
        }
    }
    void Pulse(Lane lane, Color color) { lane.pulse = color; lane.pulseUntil = Time.unscaledTime + 0.65f; }
    Lane FindLane(PlayerSide side, int index) => lanes.Find(lane => lane.side == side && lane.index == index);
    internal CardInstance DisplayedCard(PlayerSide side, int index)
    {
        var current = session.Game;
        var lane = game == current ? FindLane(side, index) : null;
        if (lane?.spellCard != null) return lane.spellCard;
        if (lane?.defeating != null) return lane.defeating;
        return IsCombatPlaying ? lane?.combatCard : current.Board.GetBoard(side).lanes[index];
    }

    internal bool ShowsDefeatedSlot(PlayerSide side, int index)
    {
        var lane = game == session.Game ? FindLane(side, index) : null;
        return ShowsDefeatedSlot(lane);
    }

    private bool ShowsDefeatedSlot(Lane lane) =>
        lane != null && lane.deadCardId != 0 && lane.deadCardId != lane.removedCardId &&
        DisplayedCard(lane.side, lane.index) == null;

    private void RemoveDefeatedBotCards()
    {
        float now = Time.unscaledTime;
        foreach (var lane in lanes)
        {
            if (lane.side != PlayerSide.Opponent || !ShowsDefeatedSlot(lane)) continue;
            if (lane.botRemovalAt == 0f) lane.botRemovalAt = now + 0.9f;
            else if (now >= lane.botRemovalAt) lane.removedCardId = lane.deadCardId;
        }
    }

    internal bool AwaitsCardRemoval(PlayerSide side, int index, int cardId)
    {
        var lane = game == session.Game ? FindLane(side, index) : null;
        return lane != null && lane.deadCardId == cardId && lane.removedCardId != cardId;
    }

    internal void CardRemoved(PlayerSide side, int index, int cardId)
    {
        BindGame();
        var lane = FindLane(side, index);
        if (lane != null && lane.deadCardId == cardId) lane.removedCardId = cardId;
    }
    internal int DisplayedHeroHealth(PlayerSide side) =>
        IsCombatPlaying ? heroHealth[(int)side] : session.Game.Board.GetBoard(side).HeroHealth;
    internal void DisplayedStats(PlayerSide side, int index, CardInstance card, out int attack, out int health)
    {
        var lane = IsPlaying ? FindLane(side, index) : null;
        bool combat = IsCombatPlaying && lane != null && lane.combatCard == card;
        attack = combat ? lane.combatAttack : card.currentAttack;
        health = lane?.spellCard == card ? lane.spellHealth : combat ? lane.combatHealth : Mathf.Max(0, card.currentHealth);
    }
    void Attack(PlayerSide side, int index)
    {
        var attacker = FindLane(side, index);
        if (attacker == null) return;
        if (!HandlesCombat(game)) { Pulse(attacker, Color.white); return; }
        if (strikes.Count > 0 && combatTurn != game.TurnNumber) CancelPlayback();
        if (strikes.Count == 0)
        {
            combatTurn = game.TurnNumber;
            combatWinner = null;
            foreach (var lane in lanes)
            {
                lane.combatCard = game.Board.GetBoard(lane.side).lanes[lane.index];
                lane.combatAttack = lane.combatCard?.currentAttack ?? 0;
                lane.combatHealth = lane.combatCard?.currentHealth ?? 0;
            }
            heroHealth[(int)PlayerSide.Me] = game.Board.me.HeroHealth;
            heroHealth[(int)PlayerSide.Opponent] = game.Board.opponent.HeroHealth;
        }
        var defender = FindLane(side == PlayerSide.Me ? PlayerSide.Opponent : PlayerSide.Me, index);
        int power = game.Board.GetBoard(side).lanes[index]?.currentAttack ?? 0;
        strikes.Add(new Strike { attacker = attacker, defender = defender, attackPower = power });
    }
    void Hit(PlayerSide side, int index)
    {
        var lane = FindLane(side, index);
        if (lane == null) return;
        var target = game.Board.GetBoard(side).lanes[index];
        if (target == null) return;
        if (!target.IsAlive) RecordDefeat(lane, target);
        if (deferringSpellHit) return;
        if (IsCombatPlaying && game.State.CurrentPhase == TurnPhase.Combat)
        {
            var strike = strikes[strikes.Count - 1];
            int health = target.currentHealth;
            if (lane == strike.attacker) strike.attackerHealth = health;
            if (lane == strike.defender) strike.defenderHealth = health;
            return;
        }
        Pulse(lane, new Color(1f, 0.22f, 0.22f));
        if (HandlesCombat(game)) PlayLaneHit(side, index, target);
    }
    IEnumerator PlayCombat()
    {
        // Give the slot views one Update to display every captured card before playing its motion.
        yield return null;
        foreach (var strike in strikes)
        {
            var attack = strike.attacker.anchor.GetComponentInChildren<CharacterMotion>();
            if (attack != null && (attack.animator == null || !attack.isActiveAndEnabled)) attack = null;
            while (attack != null && (attack.IsPlaying || attack.IsAttackAnimating)) yield return null;
            Pulse(strike.attacker, Color.white);
            attack?.Attack(strike.attackPower);
            float impactDelay = attack != null ? Mathf.Clamp(attack.AttackDuration * 0.5f, 0.10f, 0.35f) : 0.15f;
            yield return new WaitForSeconds(impactDelay);
            int incoming = ShowImpact(strike.attacker, strike.attackerHealth, playHit: false);
            int outgoing = ShowImpact(strike.defender, strike.defenderHealth, playHit: true);
            if (strike.heroHealth.HasValue)
            {
                var target = strike.attacker.side == PlayerSide.Me ? PlayerSide.Opponent : PlayerSide.Me;
                int damage = game.Rules.attackDamageToHero ? strike.attacker.combatAttack : 1;
                heroHealth[(int)target] = strike.heroHealth.Value;
                if (strike.defender != null) Pulse(strike.defender, new Color(1f, 0.6f, 0.2f));
                ShowHeroDamagePopup(target, damage);
                ShowFaceHit(target);
                LogShown?.Invoke($"{SideLabel(strike.attacker.side)} {strike.attacker.index + 1}번 칸 {CardName(strike.attacker)} → {SideLabel(target)} 영웅 -{damage}");
            }
            else
                LogShown?.Invoke($"{SideLabel(strike.attacker.side)} {strike.attacker.index + 1}번 칸 {CardName(strike.attacker)} → {CardName(strike.defender)} -{outgoing} · {CardName(strike.attacker)} -{incoming}");
            if (attack == null) yield return new WaitForSeconds(0.10f);
            while (attack != null && (attack.IsPlaying || attack.IsAttackAnimating)) yield return null;
            if (strike.attackerHealth <= 0) BeginDefeat(strike.attacker, strike.attacker.combatCard, react: false);
            while (strike.attacker.defeating != null || strike.defender?.defeating != null) yield return null;
        }
        playback = null;
        strikes.Clear();
        if (game.IsGameOver) End(combatWinner);
    }
    int ShowImpact(Lane lane, int? health, bool playHit)
    {
        if (lane == null || !health.HasValue) return 0;
        int damage = Mathf.Max(0, lane.combatHealth - health.Value);
        lane.combatHealth = Mathf.Max(0, health.Value);
        Pulse(lane, new Color(1f, 0.22f, 0.22f));
        ShowDamagePopup(lane, damage);
        if (playHit)
        {
            if (health.Value <= 0) BeginDefeat(lane, lane.combatCard, react: true);
            else lane.anchor.GetComponentInChildren<CharacterMotion>()?.Hit();
        }
        return damage;
    }

    static string SideLabel(PlayerSide side) => side == PlayerSide.Me ? "내" : "상대";
    static string CardName(Lane lane) => lane?.combatCard?.data.cardName ?? "하수인";

    void ShowDamagePopup(Lane lane, int damage)
    {
        if (lane?.anchor == null || damage <= 0) return;
        ShowDamageAt(lane.anchor.position + Vector3.up * 0.14f, damage);
    }

    void ShowHeroDamagePopup(PlayerSide side, int damage)
    {
        int index = (int)side;
        if (heroCrystals[index] == null)
            foreach (var crystal in FindObjectsByType<HeroHealthCrystal>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (crystal.Side == side) { heroCrystals[index] = crystal; break; }
        if (heroCrystals[index] != null) ShowDamageAt(heroCrystals[index].DamagePopupPosition, damage);
    }

    void ShowDamageAt(Vector3 position, int damage)
    {
        if (damage <= 0) return;
        var popup = new GameObject("Combat damage -" + damage).AddComponent<TextMeshPro>();
        popup.transform.SetParent(transform, false);
        popup.transform.position = position;
        var hudText = session?.hud != null ? session.hud.GetComponentInChildren<TMP_Text>(true) : null;
        popup.font = ui != null ? ui.font : hudText != null ? hudText.font : TMP_Settings.defaultFontAsset;
        popup.fontSize = 0.42f;
        popup.fontStyle = FontStyles.Bold;
        popup.alignment = TextAlignmentOptions.Center;
        popup.rectTransform.sizeDelta = new Vector2(0.25f, 0.10f);
        popup.color = new Color(1f, 0.22f, 0.18f);
        popup.outlineWidth = 0.15f;
        popup.outlineColor = Color.black;
        popup.text = "-" + damage;
        damagePopups.Add(popup);
        StartCoroutine(FadeDamagePopup(popup, game));
    }

    IEnumerator FadeDamagePopup(TextMeshPro popup, GameManager match)
    {
        const float duration = 0.8f;
        float started = Time.unscaledTime;
        Vector3 origin = popup.transform.position;
        var viewer = ui != null ? ui.viewCamera : Camera.main;
        while (popup != null && game == match && isActiveAndEnabled && Time.unscaledTime - started < duration)
        {
            float t = (Time.unscaledTime - started) / duration;
            popup.transform.position = origin + Vector3.up * (0.04f * t);
            if (viewer != null) popup.transform.rotation = viewer.transform.rotation;
            popup.alpha = 1f - t;
            yield return null;
        }
        damagePopups.Remove(popup);
        if (popup != null) Destroy(popup.gameObject);
    }

    void ClearDamagePopups()
    {
        foreach (var popup in damagePopups)
            if (popup != null) Destroy(popup.gameObject);
        damagePopups.Clear();
    }
    void CancelPlayback()
    {
        if (playback != null) StopCoroutine(playback);
        playback = null;
        strikes.Clear();
    }
    public void WeaponImpact(PlayerSide side, int index, CardInstance target, int damage = 0, Vector3? contactPoint = null)
    {
        if (!Application.isPlaying || !isActiveAndEnabled) return;
        BindGame();
        var lane = FindLane(side, index);
        if (lane == null || target == null) return;
        if (spells != null)
        {
            var model = lane.anchor.GetComponentInChildren<CharacterMotion>();
            var body = model != null ? model.GetComponentInChildren<Collider>() : null;
            spells.PlayWeaponImpact(contactPoint ?? body?.bounds.center ?? lane.anchor.position + Vector3.up * 0.10f);
        }
        Pulse(lane, new Color(1f, 0.22f, 0.22f));
        if (damage > 0)
        {
            ShowDamagePopup(lane, damage);
            LogShown?.Invoke($"{SideLabel(side)} {index + 1}번 칸 {target.data.cardName} · 무기 피해 -{damage}");
        }

        PlayLaneHit(side, index, target);
    }

    internal void FrontDamageImpact(PlayerSide side, int index, CardInstance target)
    {
        BindGame();
        var lane = FindLane(side, index);
        if (lane == null) return;
        sounds?.PlaySlapHit(lane.anchor.position + Vector3.up * 0.10f);

        if (target.IsAlive && lane.anchor.GetComponentInChildren<CharacterMotion>() == null)
        {
            StartCoroutine(PlayFrontDamageHitWhenShown(lane, target, game));
            return;
        }

        PlayLaneHit(side, index, target);
    }

    private IEnumerator PlayFrontDamageHitWhenShown(Lane lane, CardInstance target, GameManager match)
    {
        yield return null;
        if (game == match && session.Game == match && target.IsAlive &&
            match.Board.GetBoard(lane.side).lanes[lane.index] == target)
            PlayLaneHit(lane.side, lane.index, target);
    }

    internal void PlayLaneHit(PlayerSide side, int index, CardInstance target)
    {
        if (target == null) return;
        BindGame();
        var lane = FindLane(side, index);
        if (lane == null) return;
        if (target.IsAlive) lane.anchor.GetComponentInChildren<CharacterMotion>()?.Hit();
        else BeginDefeat(lane, target, react: true);
    }

    private static void RecordDefeat(Lane lane, CardInstance target)
    {
        if (lane.deadCardId == target.data.cardId) return;
        lane.deadCardId = target.data.cardId;
        lane.removedCardId = 0;
        lane.botRemovalAt = 0f;
    }

    private void BeginDefeat(Lane lane, CardInstance target, bool react)
    {
        if (target == null || lane.defeating == target) return;
        RecordDefeat(lane, target);
        lane.defeating = target;
        StartCoroutine(PlayDefeat(lane, target, game, react));
    }

    private IEnumerator PlayDefeat(Lane lane, CardInstance target, GameManager match, bool react)
    {
        // Allow the slot to instantiate a card that died on the same frame it was played.
        yield return null;
        if (game != match || lane.defeating != target) yield break;
        if (DisplayedCard(lane.side, lane.index) == target)
        {
            var model = lane.anchor.GetComponent<ProductionCardSlot>()?.ShownModel ??
                lane.anchor.GetComponent<ProductionOpponentView>()?.ShownModel;
            if (model != null)
            {
                var effect = model.AddComponent<MinionDefeat>();
                effect.Play(react);
                while (effect != null && !effect.Complete && game == match && lane.defeating == target)
                    yield return null;
            }
        }
        if (game != match || lane.defeating != target) yield break;
        if (lane.combatCard == target) lane.combatCard = null;
        if (lane.spellCard == target) lane.spellCard = null;
        lane.defeating = null;
    }
    void FaceHit(PlayerSide side)
    {
        if (IsCombatPlaying) strikes[strikes.Count - 1].heroHealth = game.Board.GetBoard(side).HeroHealth;
        else ShowFaceHit(side);
    }
    void ShowFaceHit(PlayerSide side)
    {
        HeroHitShown?.Invoke(side);
        ui?.ShowFeedback(side == PlayerSide.Me ? "영웅이 피해를 받았습니다!" : "상대 영웅에게 피해를 입혔습니다!");
    }
    void Spell(PlayerSide side, CardData card) => ui?.ShowFeedback((side == PlayerSide.Me ? "나 · " : "상대 · ") + card.cardName + " 사용");

    internal bool CastSpell(CardData card, PlayerSide side, int index, Vector3? position)
    {
        BindGame();
        bool lightning = spells != null && card?.HasKeyword(CardKeyword.Remove) == true;
        var targets = lightning ? new List<(Lane lane, CardInstance card, int health)>() : null;
        if (targets != null)
            foreach (var lane in lanes)
            {
                var target = game.Board.GetBoard(lane.side).lanes[lane.index];
                if (target != null) targets.Add((lane, target, target.currentHealth));
            }
        bool cast;
        deferringSpellHit = lightning;
        try
        {
            cast = session.IsBotMatch && side == PlayerSide.Opponent
                ? game.TryCastSpell(card, side, index)
                : VRGameSession.TryCastPhysicalSpell(card, side, index);
        }
        finally { deferringSpellHit = false; }
        if (!cast) return false;
        if (spells == null) return true;
        if (!lightning)
        {
            var anchor = FindLane(side, index)?.anchor ?? FindLane(side, 1)?.anchor;
            spells.PlayCardEffect(card, position ?? (anchor != null ? anchor.position : spells.transform.position));
            return true;
        }

        CancelSpell();
        targets.RemoveAll(hit => hit.card.currentHealth == hit.health);
        foreach (var hit in targets)
        {
            hit.lane.spellCard = hit.card;
            hit.lane.spellHealth = hit.health;
        }
        Vector3 center = session.seating != null && session.seating.field != null
            ? session.seating.field.position : transform.position;
        spellPlayback = StartCoroutine(PlayLightning(center, targets));
        return true;
    }

    private IEnumerator PlayLightning(Vector3 center, List<(Lane lane, CardInstance card, int health)> targets)
    {
        yield return spells.Lightning(center);
        foreach (var hit in targets)
        {
            hit.lane.spellHealth = Mathf.Max(0, hit.card.currentHealth);
            Pulse(hit.lane, new Color(1f, 0.22f, 0.22f));
            if (hit.card.IsAlive) hit.lane.spellCard = null;
            PlayLaneHit(hit.lane.side, hit.lane.index, hit.card);
        }
        bool waiting;
        do
        {
            waiting = false;
            foreach (var hit in targets)
            {
                if (hit.lane.defeating == hit.card) waiting = true;
            }
            if (waiting) yield return null;
        }
        while (waiting);
        spellPlayback = null;
    }

    private void CancelSpell()
    {
        if (spellPlayback != null) StopCoroutine(spellPlayback);
        spellPlayback = null;
        foreach (var lane in lanes) lane.spellCard = null;
    }

    void End(PlayerSide? winner)
    {
        if (IsCombatPlaying) { combatWinner = winner; return; }
        ui?.ShowFeedback(winner == null ? "무승부입니다." : winner == PlayerSide.Me ? "승리했습니다!" : "패배했습니다. 다음 판에 다시 도전하세요.");
    }
    void Unbind()
    {
        if (game == null) return;
        game.OnMinionAttacked -= Attack; game.OnMinionHit -= Hit; game.OnFaceHit -= FaceHit;
        game.OnSpellCast -= Spell; game.OnGameOver -= End;
    }
    void OnDisable()
    {
        CancelPlayback();
        CancelSpell();
        ClearDamagePopups();
        foreach (var lane in lanes) lane.defeating = null;
    }
    void OnDestroy() => Unbind();
}
