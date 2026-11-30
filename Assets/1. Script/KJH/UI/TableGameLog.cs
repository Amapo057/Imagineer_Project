using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KJH.UI
{
    // Presentation only: the table notice expires; manually opened history stays open.
    public sealed class TableGameLog : MonoBehaviour
    {
        [SerializeField] ProductionGameController session;
        [SerializeField] RectTransform tableCanvas;
        [SerializeField] Button buttonTemplate;
        [SerializeField, Min(1)] int maxLines = 30;
        [SerializeField, Min(0.1f)] float noticeSeconds = 2f;

        internal static TableGameLog Current { get; private set; }
        internal TMP_FontAsset Font { get; private set; }
        readonly List<string> lines = new List<string>();
        readonly List<string> deferred = new List<string>();
        sealed class Notice { public string text; public float expires; }
        readonly List<Notice> recent = new List<Notice>();
        GameManager game;
        MultiplayerManager multiplayer;
        ProductionTableFeedback feedback;
        GameObject notice, history;
        TMP_Text noticeText, historyText;
        Button toggle;
        ScrollRect scroll;
        float noticeUntil;
        bool initialized, noticeDirty;

        void Start() => Initialize();

        internal void Initialize()
        {
            if (initialized) return;
            if (session == null || tableCanvas == null || buttonTemplate == null)
            {
                Debug.LogError("테이블 로그의 세션, 테이블 캔버스, 버튼을 연결해 주세요.", this);
                enabled = false;
                return;
            }
            initialized = true;
            Font = buttonTemplate.GetComponentInChildren<TMP_Text>(true)?.font ?? TMP_Settings.defaultFontAsset;
            BuildView();
            Connect();
            BindGame();
            BindFeedback();
        }

        void OnEnable()
        {
            if (!initialized) return;
            Connect();
            if (toggle != null) toggle.gameObject.SetActive(true);
        }

        void Connect()
        {
            Current = this;
            multiplayer = MultiplayerManager.GetOrCreate(session.Database);
            multiplayer.OnLog -= Record;
            multiplayer.OnLog += Record;
            VRGameSession.PhysicalFatigueApplied -= Fatigue;
            VRGameSession.PhysicalFatigueApplied += Fatigue;
        }

        void Update()
        {
            if (!initialized) return;
            BindGame();
            BindFeedback();
            if (!session.CombatPlaying && deferred.Count > 0)
            {
                foreach (string line in deferred) Record(line);
                deferred.Clear();
            }
            UpdateNotice(Time.unscaledTime);
        }

        internal void UpdateNotice(float now)
        {
            for (int i = recent.Count - 1; i >= 0; i--)
                if (now >= recent[i].expires) { recent.RemoveAt(i); noticeDirty = true; }
            if (noticeDirty)
            {
                noticeText.text = string.Join("\n", recent.ConvertAll(item => item.text));
                ((RectTransform)notice.transform).sizeDelta = new Vector2(210,
                    Mathf.Max(48, noticeText.GetPreferredValues(noticeText.text, 194, Mathf.Infinity).y + 16));
                noticeDirty = false;
            }
            bool visible = !history.activeSelf && recent.Count > 0;
            if (notice.activeSelf != visible) notice.SetActive(visible);
        }

        void BindGame()
        {
            if (game == session.Game) return;
            UnbindGame();
            game = session.Game;
            lines.Clear(); deferred.Clear(); recent.Clear();
            noticeUntil = 0;
            notice.SetActive(false); history.SetActive(false);
            historyText.text = "아직 기록이 없습니다.";
            game.State.OnTurnChanged += TurnChanged;
            game.OnMinionAttacked += Attack;
            game.OnMinionHit += Hit;
            game.OnFaceHit += FaceHit;
            game.OnSpellCast += Spell;
            game.OnDrawRequested += Draw;
            game.OnGameOver += GameOver;
        }

        void BindFeedback()
        {
            var next = session.TableFeedback;
            if (next == feedback) return;
            if (feedback != null) feedback.LogShown -= Record;
            feedback = next;
            if (feedback != null) feedback.LogShown += Record;
        }

        bool VisualCombat => game.State.CurrentPhase == TurnPhase.Combat &&
            session.TableFeedback != null && session.TableFeedback.HandlesCombat(game);
        static string Owner(PlayerSide side) => side == PlayerSide.Me ? "내" : "상대";
        void Attack(PlayerSide side, int lane) { if (!VisualCombat) Record($"{Owner(side)} {lane + 1}번 칸 공격"); }
        void Hit(PlayerSide side, int lane) { if (!VisualCombat) Record($"{Owner(side)} {lane + 1}번 칸 하수인 피해"); }
        void FaceHit(PlayerSide side) { if (!VisualCombat) Record($"{Owner(side)} 영웅 피해"); }
        void Spell(PlayerSide side, CardData card) => Record($"{Owner(side)} {card.cardName} 사용");
        void Fatigue(PlayerSide side, int damage) => AfterCombat($"{Owner(side)} 덱 소진 · 탈진 피해 {damage}");
        void TurnChanged(PlayerSide side) => AfterCombat(side == PlayerSide.Me ? "내 턴 시작" : "상대 턴 시작");
        void Draw(PlayerSide side, int count) { if (side == PlayerSide.Me) AfterCombat($"카드 {count}장 뽑기"); }
        void GameOver(PlayerSide? winner) => AfterCombat(winner == null ? "무승부" : winner == PlayerSide.Me ? "승리" : "패배");

        void AfterCombat(string line)
        {
            if (session.CombatPlaying) deferred.Add(line);
            else Record(line);
        }

        public void Record(string line)
        {
            if (!initialized || string.IsNullOrWhiteSpace(line)) return;
            BindGame();
            lines.Insert(0, line);
            if (lines.Count > maxLines) lines.RemoveAt(lines.Count - 1);
            historyText.text = string.Join("\n", lines);
            scroll.verticalNormalizedPosition = 1f;
            noticeUntil = Time.unscaledTime + noticeSeconds;
            recent.Add(new Notice { text = line, expires = noticeUntil });
            if (recent.Count > maxLines) recent.RemoveAt(0);
            noticeDirty = true;
            UpdateNotice(Time.unscaledTime);
        }

        public void ToggleHistory()
        {
            if (!initialized || !isActiveAndEnabled) return;
            history.SetActive(!history.activeSelf);
            UpdateNotice(Time.unscaledTime);
        }

        void BuildView()
        {
            toggle = Instantiate(buttonTemplate, tableCanvas, false);
            toggle.name = "Log Toggle Placeholder";
            toggle.onClick = new Button.ButtonClickedEvent();
            toggle.onClick.AddListener(ToggleHistory);
            var buttonRect = (RectTransform)toggle.transform;
            buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = new Vector2(0.5f, 0.5f);
            buttonRect.localScale = Vector3.one;
            buttonRect.anchoredPosition3D = new Vector3(-145, -60, -1);
            buttonRect.sizeDelta = new Vector2(65, 30);
            var label = toggle.GetComponentInChildren<TMP_Text>(true);
            label.text = "로그";
            label.fontSize = 12;
            label.color = Color.white;
            label.rectTransform.localScale = Vector3.one;
            Stretch(label.rectTransform, 3);
            toggle.targetGraphic.color = new Color(0.12f, 0.18f, 0.25f);

            notice = Panel("Recent Table Log", new Vector2(0, -60), new Vector2(210, 48));
            ((RectTransform)notice.transform).pivot = new Vector2(0.5f, 1f);
            notice.GetComponent<Image>().raycastTarget = false;
            noticeText = Text(notice.transform, "Notice", 10);
            Stretch(noticeText.rectTransform, 8);
            noticeText.alignment = TextAlignmentOptions.MidlineLeft;
            noticeText.raycastTarget = false;
            notice.SetActive(false);

            history = Panel("Table Log History", new Vector2(-195, 42), new Vector2(160, 155));
            var heading = Text(history.transform, "Title", 11);
            heading.text = "전투 기록 · 최신순";
            heading.rectTransform.sizeDelta = new Vector2(148, 18);
            heading.rectTransform.anchoredPosition = new Vector2(0, 65);
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewport.transform.SetParent(history.transform, false);
            viewport.layer = tableCanvas.gameObject.layer;
            var viewportRect = (RectTransform)viewport.transform;
            Stretch(viewportRect, 7);
            viewportRect.offsetMax = new Vector2(-7, -26);
            viewport.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            historyText = Text(viewport.transform, "History", 9);
            var content = historyText.rectTransform;
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1); content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            historyText.alignment = TextAlignmentOptions.TopLeft;
            historyText.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll = history.AddComponent<ScrollRect>();
            scroll.viewport = viewportRect; scroll.content = content;
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped;
            history.SetActive(false);
        }

        GameObject Panel(string name, Vector2 position, Vector2 size)
        {
            var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(tableCanvas, false);
            panel.layer = tableCanvas.gameObject.layer;
            var rect = (RectTransform)panel.transform;
            rect.sizeDelta = size;
            rect.anchoredPosition3D = new Vector3(position.x, position.y, -1);
            panel.GetComponent<Image>().color = new Color(0.025f, 0.04f, 0.065f, 0.92f);
            return panel;
        }

        TMP_Text Text(Transform parent, string name, int size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            go.layer = tableCanvas.gameObject.layer;
            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = Font; text.fontSize = size; text.richText = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            return text;
        }

        static void Stretch(RectTransform rect, float padding)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padding, padding); rect.offsetMax = new Vector2(-padding, -padding);
        }

        void UnbindGame()
        {
            if (game == null) return;
            game.State.OnTurnChanged -= TurnChanged;
            game.OnMinionAttacked -= Attack; game.OnMinionHit -= Hit; game.OnFaceHit -= FaceHit;
            game.OnSpellCast -= Spell; game.OnDrawRequested -= Draw; game.OnGameOver -= GameOver;
            game = null;
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            if (multiplayer != null) multiplayer.OnLog -= Record;
            VRGameSession.PhysicalFatigueApplied -= Fatigue;
            if (feedback != null) feedback.LogShown -= Record;
            feedback = null;
            UnbindGame();
            if (toggle != null) toggle.gameObject.SetActive(false);
            if (notice != null) notice.SetActive(false);
            if (history != null) history.SetActive(false);
        }

        void OnDestroy()
        {
            if (toggle != null) Destroy(toggle.gameObject);
            if (notice != null) Destroy(notice);
            if (history != null) Destroy(history);
        }
    }
}
