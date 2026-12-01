using System;
using System.Collections;
using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class FieldEntrance : MonoBehaviour
{
    [SerializeField] private Transform[] crystals;
    [SerializeField] private Transform[] buttons;
    [SerializeField] private Shader crystalFadeShader;

    internal bool IsPlaying { get; private set; }

    internal void Play(Transform field)
    {
        if (IsPlaying) return;
        IsPlaying = true;
        StartCoroutine(Reveal(field));
    }

    private IEnumerator Reveal(Transform field)
    {
        var crystalRoots = Array.FindAll(crystals, item => item != null && item.gameObject.activeSelf);
        var buttonRoots = Array.FindAll(buttons, item => item != null && item.gameObject.activeSelf);
        SetActive(crystalRoots, false);
        SetActive(buttonRoots, false);
        field.gameObject.SetActive(true);
        yield return Descend(new[] { field }, 0.05f, 1f);

        SetActive(crystalRoots, true);
        yield return Descend(crystalRoots, 0.10f, 1.5f);

        foreach (var button in buttonRoots)
            yield return Pop(button);

        IsPlaying = false;
    }

    private static void SetActive(Transform[] roots, bool active)
    {
        foreach (var root in roots) root.gameObject.SetActive(active);
    }

    private IEnumerator Descend(Transform[] roots, float height, float duration)
    {
        if (roots.Length == 0) yield break;
        var positions = Array.ConvertAll(roots, root => root.localPosition);
        var offsets = Array.ConvertAll(roots, root => root.parent.InverseTransformVector(Vector3.up * height));
        using var fade = new Fade(roots, crystalFadeShader);
        yield return Tween(duration, progress =>
        {
            float eased = Mathf.SmoothStep(0f, 1f, progress);
            for (int i = 0; i < roots.Length; i++)
                roots[i].localPosition = positions[i] + offsets[i] * (1f - eased);
            fade.Set(eased);
        });
    }

    private IEnumerator Pop(Transform button)
    {
        var touch = button.GetComponent<PokeInteractable>();
        var visual = button.GetComponentInChildren<PokeInteractableVisual>(true);
        bool touchEnabled = touch != null && touch.enabled;
        bool visualEnabled = visual != null && visual.enabled;
        if (touchEnabled) touch.enabled = false;
        if (visualEnabled) visual.enabled = false;

        Vector3 scale = button.localScale;
        button.gameObject.SetActive(true);
        using (var fade = new Fade(new[] { button }, crystalFadeShader))
        {
            yield return Tween(0.35f, progress =>
            {
                float t = progress - 1f;
                float pop = 1f + t * t * (2.3f * t + 1.3f);
                button.localScale = scale * Mathf.LerpUnclamped(0.28f, 1f, pop);
                fade.Set(Mathf.SmoothStep(0f, 1f, progress));
            });
        }
        if (visualEnabled) visual.enabled = true;
        if (touchEnabled) touch.enabled = true;
    }

    private static IEnumerator Tween(float duration, Action<float> apply)
    {
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            apply(elapsed / duration);
            yield return null;
        }
        apply(1f);
    }

    private sealed class Fade : IDisposable
    {
        private static readonly int Opacity = Shader.PropertyToID("_Opacity");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private readonly List<Action<float>> apply = new();
        private readonly List<Action> restore = new();
        private readonly Dictionary<Material, Material> temporary = new();

        internal Fade(Transform[] roots, Shader crystalFadeShader)
        {
            foreach (var root in roots)
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                {
                    if (renderer is SpriteRenderer sprite)
                    {
                        Color original = sprite.color;
                        apply.Add(alpha => sprite.color = WithAlpha(original, alpha));
                        restore.Add(() => sprite.color = original);
                    }
                    else if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
                        AddMesh(renderer, crystalFadeShader);
                }
                foreach (var canvas in root.GetComponentsInChildren<Canvas>())
                {
                    if (canvas.GetComponentInParent<CanvasGroup>() != null &&
                        !canvas.TryGetComponent<CanvasGroup>(out _)) continue;
                    bool added = !canvas.TryGetComponent<CanvasGroup>(out var group);
                    if (added) group = canvas.gameObject.AddComponent<CanvasGroup>();
                    float original = group.alpha;
                    apply.Add(alpha => group.alpha = original * alpha);
                    restore.Add(() =>
                    {
                        group.alpha = original;
                        if (added) Destroy(group);
                    });
                }
            }
        }

        private void AddMesh(Renderer renderer, Shader crystalFadeShader)
        {
            var originalMaterials = renderer.sharedMaterials;
            Material[] fadeMaterials = null;
            for (int i = 0; i < originalMaterials.Length; i++)
            {
                var material = originalMaterials[i];
                if (material == null) continue;
                if (!material.HasProperty(Opacity))
                {
                    bool crystal = crystalFadeShader != null && material.HasProperty("_FillHeight");
                    if (!crystal && (!material.HasProperty(BaseColor) || !material.HasProperty("_Surface"))) continue;
                    if (!temporary.TryGetValue(material, out var copy))
                    {
                        copy = new Material(material);
                        // The inner crystal's fill shader is opaque. During the reveal the crystal is full.
                        if (crystal) copy.shader = crystalFadeShader;
                        else MakeTransparent(copy);
                        temporary.Add(material, copy);
                    }
                    fadeMaterials ??= (Material[])originalMaterials.Clone();
                    fadeMaterials[i] = material = copy;
                }

                int index = i;
                var previous = new MaterialPropertyBlock();
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(previous, index);
                renderer.GetPropertyBlock(block, index);
                if (block.isEmpty) renderer.GetPropertyBlock(block);
                if (material.HasProperty(Opacity))
                {
                    float opacity = block.HasFloat(Opacity) ? block.GetFloat(Opacity) : material.GetFloat(Opacity);
                    apply.Add(alpha =>
                    {
                        block.SetFloat(Opacity, opacity * alpha);
                        renderer.SetPropertyBlock(block, index);
                    });
                }
                else
                {
                    Color color = block.HasColor(BaseColor) ? block.GetColor(BaseColor) : material.GetColor(BaseColor);
                    apply.Add(alpha =>
                    {
                        block.SetColor(BaseColor, WithAlpha(color, alpha));
                        renderer.SetPropertyBlock(block, index);
                    });
                }
                restore.Add(() => renderer.SetPropertyBlock(previous.isEmpty ? null : previous, index));
            }
            if (fadeMaterials != null)
            {
                renderer.sharedMaterials = fadeMaterials;
                restore.Add(() => renderer.sharedMaterials = originalMaterials);
            }
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a *= alpha;
            return color;
        }

        private static void MakeTransparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_AlphaToMask", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        internal void Set(float alpha)
        {
            foreach (var set in apply) set(alpha);
        }

        public void Dispose()
        {
            foreach (var reset in restore) reset();
            foreach (var material in temporary.Values) Destroy(material);
        }
    }
}
