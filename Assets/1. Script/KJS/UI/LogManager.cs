using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class LogManager : MonoBehaviour
{
    private const float TransitionSeconds = 0.2f;
    private const float NoticeFadeOutSeconds = 1f;

    private enum View { Hidden, Notice, History }

    [SerializeField] private ProductionGameController session;
    [SerializeField] private RectTransform shortBackground;
    [SerializeField] private GameObject fullBackground;
    [SerializeField] private TMP_Text logText;
    [SerializeField] private ScrollRect scroll;
    [SerializeField] private CanvasGroup canvasInput;
    [SerializeField] private GameObject scrollInput;
    [SerializeField, Min(1)] private int maxLines = 30;
    [SerializeField, Min(0.1f)] private float noticeSeconds = 2f;

    private readonly List<string> lines = new();
    private readonly List<string> deferred = new();
    private readonly List<(string text, float expires)> recent = new();
    private MultiplayerManager multiplayer;
    private GameManager game;
    private ProductionTableFeedback feedback;
    private Vector2 historyPosition;
    private Vector2 historySize;
    private bool historyOpen;
    private View view;

    private void Awake()
    {
        historyPosition = scroll.viewport.anchoredPosition;
        historySize = scroll.viewport.sizeDelta;
        canvasInput.alpha = 0f;
        RefreshView();
    }

    private void OnEnable()
    {
        multiplayer = MultiplayerManager.GetOrCreate(session.Database);
        multiplayer.OnLog += Record;
        VRGameSession.PhysicalFatigueApplied += Fatigue;
        BindGame();
        BindFeedback();
    }

    private void Update()
    {
        BindGame();
        BindFeedback();
        if (!session.CombatPlaying && deferred.Count != 0)
        {
            foreach (string line in deferred) Record(line);
            deferred.Clear();
        }
        float now = Time.unscaledTime;
        if (recent.RemoveAll(notice => notice.expires <= now) != 0 && view == View.Notice && recent.Count != 0)
            RefreshView();
        UpdateVisibility(now);
    }

    public void ToggleHistory()
    {
        if (!isActiveAndEnabled) return;
        BindGame();
        historyOpen = !historyOpen;
    }

    private void Record(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        BindGame();
        lines.Insert(0, line);
        if (lines.Count > maxLines) lines.RemoveAt(maxLines);
        recent.Add((line, Time.unscaledTime + noticeSeconds + NoticeFadeOutSeconds));
        if (recent.Count > maxLines) recent.RemoveAt(0);
        if (view != View.Hidden) RefreshView();
    }

    private void UpdateVisibility(float now)
    {
        View next = historyOpen ? View.History : recent.Count != 0 ? View.Notice : View.Hidden;
        float step = Time.unscaledDeltaTime / TransitionSeconds;
        if (view == View.Notice && recent.Count == 0) canvasInput.alpha = 0f;

        if (view != next)
        {
            canvasInput.blocksRaycasts = false;
            canvasInput.interactable = false;
            canvasInput.alpha = Mathf.MoveTowards(canvasInput.alpha, 0f, step);
            if (canvasInput.alpha > 0f) return;

            view = next;
            RefreshView();
        }

        bool showHistory = view == View.History;
        canvasInput.blocksRaycasts = showHistory;
        canvasInput.interactable = showHistory;
        float targetAlpha = view switch
        {
            View.History => 1f,
            View.Notice => Mathf.Clamp01((recent[^1].expires - now) / NoticeFadeOutSeconds),
            _ => 0f
        };
        canvasInput.alpha = Mathf.Min(targetAlpha, Mathf.MoveTowards(canvasInput.alpha, targetAlpha, step));
    }

    private void RefreshView()
    {
        bool showHistory = view == View.History;
        bool showNotice = view == View.Notice;
        shortBackground.gameObject.SetActive(showNotice);
        fullBackground.SetActive(showHistory);
        scroll.StopMovement();
        scroll.enabled = showHistory;
        scrollInput.SetActive(showHistory);
        var viewport = scroll.viewport;
        viewport.gameObject.SetActive(showHistory || showNotice);
        if (view == View.Hidden) return;

        viewport.anchoredPosition = showHistory ? historyPosition : shortBackground.anchoredPosition;
        viewport.sizeDelta = showHistory ? historySize : shortBackground.rect.size - new Vector2(40f, 20f);
        logText.alignment = showHistory ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft;
        logText.overflowMode = showHistory ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
        logText.text = showHistory ? (lines.Count == 0 ? "아직 기록이 없습니다." : string.Join("\n", lines)) : NoticeText();
        var content = scroll.content;
        float height = showHistory ? Mathf.Max(viewport.rect.height, logText.preferredHeight) : viewport.rect.height;
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        content.anchoredPosition = Vector2.zero;
    }

    private string NoticeText()
    {
        string text = recent[^1].text;
        for (int i = recent.Count - 2; i >= 0; i--)
        {
            string candidate = recent[i].text + "\n" + text;
            if (logText.GetPreferredValues(candidate, scroll.viewport.rect.width, Mathf.Infinity).y > scroll.viewport.rect.height)
                break;
            text = candidate;
        }
        return text;
    }

    private void BindGame()
    {
        if (game == session.Game) return;
        UnbindGame();
        game = session.Game;
        lines.Clear();
        deferred.Clear();
        recent.Clear();
        historyOpen = false;
        view = View.Hidden;
        canvasInput.alpha = 0f;
        RefreshView();
        game.State.OnTurnChanged += TurnChanged;
        game.OnMinionAttacked += Attack;
        game.OnMinionHit += Hit;
        game.OnFaceHit += FaceHit;
        game.OnSpellCast += Spell;
        game.OnDrawRequested += Draw;
        game.OnGameOver += GameOver;
    }

    private void BindFeedback()
    {
        var next = session.TableFeedback;
        if (next == feedback) return;
        if (feedback != null) feedback.LogShown -= Record;
        feedback = next;
        if (feedback != null) feedback.LogShown += Record;
    }

    private bool VisualCombat => game.State.CurrentPhase == TurnPhase.Combat &&
        session.TableFeedback != null && session.TableFeedback.HandlesCombat(game);

    private static string Owner(PlayerSide side) => side == PlayerSide.Me ? "내" : "상대";
    private void Attack(PlayerSide side, int lane) { if (!VisualCombat) Record($"{Owner(side)} {lane + 1}번 칸 공격"); }
    private void Hit(PlayerSide side, int lane) { if (!VisualCombat) Record($"{Owner(side)} {lane + 1}번 칸 하수인 피해"); }
    private void FaceHit(PlayerSide side) { if (!VisualCombat) Record($"{Owner(side)} 영웅 피해"); }
    private void Spell(PlayerSide side, CardData card) => Record($"{Owner(side)} {card.cardName} 사용");
    private void Fatigue(PlayerSide side, int damage) => AfterCombat($"{Owner(side)} 덱 소진 · 탈진 피해 {damage}");
    private void TurnChanged(PlayerSide side) => AfterCombat(side == PlayerSide.Me ? "내 턴 시작" : "상대 턴 시작");
    private void Draw(PlayerSide side, int count) { if (side == PlayerSide.Me) AfterCombat($"카드 {count}장 뽑기"); }
    private void GameOver(PlayerSide? winner) => AfterCombat(winner == null ? "무승부" : winner == PlayerSide.Me ? "승리" : "패배");

    private void AfterCombat(string line)
    {
        if (session.CombatPlaying) deferred.Add(line);
        else Record(line);
    }

    private void UnbindGame()
    {
        if (game == null) return;
        game.State.OnTurnChanged -= TurnChanged;
        game.OnMinionAttacked -= Attack;
        game.OnMinionHit -= Hit;
        game.OnFaceHit -= FaceHit;
        game.OnSpellCast -= Spell;
        game.OnDrawRequested -= Draw;
        game.OnGameOver -= GameOver;
        game = null;
    }

    private void OnDisable()
    {
        if (multiplayer != null) multiplayer.OnLog -= Record;
        VRGameSession.PhysicalFatigueApplied -= Fatigue;
        if (feedback != null) feedback.LogShown -= Record;
        feedback = null;
        UnbindGame();
    }
}
