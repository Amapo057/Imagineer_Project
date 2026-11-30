using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem.UI;

namespace KJH.UI
{
    [DefaultExecutionOrder(-500)]
    public sealed class TableFeedbackPcTest : MonoBehaviour
    {
        [SerializeField] ProductionGameController session;
        [SerializeField] TableGameLog tableLog;
        [SerializeField] TMP_Text[] slotLabels;
        [SerializeField] TMP_Text[] heroLabels;
        [SerializeField] TMP_Text[] facingLabels;
        [SerializeField] Camera viewCamera;
        [SerializeField] CardData attackerCard;
        [SerializeField] CardData defenderCard;
        [SerializeField] CardData[] availableCards;

        Font controlsFont;
        Vector2 controlsScroll;
        bool preparing;
        string status = "테스트 준비 중";

        void Awake()
        {
            GameNetworkManager.Instance.EnableDeveloperMode();
            controlsFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Arial" }, 15);
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
                if (renderer.name == "TableSurface" || renderer.name == "SlotPad")
                    ColorRenderer(renderer, new Color(0.12f, 0.17f, 0.23f));
            var input = FindFirstObjectByType<InputSystemUIInputModule>();
            if (input != null && input.actionsAsset == null) input.AssignDefaultActions();
        }

        static void ColorRenderer(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            var properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties);
            properties.SetColor("_BaseColor", color); properties.SetColor("_Color", color);
            renderer.SetPropertyBlock(properties);
        }

        IEnumerator Start()
        {
            yield return null; // The production session and table UI finish their normal Start first.
            if (!ModelsReady)
            {
                status = "실제 모델 연결이 없습니다. 최신 3. Model을 받은 뒤 테스트 씬을 다시 생성해 주세요.";
                Debug.LogError(status, this);
                yield break;
            }
            ShowSelectedCards();
            status = "실제 하수인과 체력 기물입니다. 왼쪽 버튼으로 테스트하세요.";
            tableLog.Record("실제 모델 PC 로그·피해 테스트 준비 완료");
        }

        bool ModelsReady => attackerCard != null && defenderCard != null &&
            attackerCard.hologramPrefab != null && defenderCard.hologramPrefab != null;

        void ShowSelectedCards()
        {
            ResetBoard(PlayerSide.Me);
            session.Game.Board.me.lanes[0] = new CardInstance(attackerCard, PlayerSide.Me);
            session.Game.Board.opponent.lanes[0] = new CardInstance(defenderCard, PlayerSide.Opponent);
        }

        void ResetBoard(PlayerSide actingSide)
        {
            var first = actingSide == PlayerSide.Me ? PlayerSide.Opponent : PlayerSide.Me;
            VRGameSession.ApplyNetworkFirstPlayer(first);
            session.Game.EndTurn(); // Skip the first global turn using the actual game rule.
            session.TableFeedback?.BindGame();
        }

        IEnumerator Combat(int scenario)
        {
            preparing = true;
            ResetBoard(scenario == 1 ? PlayerSide.Opponent : PlayerSide.Me);
            if (scenario == 0)
            {
                session.Game.Board.me.lanes[0] = new CardInstance(attackerCard, PlayerSide.Me);
                session.Game.Board.opponent.lanes[0] = new CardInstance(defenderCard, PlayerSide.Opponent);
                status = $"{attackerCard.cardName} ↔ {defenderCard.cardName}: -{defenderCard.attack} / -{attackerCard.attack}";
            }
            else
            {
                var side = scenario == 1 ? PlayerSide.Opponent : PlayerSide.Me;
                session.Game.Board.GetBoard(side).lanes[1] = new CardInstance(attackerCard, side);
                status = (scenario == 1 ? "내" : "상대") + $" 영웅의 실제 체력 기물 위에 -{attackerCard.attack} 표시";
            }
            tableLog.Record("테스트 전투 준비");
            yield return null;
            session.TableFeedback.BindGame();
            session.Game.EndTurn(); // Avoid the developer multiplayer auto-pass; combat itself is unchanged.
            preparing = false;
        }

        public void TriggerMinionCombat() { if (CanRun) StartCoroutine(Combat(0)); }
        public void TriggerMyHeroDamage() { if (CanRun) StartCoroutine(Combat(1)); }
        public void TriggerOpponentHeroDamage() { if (CanRun) StartCoroutine(Combat(2)); }
        public void ShowLogSample() => tableLog.Record("카드 배치 완료 · 이 알림은 2초 후 사라집니다.");
        bool CanRun => ModelsReady && session.Ready && !preparing && !session.CombatPlaying;
        public void ResetTest()
        {
            if (!CanRun) return;
            ShowSelectedCards();
            tableLog.Record("테스트 초기화 완료");
            status = "양쪽 영웅 체력과 선택한 실제 하수인을 초기화했습니다.";
        }

