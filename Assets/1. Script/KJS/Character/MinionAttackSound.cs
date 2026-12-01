using System.Collections;
using UnityEngine;

public sealed class MinionAttackSound : MonoBehaviour
{
    private AudioSource source;
    private AudioClip attack;
    private AudioClip heavyAttack;
    private AudioClip rustle;
    private AudioClip thud;
    private const float FoleyVolume = 0.6f;
    private int attackPower;
    private float attackVolume;
    internal event System.Action AttackPlayed;

    internal void Initialize(AudioClip spawn, AudioClip attack, AudioClip heavyAttack, int attackPower, float attackVolume,
        AudioClip rustle, AudioClip thud)
    {
        this.attack = attack;
        this.heavyAttack = heavyAttack;
        this.rustle = rustle;
        this.thud = thud;
        this.attackPower = attackPower;
        this.attackVolume = attackVolume;
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.minDistance = 0.35f;
        source.maxDistance = 3f;
        if (spawn != null) source.PlayOneShot(spawn);
        if (isActiveAndEnabled && rustle != null) StartCoroutine(RepeatRustle());
    }

    internal void SetAttackPower(int value) => attackPower = value;

    public void PlayAttackSound()
    {
        AttackPlayed?.Invoke();
        if (source == null) return;
        if (attack != null) source.PlayOneShot(attack, attackVolume);
        float volume = ImpactVolume(attackPower);
        if (heavyAttack != null && volume > 0f) source.PlayOneShot(heavyAttack, volume);
    }

    public void PlayThud()
    {
        if (source != null && thud != null) source.PlayOneShot(thud, FoleyVolume);
    }

    private void OnEnable()
    {
        if (source != null && rustle != null) StartCoroutine(RepeatRustle());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        if (source != null) source.Stop();
    }

    private IEnumerator RepeatRustle()
    {
        yield return new WaitForSeconds(Random.Range(0f, 0.35f));
        var interval = new WaitForSeconds(rustle.length);
        while (true)
        {
            source.PlayOneShot(rustle, Random.Range(0f, FoleyVolume));
            yield return interval;
        }
    }

    internal static float ImpactVolume(int power) => power < 4
        ? 0f : Mathf.Lerp(0.25f, 0.8f, Mathf.InverseLerp(4f, 8f, power));
}
