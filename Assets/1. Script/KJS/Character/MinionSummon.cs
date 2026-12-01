using System.Collections.Generic;
using KJH.Characters;
using UnityEngine;

public sealed class MinionSummon : MonoBehaviour
{
    private const float MotionDuration = 0.4f;
    private const float FadeDuration = 0.6f;
    private const float Offset = 0.03f;
    private static readonly int Visibility = Shader.PropertyToID("_SummonVisibility");

    private readonly List<Renderer> renderers = new List<Renderer>();
    private MaterialPropertyBlock properties;
    private Vector3 startPosition;
    private Vector3 finalScale;
    private float elapsed;
    private bool move;
    private bool playing;

    internal static GameObject Spawn(CardData card, Transform slot, float scale, CardSlotRisingEnergy stats,
        MinionSoundBank sounds)
    {
        var model = Instantiate(card.hologramPrefab, slot);
        var pose = model.transform;
        pose.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        var parentScale = slot.lossyScale;
        var size = pose.localScale * scale;
        pose.localScale = new Vector3(size.x / parentScale.x, size.y / parentScale.y, size.z / parentScale.z);
        stats?.SetStatsHeight(pose);
        model.AddComponent<MinionSummon>().Begin(slot);
        if (sounds != null) sounds.PlaySpawn(model.GetComponentInChildren<CharacterMotion>(true), card);
        return model;
    }

    private void Begin(Transform slot)
    {
        var motion = GetComponentInChildren<CharacterMotion>(true);
        move = motion == null || motion.MoveOnSummon;
        startPosition = slot.InverseTransformVector(-(slot.forward + slot.up) * Offset);
        finalScale = transform.localScale;

        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null || !material.HasProperty(Visibility)) continue;
                renderers.Add(renderer);
                break;
            }
        }

        properties = new MaterialPropertyBlock();
        playing = true;
        Apply(0f);
    }

    private void Update()
    {
        if (!playing) return;
        elapsed += Time.deltaTime;
        Apply(elapsed);
        if (elapsed < FadeDuration) return;
        playing = false;
        Destroy(this);
    }

    private void Apply(float time)
    {
        float travel = Mathf.SmoothStep(0f, 1f, time / MotionDuration);
        if (move) transform.localPosition = Vector3.Lerp(startPosition, Vector3.zero, travel);
        transform.localScale = finalScale * Mathf.Lerp(0.5f, 1f, travel);
        foreach (var renderer in renderers)
        {
            if (renderer == null) continue;
            renderer.GetPropertyBlock(properties);
            properties.SetFloat(Visibility, Mathf.Clamp01(time / FadeDuration));
            renderer.SetPropertyBlock(properties);
        }
    }

    internal void Finish()
    {
        if (!playing) return;
        Apply(FadeDuration);
        playing = false;
        Destroy(this);
    }

    private void OnDisable() => Finish();
}