        void NextCard(bool attacking, int direction)
        {
            if (!CanRun || availableCards == null || availableCards.Length == 0) return;
            var selected = attacking ? attackerCard : defenderCard;
            int index = System.Array.IndexOf(availableCards, selected);
            index = (index + direction + availableCards.Length) % availableCards.Length;
            if (attacking) attackerCard = availableCards[index];
            else defenderCard = availableCards[index];
            ShowSelectedCards();
            status = "선택한 카드의 실제 수치와 모델로 테스트합니다.";
        }

        void Update()
        {
            if (!session.Ready) return;
            var feedback = session.TableFeedback;
            for (int side = 0; side < 2; side++)
            {
                var owner = (PlayerSide)side;
                if (heroLabels[side] != null)
                    heroLabels[side].text = (side == 0 ? "내 영웅" : "상대 영웅") + "\n체력 " +
                        (feedback?.DisplayedHeroHealth(owner) ?? session.Game.Board.GetBoard(owner).HeroHealth);
                for (int lane = 0; lane < GameRules.LaneCount; lane++)
                {
                    var label = slotLabels[side * GameRules.LaneCount + lane];
                    var card = feedback != null ? feedback.DisplayedCard(owner, lane) : session.Game.Board.GetBoard(owner).lanes[lane];
                    string title = (side == 0 ? "내 " : "상대 ") + (lane + 1) + "번";
                    if (card == null) label.text = title + "\n빈 칸";
                    else
                    {
                        int attack = card.currentAttack, health = card.currentHealth;
                        feedback?.DisplayedStats(owner, lane, card, out attack, out health);
                        label.text = title + "\n공격 " + attack + " / 체력 " + health;
                    }
                }
            }
            foreach (var label in facingLabels)
                if (label != null) label.transform.rotation = viewCamera.transform.rotation;
        }

        void OnGUI()
        {
            var labelStyle = new GUIStyle(GUI.skin.label) { font = controlsFont, fontSize = 14, wordWrap = true };
            var buttonStyle = new GUIStyle(GUI.skin.button) { font = controlsFont, fontSize = 14 };
            GUILayout.BeginArea(new Rect(12, 12, 250, Screen.height - 24), GUI.skin.box);
            controlsScroll = GUILayout.BeginScrollView(controlsScroll);
            GUILayout.Label("PC 로그·피해 테스트", new GUIStyle(labelStyle) { fontSize = 20, fontStyle = FontStyle.Bold });
            GUILayout.Label("Quest 없이 실제 하수인·체력 기물과\n로그·피해·공격 모션을 확인합니다.", labelStyle);
            GUILayout.Space(12);
            GUI.enabled = CanRun;
            GUILayout.Label(attackerCard != null ? $"내 카드: {attackerCard.cardName} {attackerCard.attack}/{attackerCard.health}" : "내 카드 미연결", labelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ 이전", buttonStyle)) NextCard(true, -1);
            if (GUILayout.Button("다음 ▶", buttonStyle)) NextCard(true, 1);
            GUILayout.EndHorizontal();
            GUILayout.Label(defenderCard != null ? $"상대 카드: {defenderCard.cardName} {defenderCard.attack}/{defenderCard.health}" : "상대 카드 미연결", labelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("◀ 이전", buttonStyle)) NextCard(false, -1);
            if (GUILayout.Button("다음 ▶", buttonStyle)) NextCard(false, 1);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("선택 하수인 전투", buttonStyle, GUILayout.Height(42))) TriggerMinionCombat();
            int damage = attackerCard != null ? attackerCard.attack : 0;
            if (GUILayout.Button($"내 영웅 피해 -{damage}", buttonStyle, GUILayout.Height(42))) TriggerMyHeroDamage();
            if (GUILayout.Button($"상대 영웅 피해 -{damage}", buttonStyle, GUILayout.Height(42))) TriggerOpponentHeroDamage();
            if (GUILayout.Button("2초 로그 샘플", buttonStyle, GUILayout.Height(38))) ShowLogSample();
            if (GUILayout.Button("로그 기록 열기 / 닫기", buttonStyle, GUILayout.Height(38))) tableLog.ToggleHistory();
            if (GUILayout.Button("테스트 초기화", buttonStyle, GUILayout.Height(38))) ResetTest();
            GUI.enabled = true;
            GUILayout.Space(12);
            GUILayout.Label(session.CombatPlaying ? "상태: 전투 연출 중" : preparing ? "상태: 전투 준비" : "상태: 대기", labelStyle);
            GUILayout.Label(status, labelStyle);
            GUILayout.Space(12);
            GUILayout.Label("양쪽 기물: 실제 게임의 영웅 체력 표시\n테이블 왼쪽 ‘로그’: 실제 클릭 버튼\n기록 창은 다시 누를 때까지 유지됩니다.", labelStyle);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void OnDestroy()
        {
            if (controlsFont != null) Destroy(controlsFont);
        }
    }
}
