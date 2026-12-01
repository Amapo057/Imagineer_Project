using System.Collections;
using System.Collections.Generic;
using KJH.Characters;
using TMPro;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

internal sealed class MinionDefeat : MonoBehaviour
{
    private static readonly int Visibility = Shader.PropertyToID("_SummonVisibility");
    private readonly List<Material> temporaryMaterials = new();
    private PlayableGraph graph;
    internal bool Complete { get; private set; }

    internal void Play(bool react) => StartCoroutine(Disappear(react));

    private IEnumerator Disappear(bool react)
    {
        var motion = GetComponentInChildren<CharacterMotion>();
        while (motion != null && motion.IsPlaying) yield return null;
        GetComponent<MinionSummon>()?.Finish();

        var animator = motion != null ? motion.animator : null;
        var clip = react && motion != null ? motion.hitClip : null;
        if (animator == null || !animator.isActiveAndEnabled) clip = null;
        float hitDuration = clip != null ? Mathf.Max(0.3f, clip.length) : 0.3f;
        AnimationClipPlayable hit = default;
        if (clip != null)
        {
            graph = PlayableGraph.Create("Minion defeat");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            hit = AnimationClipPlayable.Create(graph, clip);
            hit.SetSpeed(0);
            var output = AnimationPlayableOutput.Create(graph, "Hit", animator);
            output.SetSourcePlayable(hit);
            graph.Play();
        }
        else if (react) motion?.Hit();

        var renderers = new List<Renderer>();
        var labels = GetComponentsInChildren<TMP_Text>();
        var block = new MaterialPropertyBlock();
        bool fading = false;
        for (float elapsed = 0f; elapsed < hitDuration + 0.2f; elapsed += Time.deltaTime)
        {
            if (hit.IsValid())
            {
                // Sample the last frame below the loop boundary and hold it through the fade.
                hit.SetTime(Mathf.Min(clip.length - 0.0001f, clip.length * elapsed / hitDuration));
                graph.Evaluate(0f);
            }
            else if (animator != null && elapsed >= hitDuration)
                animator.speed = 0f;
            if (elapsed >= hitDuration - 0.3f)
            {
                if (!fading)
                {
                    fading = true;
                    CollectRenderers(renderers);
                }
                ApplyVisibility(1f - Mathf.Clamp01((elapsed - hitDuration + 0.3f) / 0.5f), renderers, labels, block);
            }
            yield return null;
        }
        ApplyVisibility(0f, renderers, labels, block);
        Complete = true;
    }

    private void CollectRenderers(List<Renderer> renderers)
    {
        var ditherShader = Shader.Find("Shader Graphs/LitHandMask");
        foreach (var renderer in GetComponentsInChildren<Renderer>())
        {
            if (renderer is not (MeshRenderer or SkinnedMeshRenderer) || renderer.GetComponent<TMP_Text>() != null) continue;
            var materials = renderer.sharedMaterials;
            bool replaced = false;
            for (int i = 0; i < materials.Length; i++)
            {
                var original = materials[i];
                if (original == null || original.HasProperty(Visibility) || ditherShader == null) continue;
                var copy = new Material(original) { shader = ditherShader };
                if (!original.HasProperty("_BaseMap") && original.HasProperty("_MainTex"))
                    copy.SetTexture("_BaseMap", original.GetTexture("_MainTex"));
                if (!original.HasProperty("_Base_Color") && original.HasProperty("_BaseColor"))
                    copy.SetColor("_Base_Color", original.GetColor("_BaseColor"));
                materials[i] = copy;
                temporaryMaterials.Add(copy);
                replaced = true;
            }
            if (replaced) renderer.sharedMaterials = materials;
            renderers.Add(renderer);
        }
    }

    private static void ApplyVisibility(float alpha, List<Renderer> renderers, TMP_Text[] labels, MaterialPropertyBlock block)
    {
        foreach (var renderer in renderers)
        {
            if (renderer == null) continue;
            renderer.GetPropertyBlock(block);
            block.SetFloat(Visibility, alpha);
            renderer.SetPropertyBlock(block);
        }
        foreach (var label in labels)
            if (label != null) label.alpha = alpha;
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
        foreach (var material in temporaryMaterials) Destroy(material);
    }
}
