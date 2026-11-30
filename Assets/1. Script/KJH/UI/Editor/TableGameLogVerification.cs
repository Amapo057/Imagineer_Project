using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace KJH.UI
{
    [InitializeOnLoad]
    public static class TableGameLogVerification
    {
        const string Key = "KJH.TableGameLogVerification";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static TableGameLogVerification() => EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
                EditorApplication.delayCall += Run;
        };

        public static void Begin()
        {
            VerifySceneWiring();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var xr = UnityEngine.XR.Management.XRGeneralSettings.Instance;
            if (xr != null) xr.InitManagerOnStart = false; // Fixture only; never save project settings.
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        static object Get(object value, string name) => value.GetType().GetField(name, Private).GetValue(value);
        static void Set(object value, string name, object data) => value.GetType().GetField(name, Private).SetValue(value, data);
        static void Call(object value, string name, params object[] args) => value.GetType().GetMethod(name, Private).Invoke(value, args);

        static void Run()
        {
            GameObject root = null;
            GameNetworkManager network = null;
            int code = 0;
            try
            {
                network = GameNetworkManager.Instance;
                network.EnableDeveloperMode();
                VRGameSession.ResetGame();
                root = new GameObject("GameManager");
                root.SetActive(false);
                var flow = root.AddComponent<ProductionGameController>();
                flow.Database = AssetDatabase.LoadAssetAtPath<CardDatabase>("Assets/2. Data/Card/CardDatabase.asset");
                var canvasObject = new GameObject("Fixture Table Canvas", typeof(RectTransform), typeof(Canvas));
                canvasObject.transform.SetParent(root.transform, false);
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var canvas = (RectTransform)canvasObject.transform;
                canvas.sizeDelta = new Vector2(600, 400);
                canvas.localScale = Vector3.one * 0.001f;
                var buttonObject = new GameObject("Fixture Turn Button", typeof(RectTransform), typeof(Image), typeof(Button));
                buttonObject.transform.SetParent(canvas, false);
                var button = buttonObject.GetComponent<Button>();
                button.targetGraphic = buttonObject.GetComponent<Image>();
                var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                label.transform.SetParent(buttonObject.transform, false);
                label.GetComponent<TextMeshProUGUI>().font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Fonts/NotoSansKR SDF.asset");
                var log = root.AddComponent<TableGameLog>();
                Set(log, "session", flow); Set(log, "tableCanvas", canvas); Set(log, "buttonTemplate", button);
                root.SetActive(true);
                flow.Initialize();
                Call(flow, "OnStarted", PlayerSide.Me);
                Call(log, "Initialize");
                VerifyNotices(log);
                VerifyHistory(log);
                VerifySubscriptionsAndReset(log);
                VerifyDeferredTurn(log, flow);
                CombatFeedbackVerification.Run();
                Preview(log, canvas);
                Debug.Log("TABLE_GAME_LOG_VERIFICATION_PASS: two-second expiry, new-event deadline, manual history toggle, 30-line cap, unsubscribe/reset, deferred turn, combat damage");
            }
            catch (Exception error)
            {
                code = 1;
                Debug.LogException(error);
            }
            finally
            {
                SessionState.SetBool(Key, false);
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                if (network != null) UnityEngine.Object.DestroyImmediate(network.gameObject);
                EditorApplication.Exit(code);
            }
        }

        static void VerifySceneWiring()
        {
            EditorSceneManager.OpenScene(ProductionGameBuilder.ScenePath);
            var log = UnityEngine.Object.FindFirstObjectByType<TableGameLog>();
            Check(log != null && log.enabled && log.gameObject.activeInHierarchy,
                "Actual gameplay scene is missing an active table-log component");
            var serialized = new SerializedObject(log);
            foreach (string field in new[] { "session", "tableCanvas", "buttonTemplate" })
                Check(serialized.FindProperty(field).objectReferenceValue != null, "Table-log scene reference is missing: " + field);
            var canvas = (RectTransform)serialized.FindProperty("tableCanvas").objectReferenceValue;
            var button = (Button)serialized.FindProperty("buttonTemplate").objectReferenceValue;
            Check(canvas.GetComponent<Canvas>().renderMode == RenderMode.WorldSpace && button.transform.IsChildOf(canvas),
                "Table log must use the existing world-space interaction canvas and button template");
            Debug.Log("TABLE_LOG_SCENE_WIRING_PASS: active component and existing world-space canvas/button references");
        }

        static void Preview(TableGameLog log, RectTransform canvas)
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-tableLogPreviewDir");
            if (index < 0) return;
            Check(index + 1 < args.Length, "-tableLogPreviewDir needs an output directory");
            string output = System.IO.Path.GetFullPath(args[index + 1]);
            System.IO.Directory.CreateDirectory(output);
            VRGameSession.ResetGame();
            Call(log, "Update");
            canvas.sizeDelta = new Vector2(800, 500);
            canvas.localScale = Vector3.one * 0.002f;
            ((Button)Get(log, "buttonTemplate")).gameObject.SetActive(false);
            var label = ((Button)Get(log, "toggle")).GetComponentInChildren<TMP_Text>(true);
            label.fontSize = 12;
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            log.Record("내 1번 칸 올라프 배치");
            log.Record("올라프 → 문도 -2 · 올라프 -1");
            log.Record("내 턴 시작 · 카드 1장 뽑기");
            var cameraObject = new GameObject("Table log preview camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = new Vector3(0, 0, -2);
            camera.orthographic = true; camera.orthographicSize = 0.52f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.13f, 0.17f);
            var render = new RenderTexture(1400, 900, 24);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = render;
                SavePreview(camera, render, canvas, System.IO.Path.Combine(output, "table-log-notice.png"));
                log.ToggleHistory();
                SavePreview(camera, render, canvas, System.IO.Path.Combine(output, "table-log-history.png"));
                Debug.Log("TABLE_LOG_PREVIEWS_SAVED: " + output);
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                render.Release();
                UnityEngine.Object.DestroyImmediate(render);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        static void SavePreview(Camera camera, RenderTexture render, RectTransform canvas, string path)
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(canvas);
            foreach (var text in canvas.GetComponentsInChildren<TMP_Text>()) text.ForceMeshUpdate();
            camera.Render();
            RenderTexture.active = render;
            var image = new Texture2D(render.width, render.height, TextureFormat.RGB24, false);
            try
            {
                image.ReadPixels(new Rect(0, 0, render.width, render.height), 0, 0);
                image.Apply();
                System.IO.File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        static void VerifyNotices(TableGameLog log)
        {
            var notice = (GameObject)Get(log, "notice");
            log.Record("First event");
            float until = (float)Get(log, "noticeUntil");
            Check(notice.activeSelf, "New event did not show its table notice");
            Call(log, "UpdateNotice", until - 0.001f);
            Check(notice.activeSelf, "Notice expired before two seconds");
            Call(log, "UpdateNotice", until);
            Check(!notice.activeSelf, "Notice did not expire at two seconds");
            log.Record("Second event");
            float next = (float)Get(log, "noticeUntil");
            Check(notice.activeSelf && Mathf.Abs(next - (Time.unscaledTime + 2f)) < 0.001f,
                "New event did not receive a fresh two-second lifetime");
            Call(log, "UpdateNotice", next + 1f);
            Check(!notice.activeSelf, "Second event did not expire");
        }

        static void VerifyHistory(TableGameLog log)
        {
            var button = (Button)Get(log, "toggle");
            var history = (GameObject)Get(log, "history");
            Check(!history.activeSelf, "History should start closed");
            button.onClick.Invoke();
            Check(history.activeSelf, "One click failed to open history");
            Call(log, "UpdateNotice", Time.unscaledTime + 100f);
            Check(history.activeSelf, "The notice timer closed manually opened history");
            button.onClick.Invoke();
            Check(!history.activeSelf, "Second click failed to close history");
            for (int i = 0; i < 40; i++) log.Record("History event " + i);
            var lines = (List<string>)Get(log, "lines");
            Check(lines.Count == 30 && lines[0] == "History event 39" && lines[29] == "History event 10",
                "History must retain the latest 30 lines in newest-first order");
        }

        static void VerifySubscriptionsAndReset(TableGameLog log)
        {
            var oldGame = VRGameSession.Game;
            var lines = (List<string>)Get(log, "lines");
            int count = lines.Count;
            string latest = lines[0];
            log.enabled = false;
            oldGame.DrawCards(PlayerSide.Me, 1);
            Check(lines.Count == count && lines[0] == latest, "Disabled log still received game events");
            var current = typeof(TableGameLog).GetProperty("Current", BindingFlags.Static | BindingFlags.NonPublic);
            Check(current.GetValue(null) == null, "Disabled log retained its current-instance reference");
            log.enabled = true;
            Call(log, "Update");
            log.Record("Before rematch");
            VRGameSession.ResetGame();
            Call(log, "Update");
            Check(lines.Count == 0 && !((GameObject)Get(log, "history")).activeSelf &&
                !((GameObject)Get(log, "notice")).activeSelf, "Rematch retained old history or visible notices");
        }

        static void VerifyDeferredTurn(TableGameLog log, ProductionGameController flow)
        {
            var feedback = flow.gameObject.AddComponent<ProductionTableFeedback>();
            feedback.Build(flow, null);
            Call(log, "BindFeedback");
            var strikeType = typeof(ProductionTableFeedback).GetNestedType("Strike", BindingFlags.NonPublic);
            var strikes = (IList)Get(feedback, "strikes");
            strikes.Add(Activator.CreateInstance(strikeType, true));
            Check(flow.CombatPlaying, "Fixture did not simulate queued combat presentation");
            flow.Game.EndTurn();
            Check(((List<string>)Get(log, "deferred")).Count > 0 && ((List<string>)Get(log, "lines")).Count == 0,
                "Turn notice appeared before combat presentation finished");
            strikes.Clear();
            Call(log, "Update");
            Check(((List<string>)Get(log, "deferred")).Count == 0 && ((List<string>)Get(log, "lines")).Count > 0,
                "Deferred turn notice was lost after combat presentation");
        }
    }
}
