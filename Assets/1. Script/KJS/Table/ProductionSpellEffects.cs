using System.Collections;
using UnityEngine;

public sealed class ProductionSpellEffects : MonoBehaviour
{
    [SerializeField] private GameObject draw, heal, stormCloud, lightning, shockwave;
    [SerializeField] private GameObject weaponImpact;
    [SerializeField] private AudioClip weaponSlap, weaponAttack;
    [SerializeField, Min(0.01f)] private float weaponImpactScale = 0.10f;

    private static readonly int EffectOpacity = Shader.PropertyToID("_EffectOpacity");
    private static readonly int MainTex = Shader.PropertyToID("_MainTex");

    internal void PlayCardEffect(CardData card, Vector3 position)
    {
        if (card.HasKeyword(CardKeyword.Heal)) PlayOnce(heal, position, 0.055f, 2.4f);
        else if (card.HasKeyword(CardKeyword.Draw) && draw != null) StartCoroutine(PlayDraw(position));
        else if (card.HasKeyword(CardKeyword.Buff)) PlayOnce(shockwave, position, 0.25f, 1.4f);
    }

    internal void PlayWeaponImpact(Vector3 position)
    {
        if (weaponImpact == null) return;
        var effect = Instantiate(weaponImpact, position, Quaternion.identity, transform);
        effect.transform.localScale = Vector3.one * weaponImpactScale;
        foreach (var layer in effect.GetComponentsInChildren<ParticleSystem>())
        {
            layer.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = layer.main;
            main.prewarm = false;
            main.loop = false;
            layer.Play(false);
        }

        var audio = effect.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 1f;
        audio.dopplerLevel = 0f;
        audio.minDistance = 0.35f;
        audio.maxDistance = 3f;
        if (weaponSlap != null) audio.PlayOneShot(weaponSlap, 0.65f);
        if (weaponAttack != null) audio.PlayOneShot(weaponAttack, 0.32f);
        Destroy(effect, Mathf.Max(1.2f, Mathf.Max(weaponSlap != null ? weaponSlap.length : 0f,
            weaponAttack != null ? weaponAttack.length : 0f)));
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
        const float riseTime = 0.7f;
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
        if (lightning != null) StartCoroutine(PlayBolt(floor, height, travel));
        yield return new WaitForSeconds(travel);
    }

    private IEnumerator PlayBolt(Vector3 floor, float height, float travel)
    {
        const float duration = 0.31f;
        const float afterflash = 0.19f;
        var effect = Spawn(lightning, floor, 0.2f);
        Destroy(effect, 1.25f);
        var shaft = effect.transform.Find("Lightning");
        var material = shaft?.GetComponent<ParticleSystemRenderer>()?.trailMaterial;
        if (shaft != null) shaft.gameObject.SetActive(false);
        foreach (var layer in effect.GetComponentsInChildren<ParticleSystem>())
        {
            if (layer.transform.parent == effect.transform)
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
        if (material == null) yield break;

        Vector3 ground = effect.transform.position;
        var points = new[]
        {
            ground + Vector3.up * height,
            ground + new Vector3(-0.032f, height * 0.86f, 0.015f),
            ground + new Vector3(0.017f, height * 0.72f, 0.025f),
            ground + new Vector3(-0.025f, height * 0.57f, -0.018f),
            ground + new Vector3(0.041f, height * 0.43f, 0.009f),
            ground + new Vector3(0.009f, height * 0.25f, -0.022f),
            ground + new Vector3(0.031f, height * 0.13f, -0.012f),
            ground
        };
        var core = CreateBoltLine(effect.transform, "Bolt", material, 0.011f, new Color(0.83f, 0.92f, 1f), points);
        var left = CreateBoltLine(effect.transform, "Branch Left", material, 0.006f, new Color(0.44f, 0.64f, 1f),
            points[2], points[2] + new Vector3(0.055f, -0.03f, 0.03f),
            points[2] + new Vector3(0.04f, -0.071f, 0.052f), points[2] + new Vector3(0.088f, -0.108f, 0.035f));
        var right = CreateBoltLine(effect.transform, "Branch Right", material, 0.005f, new Color(0.50f, 0.67f, 1f),
            points[4], points[4] + new Vector3(-0.048f, -0.017f, -0.035f),
            points[4] + new Vector3(-0.037f, -0.057f, -0.063f), points[4] + new Vector3(-0.09f, -0.093f, -0.045f));

        var block = new MaterialPropertyBlock();
        block.SetTexture(MainTex, Texture2D.whiteTexture);
        for (float elapsed = 0f; elapsed < duration && effect != null; elapsed += Time.deltaTime)
        {
            bool struck = elapsed >= travel;
            float opacity = struck
                ? Mathf.Max(1f - Mathf.SmoothStep(0f, 1f, (elapsed - travel) / 0.085f),
                    elapsed < afterflash ? 0f : 0.8f * (1f - Mathf.SmoothStep(0f, 1f, (elapsed - afterflash) / (duration - afterflash))))
                : 0.3f;
            int visiblePoints = Mathf.Min(points.Length, 2 + Mathf.FloorToInt((points.Length - 1) * elapsed / travel));
            core.positionCount = visiblePoints;
            for (int i = 0; i < visiblePoints; i++) core.SetPosition(i, points[i]);
            block.SetFloat(EffectOpacity, opacity);
            core.SetPropertyBlock(block);
            left.enabled = right.enabled = struck;
            left.SetPropertyBlock(block);
            right.SetPropertyBlock(block);
            yield return null;
        }
        if (effect != null) core.enabled = left.enabled = right.enabled = false;
    }

    private static LineRenderer CreateBoltLine(Transform parent, string name, Material material, float width, Color color, params Vector3[] points)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.transform.SetParent(parent, false);
        line.sharedMaterial = material;
        line.startWidth = width;
        line.endWidth = width * 0.35f;
        line.startColor = line.endColor = color;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = points.Length;
        line.SetPositions(points);
        return line;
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
