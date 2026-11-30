using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace KJH.UI
{
    [InitializeOnLoad]
    public static class TableFeedbackPcTestBuilder
    {
        public const string ScenePath = "Assets/1. Script/KJH/UI/Scenes/TableFeedbackPcTest.unity";
        const string XrKey = "KJH.PcFeedback.XrTemporarilyDisabled";
        const string XrOriginal = "KJH.PcFeedback.OriginalXrStartup";

        static TableFeedbackPcTestBuilder()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode &&
                    UnityEngine.SceneManagement.SceneManager.GetActiveScene().path == ScenePath)
                    PrepareXr();
                if (state == PlayModeStateChange.EnteredEditMode) RestoreXr();
            };
            EditorSceneManager.activeSceneChangedInEditMode += (previous, next) =>
            {
                if (next.path != ScenePath) RestoreXr();
            };
            EditorApplication.quitting += RestoreXr;
        }

        static void PrepareXr()
        {
            var xr = UnityEngine.XR.Management.XRGeneralSettings.Instance;
            if (xr == null) return;
            if (!SessionState.GetBool(XrKey, false))
            {
                SessionState.SetBool(XrOriginal, xr.InitManagerOnStart);
                SessionState.SetBool(XrKey, true);
            }
            xr.InitManagerOnStart = false;
        }

        static void RestoreXr()
        {
            if (!SessionState.GetBool(XrKey, false)) return;
            var xr = UnityEngine.XR.Management.XRGeneralSettings.Instance;
            if (xr != null) xr.InitManagerOnStart = SessionState.GetBool(XrOriginal, true);
            SessionState.SetBool(XrKey, false);
        }

        [MenuItem("Imagineer/테스트/PC 로그·피해 테스트 열기")]
        public static void Open()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            OpenCurrentScene();
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            Debug.Log("PC 테스트 씬을 열었습니다. Play를 누르고 왼쪽의 테스트 버튼을 사용하세요.");
        }

        [MenuItem("Imagineer/테스트/PC 로그·피해 테스트 실행")]
        public static void OpenAndPlay()
        {
            if (EditorApplication.isPlaying) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            OpenCurrentScene();
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            EditorApplication.EnterPlaymode();
        }

        static void OpenCurrentScene()
        {
            // Older generated scenes used temporary primitives and lack real card references.
            if (File.Exists(ScenePath) && File.ReadAllText(ScenePath).Contains("attackerCard:"))
                EditorSceneManager.OpenScene(ScenePath);
            else Build();
        }

        [MenuItem("Imagineer/테스트/실제 모델 PC 테스트 씬 다시 만들기")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/NotoSansKR SDF.asset");
            var root = new GameObject("PC Log and Damage Test");
            var test = root.AddComponent<TableFeedbackPcTest>();
            var flowObject = new GameObject("Local Production Session");
            flowObject.transform.SetParent(root.transform, false);
            var flow = flowObject.AddComponent<ProductionGameController>();
            flow.Database = AssetDatabase.LoadAssetAtPath<CardDatabase>("Assets/2. Data/Card/CardDatabase.asset");
            if (flow.Database == null) throw new System.InvalidOperationException("실제 카드 데이터베이스가 없습니다.");
            var cards = flow.Database.allCards.Where(card => card != null && card.cardType == CardType.Unit &&
                card.hologramPrefab != null).OrderBy(card => card.cardId).ToArray();
            var attacker = cards.Where(card => card.attack == 3 && card.health > 2).OrderBy(card => card.cost).FirstOrDefault();
            var defender = cards.Where(card => card.attack == 2 && card.health > 3).OrderBy(card => card.cost).FirstOrDefault();
            if (attacker == null || defender == null)
                throw new System.InvalidOperationException("실제 하수인 모델이 없습니다. 최신 3. Model 폴더와 .meta를 받은 뒤 다시 생성해 주세요.");
            flow.useExistingSlotVisuals = true;
            flowObject.AddComponent<ProductionTableFeedback>();

            var cameraObject = new GameObject("PC Test Camera", typeof(Camera));
            cameraObject.transform.SetParent(root.transform, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.GetComponent<Camera>();
            camera.transform.position = new Vector3(0, 1.15f, -1.10f);
            camera.transform.LookAt(new Vector3(0, 0, 0.01f));
            camera.orthographic = true; camera.orthographicSize = 0.62f;
            camera.rect = new Rect(0.28f, 0, 0.72f, 1);
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.045f, 0.065f, 0.10f);
            var lightObject = new GameObject("Test Light", typeof(Light));
            lightObject.transform.SetParent(root.transform, false);
            lightObject.transform.rotation = Quaternion.Euler(55, -20, 0);
            lightObject.GetComponent<Light>().type = LightType.Directional;
            var table = GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name = "TableSurface"; table.transform.SetParent(root.transform, false);
            table.transform.localPosition = Vector3.down * 0.025f;
            table.transform.localScale = new Vector3(1.45f, 0.04f, 1.0f);

            var stats = new TMP_Text[8];
            var heroLabels = new TMP_Text[2];
            var facing = new TMP_Text[10];
            for (int side = 0; side < 2; side++)
            {
                float z = side == 0 ? -0.08f : 0.22f;
                for (int lane = 0; lane < 4; lane++)
                {
                    var slot = new GameObject((side == 0 ? "My " : "Opponent ") + "Slot " + (lane + 1));
                    slot.transform.SetParent(root.transform, false);
                    slot.transform.localPosition = new Vector3((lane - 1.5f) * 0.19f, 0.01f, z);
                    if (side == 0)
                    {
                        var local = slot.AddComponent<ProductionCardSlot>();
                        local.session = flow; local.lane = lane; local.modelScale = 0.1f;
                    }
                    else
                    {
                        var opponent = slot.AddComponent<ProductionOpponentView>();
                        opponent.lane = lane; opponent.modelScale = 0.1f;
                    }
                    var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    pad.name = "SlotPad"; pad.transform.SetParent(slot.transform, false);
                    pad.transform.localScale = new Vector3(0.15f, 0.006f, 0.19f);
                    var text = WorldText(slot.transform, "Slot Stats", font,
                        new Vector3(0, 0.025f, side == 0 ? -0.12f : 0.11f), 0.17f);
                    text.text = (side == 0 ? "내 " : "상대 ") + (lane + 1) + "번\n빈 칸";
                    stats[side * 4 + lane] = text;
                    facing[side * 4 + lane] = text;
                }
                var heroText = WorldText(root.transform, "Hero Label " + side, font,
                    new Vector3(side == 0 ? -0.57f : 0.57f, 0.08f, side == 0 ? -0.22f : 0.08f), 0.17f);
                heroText.color = side == 0 ? new Color(0.4f, 0.75f, 1f) : new Color(1f, 0.55f, 0.4f);
                heroText.text = side == 0 ? "내 영웅\n체력 25" : "상대 영웅\n체력 25";
                heroLabels[side] = heroText; facing[8 + side] = heroText;
            }

            var main = EditorSceneManager.OpenScene(ProductionGameBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
                var heroes = main.GetRootGameObjects().SelectMany(item => item.GetComponentsInChildren<HeroHealthCrystal>(true)).ToArray();
                for (int side = 0; side < 2; side++)
                {
                    var source = heroes.SingleOrDefault(hero => hero.Side == (PlayerSide)side);
                    if (source == null) throw new System.InvalidOperationException("실제 게임의 체력 기물이 없습니다: " + side);
                    CloneHero(source, root.transform, new Vector3(side == 0 ? -0.57f : 0.57f, 0.01f, side == 0 ? -0.08f : 0.22f));
                }
            }
            finally
            {
                // The main scene is a read-only source; only the new PC scene is saved below.
                EditorSceneManager.CloseScene(main, true);
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            }

            var canvasObject = new GameObject("PC Table UI", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(root.transform, false);
            var canvasRect = (RectTransform)canvasObject.transform;
            canvasRect.localPosition = new Vector3(0, 0.015f, -0.20f);
            canvasRect.localRotation = Quaternion.Euler(90, 0, 0);
            canvasRect.localScale = Vector3.one * 0.002f;
            canvasRect.sizeDelta = new Vector2(600, 400);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            var template = new GameObject("Button Template", typeof(RectTransform), typeof(Image), typeof(Button));
            template.transform.SetParent(canvasRect, false);
            ((RectTransform)template.transform).anchoredPosition = new Vector2(1000, 1000);
            ((RectTransform)template.transform).sizeDelta = new Vector2(65, 30);
            var button = template.GetComponent<Button>(); button.targetGraphic = template.GetComponent<Image>();
            template.GetComponent<Image>().color = new Color(0.18f, 0.35f, 0.55f);
            var labelObject = new GameObject("Button Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObject.transform.SetParent(template.transform, false);
            var label = labelObject.GetComponent<TextMeshProUGUI>();
            label.font = font; label.fontSize = 11; label.text = "로그"; label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            var log = flowObject.AddComponent<TableGameLog>();
            var logSettings = new SerializedObject(log);
            logSettings.FindProperty("session").objectReferenceValue = flow;
            logSettings.FindProperty("tableCanvas").objectReferenceValue = canvasRect;
            logSettings.FindProperty("buttonTemplate").objectReferenceValue = button;
            logSettings.ApplyModifiedPropertiesWithoutUndo();
            var events = new GameObject("PC Mouse Events", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.transform.SetParent(root.transform, false);

            var settings = new SerializedObject(test);
            settings.FindProperty("session").objectReferenceValue = flow;
            settings.FindProperty("tableLog").objectReferenceValue = log;
            settings.FindProperty("viewCamera").objectReferenceValue = camera;
            settings.FindProperty("attackerCard").objectReferenceValue = attacker;
            settings.FindProperty("defenderCard").objectReferenceValue = defender;
            var available = settings.FindProperty("availableCards");
            available.arraySize = cards.Length;
            for (int i = 0; i < cards.Length; i++) available.GetArrayElementAtIndex(i).objectReferenceValue = cards[i];
            SetArray(settings.FindProperty("slotLabels"), stats);
            SetArray(settings.FindProperty("heroLabels"), heroLabels);
            SetArray(settings.FindProperty("facingLabels"), facing);
            settings.ApplyModifiedPropertiesWithoutUndo();
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log("PC_TABLE_FEEDBACK_TEST_SCENE_READY: " + ScenePath);
        }

        static void CloneHero(HeroHealthCrystal source, Transform parent, Vector3 position)
        {
            var sourceSettings = new SerializedObject(source);
            foreach (string field in new[] { "inside", "outside", "brokenOutside" })
                if (sourceSettings.FindProperty(field).objectReferenceValue == null)
                    throw new System.InvalidOperationException("체력 기물 모델 원본이 누락되었습니다: " + source.name + "/" + field);
            var clone = UnityEngine.Object.Instantiate(source.gameObject, parent, false);
            clone.name = source.name + " (PC Test)";
            clone.transform.localPosition = position;
            clone.SetActive(true);
            var settings = new SerializedObject(clone.GetComponent<HeroHealthCrystal>());
            var renderer = (MeshRenderer)settings.FindProperty("outside").objectReferenceValue;
            clone.transform.position += Vector3.up * (0.01f - renderer.bounds.min.y);
            var particles = settings.FindProperty("breakParticles").objectReferenceValue as ParticleSystem;
            if (particles != null && particles.gameObject.scene != clone.scene)
            {
                var template = UnityEngine.Object.Instantiate(particles, parent, false);
                template.name = "Hero break particles template " + source.Side;
                template.gameObject.SetActive(false);
                settings.FindProperty("breakParticles").objectReferenceValue = template;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static TextMeshPro WorldText(Transform parent, string name, TMP_FontAsset font, Vector3 position, float size)
        {
            var go = new GameObject(name, typeof(TextMeshPro));
            go.transform.SetParent(parent, false); go.transform.localPosition = position;
            var text = go.GetComponent<TextMeshPro>();
            text.font = font; text.fontSize = size; text.alignment = TextAlignmentOptions.Center;
            text.rectTransform.sizeDelta = new Vector2(0.20f, 0.08f);
            return text;
        }

        static void SetArray(SerializedProperty target, TMP_Text[] values)
        {
            target.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) target.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
