using UnityEngine;

public sealed class MinionAttackSound : MonoBehaviour
{
    private AudioSource source;
    private AudioClip attack;
    private AudioClip heavyAttack;
    private int attackPower;
    private float attackVolume;

    internal void Initialize(AudioClip spawn, AudioClip attack, AudioClip heavyAttack, int attackPower, float attackVolume)
    {
        this.attack = attack;
        this.heavyAttack = heavyAttack;
        this.attackPower = attackPower;
        this.attackVolume = attackVolume;
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.minDistance = 0.35f;
        source.maxDistance = 3f;
        if (spawn != null) source.PlayOneShot(spawn);
    }

    internal void SetAttackPower(int value) => attackPower = value;

    public void PlayAttackSound()
    {
        if (source == null) return;
        if (attack != null) source.PlayOneShot(attack, attackVolume);
        float volume = ImpactVolume(attackPower);
        if (heavyAttack != null && volume > 0f) source.PlayOneShot(heavyAttack, volume);
    }

    internal static float ImpactVolume(int power) => power < 4
        ? 0f : Mathf.Lerp(0.25f, 0.8f, Mathf.InverseLerp(4f, 8f, power));
}
