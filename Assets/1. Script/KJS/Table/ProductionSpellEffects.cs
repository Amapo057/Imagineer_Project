using System.Collections;
using UnityEngine;

public sealed class ProductionSpellEffects : MonoBehaviour
{
    [SerializeField] private GameObject draw, heal, stormCloud, lightning, shockwave;
    private static readonly int EffectOpacity = Shader.PropertyToID("_EffectOpacity");

    internal void PlayCardEffect(CardData card, Vector3 position)
    {
        if (card.HasKeyword(CardKeyword.Heal)) PlayOnce(heal, position, 0.055f, 2.4f);
        else if (card.HasKeyword(CardKeyword.Draw) && draw != null) StartCoroutine(PlayDraw(position));
        else if (card.HasKeyword(CardKeyword.Buff)) PlayOnce(shockwave, position, 0.25f, 1.4f);
    }

    private IEnumerator PlayDraw(Vector3 position)
    {
        var effect = Spawn(draw, position, 0.04f);
        var renderers = effect.GetComponentsInChildren<ParticleSystemRenderer>();
        var block = new MaterialPropertyBlock();
        foreach (var layer in effect.GetComponentsInChildren<ParticleSystem>()) layer.Play(false);
        const float duration = 0.72f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            float opacity = Mathf.SmoothStep(0f, 1f, elapsed / 0.13f) *
                (1f - Mathf.SmoothStep(0f, 1f, (elapsed - 0.30f) / 0.42f));
            block.SetFloat(EffectOpacity, opacity);
            foreach (var renderer in renderers) renderer.SetPropertyBlock(block);
            yield return null;
        }
        Destroy(effect);
    }

    internal IEnumerator Lightning(Vector3 floor)
    {
        const float height = 0.46f;
        const float riseTime = 0.5f;
        if (stormCloud != null)
        {
            var cloud = Spawn(stormCloud, floor + Vector3.up * height, 0.24f);
            Destroy(cloud, 2.7f);
            foreach (var layer in cloud.GetComponentsInChildren<ParticleSystem>())
            {
                layer.Play(false);
                layer.Emit(5);
            }
            for (float elapsed = 0f; elapsed < riseTime; elapsed += Time.deltaTime)
            {
                cloud.transform.localScale = Vector3.one * Mathf.SmoothStep(0.24f, 1f, elapsed / riseTime);
                yield return null;
            }
            cloud.transform.localScale = Vector3.one;
        }
        else yield return new WaitForSeconds(riseTime);

        const float travel = 0.075f;
        if (lightning != null) PlayBolt(floor, height, travel);
        yield return new WaitForSeconds(travel);
    }

    private void PlayBolt(Vector3 floor, float height, float travel)
    {
        const float scale = 0.2f;
        var effect = Spawn(lightning, floor, scale);
        var shaft = effect.transform.Find("Lightning").GetComponent<ParticleSystem>();
        shaft.transform.localPosition = Vector3.up * (height / scale);
        const float lifetime = 0.21f;
        var main = shaft.main;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        var shape = shaft.shape;
        shape.enabled = false;
        var velocity = shaft.velocityOverLifetime;
        velocity.enabled = true;
        velocity.x = velocity.y = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 0f));
        float tangent = -lifetime / travel;
        var speed = new AnimationCurve(new Keyframe(0f, 1f, 0f, tangent),
            new Keyframe(travel / lifetime, 0f, tangent, 0f), new Keyframe(1f, 0f));
        velocity.z = new ParticleSystem.MinMaxCurve(2f * height / (scale * travel), speed);
        var noise = shaft.noise;
        noise.separateAxes = true;
        noise.strengthX = noise.strengthY = 0.13f;
        noise.strengthZ = 0f;
        var trails = shaft.trails;
        trails.sizeAffectsWidth = false;
        trails.widthOverTrail = new ParticleSystem.MinMaxCurve(0.20f, AnimationCurve.Linear(0f, 1f, 1f, 0.45f));
        var emission = shaft.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        foreach (var layer in effect.GetComponentsInChildren<ParticleSystem>())
        {
            if (layer.transform.parent == effect.transform && layer != shaft)
            {
                var flash = layer.emission;
                flash.rateOverTime = 0f;
                var bursts = new ParticleSystem.Burst[flash.burstCount];
                flash.GetBursts(bursts);
                for (int i = 0; i < bursts.Length; i++) bursts[i].time = travel;
                flash.SetBursts(bursts);
            }
            layer.Play(false);
        }
        Destroy(effect, 1.25f);
    }

    private void PlayOnce(GameObject prefab, Vector3 position, float scale, float lifetime)
    {
        if (prefab == null) return;
        var effect = Spawn(prefab, position, scale);
        foreach (var layer in effect.GetComponentsInChildren<ParticleSystem>()) layer.Play(false);
        Destroy(effect, lifetime);
    }

    private GameObject Spawn(GameObject prefab, Vector3 position, float scale)
    {
        var result = Instantiate(prefab, position + Vector3.up * 0.003f, Quaternion.identity, transform);
        result.transform.localScale = Vector3.one * scale;
        return result;
    }
}
