using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class BuildDragonBreathPrefab
{
    private const string Folder = "Assets/VFX/DragonBreath";
    public const string PrefabPath = Folder + "/VFX_DragonBreath.prefab";

    [MenuItem("Tools/VFX/Build Dragon Breath Prefab")]
    public static void Build()
    {
        var trailMask = ImportMask("T_FireTrail_Seamless", TextureWrapMode.Repeat);
        var puffMask = ImportMask("T_FlamePuff", TextureWrapMode.Clamp);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/Shaders/DragonBreath_URP.shader");
        if (!AssetDatabase.IsValidFolder(Folder + "/Materials"))
            AssetDatabase.CreateFolder(Folder, "Materials");

        var trail = CreateMaterial("Trail", shader, trailMask, true);
        var flames = CreateMaterial("Flames", shader, puffMask, false);
        var mouth = CreateMaterial("Mouth", shader, puffMask, false);

        var root = new GameObject("VFX_DragonBreath");
        root.transform.localRotation = Quaternion.Euler(65f, 0f, 0f);
        root.transform.localScale = Vector3.one * 0.16f;
        try
        {
            AddTrail(root.transform, trail);
            AddFlames(root.transform, flames, false);
            AddFlames(root.transform, mouth, true);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static Texture2D ImportMask(string name, TextureWrapMode horizontalWrap)
    {
        string path = Folder + "/Textures/" + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.sRGBTexture = false;
        importer.wrapModeU = horizontalWrap;
        importer.wrapModeV = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static Material CreateMaterial(string name, Shader shader, Texture2D mask, bool trail)
    {
        string path = Folder + "/Materials/Mat_DragonBreath_" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        material.shader = shader;
        material.SetTexture("_MainTex", mask);
        material.SetColor("_Color1", trail ? new Color(4f, 1.5f, 0.2f) : new Color(4.5f, 1.55f, 0.16f));
        material.SetColor("_Color2", trail ? new Color(8f, 0.4f, 0.05f) : new Color(5f, 0.6f, 0.04f));
        material.SetVector("_MainTexTiling", new Vector4(trail ? 1.5f : 1f, 1f, 0f, 0f));
        material.SetVector("_MainTexSpeed", new Vector4(trail ? -4f : 0f, 0f, 0f, 0f));
        material.SetFloat("_DissolveScale", 5f);
        material.SetVector("_DissolveSpeed", new Vector4(-2f, 0f, 0f, 0f));
        material.SetFloat("_DissolvePower", 2.5f);
        material.SetFloat("_UseCustomData", trail ? 0f : 1f);
        material.SetFloat("_UseEndDissolveMask", trail ? 1f : 0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static ParticleSystem CreateLayer(Transform parent, string name, float duration)
    {
        var layer = new GameObject(name);
        layer.transform.SetParent(parent, false);
        var particles = layer.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.duration = duration;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var shape = particles.shape;
        shape.enabled = false;
        return particles;
    }

    private static void AddTrail(Transform root, Material material)
    {
        var particles = CreateLayer(root, "PS_MainTrail", 2.5f);
        var main = particles.main;
        const float particleLifetime = 2.5f;
        main.startLifetime = particleLifetime;
        main.startSpeed = 0f;
        main.startSize = 0.1f;
        main.maxParticles = 2;

        var emission = particles.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

        var velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.x = velocity.y = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Constant(0f, 1f, 0f));
        velocity.z = new ParticleSystem.MinMaxCurve(13f, new AnimationCurve(
            new Keyframe(0f, 1f, 0f, -4f),
            new Keyframe(0.36f, 2.1f / 13f, -0.2f, -0.2f),
            new Keyframe(1f, 0.5f / 13f, 0f, 0f)));

        var trails = particles.trails;
        trails.enabled = true;
        trails.ratio = 1f;
        trails.lifetime = 1.5f / particleLifetime;
        trails.minVertexDistance = 0.15f;
        trails.dieWithParticles = false;
        trails.sizeAffectsWidth = false;
        trails.sizeAffectsLifetime = false;
        trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1.6f, new AnimationCurve(
            new Keyframe(0f, 0.24f), new Keyframe(0.14f, 1f), new Keyframe(1f, 0f)));
        trails.textureMode = ParticleSystemTrailTextureMode.Stretch;

        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.None;
        renderer.sharedMaterial = null;
        renderer.trailMaterial = material;
        renderer.SetActiveTrailVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV
        });
    }

    private static void AddFlames(Transform root, Material material, bool mouth)
    {
        var particles = CreateLayer(root, mouth ? "PS_MouthFire" : "PS_FlyingFlames", mouth ? 1.5f : 1.7f);
        particles.transform.localPosition = new Vector3(0f, 0f, mouth ? 0.5f : 0.35f);
        var main = particles.main;
        main.startLifetime = mouth ? new ParticleSystem.MinMaxCurve(0.5f, 1f) : new ParticleSystem.MinMaxCurve(1f, 1.5f);
        main.startSpeed = mouth ? new ParticleSystem.MinMaxCurve(0f) : new ParticleSystem.MinMaxCurve(9f, 12.5f);
        main.startSize = mouth ? new ParticleSystem.MinMaxCurve(1f, 3f) : new ParticleSystem.MinMaxCurve(0.95f, 1.6f);
        float rotation = mouth ? 2f * Mathf.PI : 0.18f;
        main.startRotation = new ParticleSystem.MinMaxCurve(-rotation, rotation);
        main.maxParticles = mouth ? 64 : 250;

        var emission = particles.emission;
        emission.rateOverTime = mouth ? 16f : 58f;
        var shape = particles.shape;
        shape.enabled = true;
        shape.shapeType = mouth ? ParticleSystemShapeType.Sphere : ParticleSystemShapeType.Cone;
        shape.radius = mouth ? 0.22f : 0.16f;
        shape.angle = 4.5f;

        if (!mouth)
        {
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 1f));
            var velocity = particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.speedModifier = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(0.24f, 0.52f), new Keyframe(1f, 0.22f)));
        }

        var color = particles.colorOverLifetime;
        color.enabled = true;
        color.color = new Gradient
        {
            colorKeys = new[]
            {
                new GradientColorKey(new Color(1f, 0.86f, 0.62f), 0f),
                new GradientColorKey(new Color(1f, 0.53f, 0.24f), 0.55f),
                new GradientColorKey(new Color(0.88f, 0.23f, 0.12f), 1f)
            },
            alphaKeys = new[]
            {
                new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, mouth ? 0.14f : 0.08f),
                new GradientAlphaKey(0.83f, 0.57f), new GradientAlphaKey(0f, 1f)
            }
        };

        var data = particles.customData;
        data.enabled = true;
        data.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
        data.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 2);
        float finalPower = mouth ? 12f : 5f;
        data.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(finalPower, new AnimationCurve(
            new Keyframe(0f, (mouth ? 6.5f : 1.9f) / finalPower),
            new Keyframe(0.5f, (mouth ? 4f : 1.35f) / finalPower), new Keyframe(1f, 1f))));
        data.SetVector(ParticleSystemCustomData.Custom1, 1,
            mouth ? new ParticleSystem.MinMaxCurve(3f, 9f) : new ParticleSystem.MinMaxCurve(2.5f, 4.8f));

        var renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = mouth ? ParticleSystemRenderMode.Billboard : ParticleSystemRenderMode.Stretch;
        if (!mouth)
        {
            renderer.lengthScale = 2.3f;
            renderer.velocityScale = 0.02f;
        }
        renderer.sharedMaterial = material;
        renderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV, ParticleSystemVertexStream.Custom1XY
        });
    }
}
