using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;

namespace KJH.UI
{
    // Run inside the PC play-mode fixture; no character model or Quest is needed.
    public static class CombatFeedbackVerification
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly Type LaneType = typeof(ProductionTableFeedback).GetNestedType("Lane", BindingFlags.NonPublic);
        static readonly Type StrikeType = typeof(ProductionTableFeedback).GetNestedType("Strike", BindingFlags.NonPublic);
        static void Set(object value, string field, object data) =>
            value.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(value, data);
        static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

        public static void Run()
        {
            Check(Application.isPlaying, "Combat feedback checks require Play mode");
            VerifyExchange(hero: false);
            VerifyExchange(hero: true);
            VerifyExchange(hero: true, heroTarget: PlayerSide.Me);
            Debug.Log("COMBAT_FEEDBACK_VERIFICATION_PASS: deferred impact log, mutual damage, own/opponent crystal popup positions, full hero damage, cleanup");
        }

        static void VerifyExchange(bool hero, PlayerSide heroTarget = PlayerSide.Opponent)
        {
            var root = new GameObject("Combat feedback verification");
            var feedback = root.AddComponent<ProductionTableFeedback>();
            var attacker = ScriptableObject.CreateInstance<CardData>();
            var defender = ScriptableObject.CreateInstance<CardData>();
            attacker.cardName = "Attacker"; attacker.attack = hero ? 7 : 3; attacker.health = 8;
            defender.cardName = "Defender"; defender.attack = 2; defender.health = 7;
            var messages = new List<string>();
            HeroHealthCrystal crystal = null;
            var logEvent = typeof(ProductionTableFeedback).GetEvent("LogShown", Private);
            Action<string> capture = messages.Add;
            logEvent.GetAddMethod(true).Invoke(feedback, new object[] { capture });
            try
            {
                Set(feedback, "game", new GameManager(resourceExhaustionDrawEnabled: false));
                var attackingSide = hero ? (heroTarget == PlayerSide.Me ? PlayerSide.Opponent : PlayerSide.Me) : PlayerSide.Me;
                object attackingLane = NewLane(root.transform, attacker, attackingSide);
                object defendingLane = NewLane(root.transform, hero ? null : defender, hero ? heroTarget : PlayerSide.Opponent);
                object strike = Activator.CreateInstance(StrikeType, true);
                Set(strike, "attacker", attackingLane);
                Set(strike, "defender", defendingLane);
                if (hero)
                {
                    var health = (int[])typeof(ProductionTableFeedback).GetField("heroHealth", Private).GetValue(feedback);
                    health[(int)heroTarget] = 1;
                    Set(strike, "heroHealth", (int?)0);
                    var otherHolder = new GameObject("Opposite-side crystal distractor");
                    otherHolder.transform.SetParent(root.transform, false);
                    otherHolder.transform.position = new Vector3(-2f, 0.5f, 1f);
                    otherHolder.SetActive(false);
                    var otherCrystal = otherHolder.AddComponent<HeroHealthCrystal>();
                    Set(otherCrystal, "side", heroTarget == PlayerSide.Me ? PlayerSide.Opponent : PlayerSide.Me);
                    otherHolder.SetActive(true);
                    var holder = new GameObject("Hero crystal target");
                    holder.transform.SetParent(root.transform, false);
                    holder.transform.position = new Vector3(2f, 0.5f, -1f);
                    holder.SetActive(false);
                    var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    body.transform.SetParent(holder.transform, false);
                    body.transform.localScale = Vector3.one * 0.12f;
                    crystal = holder.AddComponent<HeroHealthCrystal>();
                    Set(crystal, "side", heroTarget);
                    Set(crystal, "inside", body.GetComponent<MeshRenderer>());
                    Set(crystal, "outside", body.GetComponent<MeshRenderer>());
                    holder.SetActive(true);
                }
                else
                {
                    Set(strike, "attackerHealth", (int?)6);
                    Set(strike, "defenderHealth", (int?)4);
                }
                var strikes = (IList)typeof(ProductionTableFeedback).GetField("strikes", Private).GetValue(feedback);
                strikes.Add(strike);
                var playback = (IEnumerator)typeof(ProductionTableFeedback).GetMethod("PlayCombat", Private).Invoke(feedback, null);
                Check(playback.MoveNext() && messages.Count == 0, "Log appeared before the first presentation frame");
                Check(playback.MoveNext() && messages.Count == 0, "Log appeared before the hit delay");
                Check(playback.MoveNext() && messages.Count == 1, "Expected one exchange log at impact");
                var popups = root.GetComponentsInChildren<TextMeshPro>();
                if (hero)
                {
                    Check(popups.Length == 1 && popups[0].text == "-7" && messages[0].Contains("-7"),
                        "Hero impact did not show the attack damage");
                    Check(Vector3.Distance(popups[0].transform.position, crystal.DamagePopupPosition) < 0.001f,
                        "Hero damage must appear above its health crystal, not the empty lane");
                }
                else
                    Check(popups.Length == 2 && Array.Exists(popups, p => p.text == "-2") &&
                        Array.Exists(popups, p => p.text == "-3") && messages[0].Contains("-2") && messages[0].Contains("-3"),
                        "Mutual impact must show both damage amounts simultaneously");
                Check(!playback.MoveNext() && messages.Count == 1, "Exchange duplicated its impact log");
                feedback.enabled = false;
                var active = (IList)typeof(ProductionTableFeedback).GetField("damagePopups", Private).GetValue(feedback);
                Check(active.Count == 0, "Disabling combat feedback retained damage popups");
            }
            finally
            {
                logEvent.GetRemoveMethod(true).Invoke(feedback, new object[] { capture });
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(attacker);
                UnityEngine.Object.DestroyImmediate(defender);
            }
        }

        static object NewLane(Transform parent, CardData data, PlayerSide side)
        {
            var anchor = new GameObject(side + " lane").transform;
            anchor.SetParent(parent, false);
            var lane = Activator.CreateInstance(LaneType, true);
            Set(lane, "anchor", anchor);
            Set(lane, "side", side);
            Set(lane, "index", 0);
            Set(lane, "combatCard", data != null ? new CardInstance(data, side) : null);
            Set(lane, "combatAttack", data != null ? data.attack : 0);
            Set(lane, "combatHealth", data != null ? data.health : 0);
            return lane;
        }
    }
}
