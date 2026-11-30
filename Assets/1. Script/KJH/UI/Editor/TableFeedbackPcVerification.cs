using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace KJH.UI
{
    [InitializeOnLoad]
    public static class TableFeedbackPcVerification
    {
        const string Key = "KJH.PcFeedbackVerification";
        const string BatchKey = Key + ".Batch";
        const string PendingKey = Key + ".PendingInteractive";
        const string DirectoryKey = Key + ".PreviewDirectory";
        static int stage;
        static double deadline;
        static TableFeedbackPcTest test;

        static TableFeedbackPcVerification()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(PendingKey, false))
                {
                    SessionState.SetBool(PendingKey, false);
                    EditorApplication.delayCall += RunInteractive;
                }
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                test = null;
                stage = 0;
                deadline = EditorApplication.timeSinceStartup + 15;
                EditorApplication.update -= Tick; EditorApplication.update += Tick;
            };
        }

        public static void Begin()
        {
            BeginRun(batch: true);
        }

        [MenuItem("Imagineer/테스트/PC 로그·피해 자동 검증")]
        public static void RunInteractive()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SessionState.SetBool(Key, false);
                EditorApplication.update -= Tick;
                SessionState.SetBool(PendingKey, true);
                EditorApplication.ExitPlaymode();
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BeginRun(batch: false);
        }

        static void BeginRun(bool batch)
        {
            try
            {
                SessionState.SetBool(BatchKey, batch);
                string[] args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-pcPreviewDir");
                string directory = index >= 0 && index + 1 < args.Length ? args[index + 1] :
                    batch ? "" : Path.Combine(Directory.GetParent(Application.dataPath).Parent.FullName,
                        "Imagineer_Verification", "PcFeedback");
                SessionState.SetString(DirectoryKey, directory);
                TableFeedbackPcTestBuilder.Build();
                SessionState.SetBool(Key, true);
                EditorApplication.ExecuteMenuItem("Window/General/Game");
                EditorApplication.EnterPlaymode();
            }
            catch (Exception error) { Debug.LogException(error); Finish(1); }
        }

        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        static TextMeshPro[] Numbers() => UnityEngine.Object.FindObjectsByType<TextMeshPro>(FindObjectsSortMode.None)
            .Where(text => text.text.StartsWith("-")).ToArray();

        static void Tick()
        {
            try
            {
                Check(EditorApplication.timeSinceStartup < deadline, "PC feedback scenario timed out at step " + stage);
                var flow = ProductionGameController.Current;
                if (flow == null || !flow.Ready || Time.timeSinceLevelLoad < 0.5f) return;
                if (test == null) test = UnityEngine.Object.FindFirstObjectByType<TableFeedbackPcTest>();
                Check(test != null, "PC test controls are missing");
                var numbers = Numbers();
                switch (stage)
                {
                    case 0:
                        VerifyActualModels(flow);
                        test.TriggerMinionCombat();
                        Next();
                        break;
                    case 1:
                        if (!numbers.Any(p => p.text == "-2") || !numbers.Any(p => p.text == "-3")) return;
                        Capture("pc-minion-damage.png");
                        Next();
                        break;
                    case 2:
                        if (flow.CombatPlaying || numbers.Length > 0) return;
                        test.TriggerMyHeroDamage();
                        Next();
                        break;
                    case 3:
                        if (!CheckHero(numbers, PlayerSide.Me)) return;
                        Capture("pc-my-hero-damage.png");
                        Next();
                        break;
                    case 4:
                        if (flow.CombatPlaying || numbers.Length > 0) return;
                        test.TriggerOpponentHeroDamage();
                        Next();
                        break;
                    case 5:
                        if (!CheckHero(numbers, PlayerSide.Opponent)) return;
                        Capture("pc-opponent-hero-damage.png");
                        Next();
                        break;
                    case 6:
                        if (flow.CombatPlaying || numbers.Length > 0) return;
                        test.ShowLogSample();
                        Debug.Log("PC_FEEDBACK_VERIFICATION_PASS: imported card/model references, animated minion meshes, imported hero crystals, mutual damage -2/-3, hero popup positions, log controls");
                        Finish(0);
                        break;
                }
            }
            catch (Exception error) { Debug.LogException(error); Finish(1); }
        }

        static void Next() { stage++; deadline = EditorApplication.timeSinceStartup + 10; }

        static void VerifyActualModels(ProductionGameController flow)
        {
            var settings = new SerializedObject(test);
            foreach (string property in new[] { "attackerCard", "defenderCard" })
            {
                var card = settings.FindProperty(property).objectReferenceValue as CardData;
                Check(card != null && AssetDatabase.Contains(card), "PC test must use a saved real card: " + property);
                Check(card.hologramPrefab != null && AssetDatabase.Contains(card.hologramPrefab) &&
                    HasImportedMesh(card.hologramPrefab), "Card model is missing or replaced with a primitive: " + card.cardName);
            }
            var own = UnityEngine.Object.FindObjectsByType<ProductionCardSlot>(FindObjectsSortMode.None).Single(slot => slot.lane == 0);
            var opponent = UnityEngine.Object.FindObjectsByType<ProductionOpponentView>(FindObjectsSortMode.None).Single(slot => slot.lane == 0);
            foreach (var slot in new[] { own.gameObject, opponent.gameObject })
                Check(HasImportedMesh(slot) && slot.GetComponentInChildren<Animator>(true) != null &&
                    slot.GetComponentInChildren<KJH.Characters.CharacterMotion>(true) != null,
                    "Live minion must instantiate its actual imported model and motion component: " + slot.name);
            foreach (var crystal in UnityEngine.Object.FindObjectsByType<HeroHealthCrystal>(FindObjectsSortMode.None))
            {
                var crystalSettings = new SerializedObject(crystal);
                foreach (string field in new[] { "inside", "outside", "brokenOutside" })
                {
                    var value = crystalSettings.FindProperty(field).objectReferenceValue;
                    var go = value is Component component ? component.gameObject : value as GameObject;
                    Check(go != null && HasImportedMesh(go), "Hero crystal must use the real imported mesh: " + crystal.Side + "/" + field);
                }
            }
            Check(UnityEngine.Object.FindObjectsByType<HeroHealthCrystal>(FindObjectsSortMode.None).Length == 2,
                "Both real hero health crystals are required");
            Debug.Log("PC_REAL_MODEL_ASSETS_PASS: actual saved cards/prefabs, live imported minion meshes, both original hero crystals");
        }

        static bool HasImportedMesh(GameObject go)
        {
            var meshes = go.GetComponentsInChildren<MeshFilter>(true).Select(item => item.sharedMesh)
                .Concat(go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(item => item.sharedMesh));
            return meshes.Where(mesh => mesh != null).Any(mesh =>
            {
                string path = AssetDatabase.GetAssetPath(mesh).Replace('\\', '/');
                return path.StartsWith("Assets/3. Model/", StringComparison.OrdinalIgnoreCase) &&
                    (path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase));
            });
        }

        static bool CheckHero(TextMeshPro[] numbers, PlayerSide side)
        {
            var popup = numbers.FirstOrDefault(text => text.text == "-3");
            if (popup == null) return false;
            var crystal = UnityEngine.Object.FindObjectsByType<HeroHealthCrystal>(FindObjectsSortMode.None)
                .Single(item => item.Side == side);
            Check(Vector3.Distance(popup.transform.position, crystal.DamagePopupPosition) < 0.07f,
                side + " damage popup is not above its health crystal");
            Check(VRGameSession.Game.Board.GetBoard(side).HeroHealth == 22,
                side + " hero health did not decrease from 25 to 22");
            return true;
        }

        static void Capture(string filename)
        {
            string directory = SessionState.GetString(DirectoryKey, "");
            if (string.IsNullOrEmpty(directory)) return;
            Directory.CreateDirectory(directory);
            var camera = Camera.main;
            Check(camera != null, "PC test camera is missing");
            var target = new RenderTexture(1400, 900, 24);
            var previous = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            var image = new Texture2D(1400, 900, TextureFormat.RGB24, false);
            try
            {
                Canvas.ForceUpdateCanvases();
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1400, 900), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(directory, filename), image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Key, false);
            if (SessionState.GetBool(BatchKey, false)) EditorApplication.Exit(code);
            else
            {
                string directory = SessionState.GetString(DirectoryKey, "");
                if (code == 0)
                    Debug.Log("PC 자동 검증 완료. 테스트 화면은 계속 실행됩니다. 미리보기: " + directory);
                else Debug.LogError("PC 자동 검증에 실패했습니다. Console을 확인하세요. 테스트 화면은 유지됩니다.");
                EditorApplication.ExecuteMenuItem("Window/General/Game");
            }
        }
    }
}
