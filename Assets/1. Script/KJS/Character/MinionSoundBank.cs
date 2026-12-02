using KJH.Characters;
using UnityEngine;

public sealed class MinionSoundBank : MonoBehaviour
{
    [SerializeField] private AudioClip spawnSound;
    [SerializeField] private AudioClip slapAttack;
    [SerializeField] private AudioClip swordAttack;
    [SerializeField] private AudioClip heavyAttack;
    [SerializeField] private AudioClip rustle;
    [SerializeField] private AudioClip armorRustle;
    [SerializeField] private AudioClip thud;

    internal void PlaySlapHit(Vector3 position)
    {
        if (slapAttack != null) AudioSource.PlayClipAtPoint(slapAttack, position, 0.65f);
    }

    internal void PlaySpawn(CharacterMotion motion, CardData card)
    {
        if (motion == null || motion.animator == null) return;
        // The animation event is delivered to the GameObject that owns the Animator.
        var sound = motion.animator.gameObject.AddComponent<MinionAttackSound>();
        bool usesSlap = card.cardId is 1 or 2 or 3 or 4 or 5 or 6 or 7 or 10 or 12 or 13;
        AudioClip customAttack = motion.AttackSoundOverride;
        AudioClip attack = customAttack != null ? customAttack : usesSlap ? slapAttack : swordAttack;
        float attackVolume = !usesSlap && customAttack != null ? 0.8f : 1f;
        bool usesRustle = card.cardId is >= 1 and <= 8 or 10 or 12 or 14 or 18 or 21;
        AudioClip landing = card.cardId is 22 or 23 ? thud : null;
        sound.Initialize(spawnSound, attack, customAttack == null ? heavyAttack : null, card.attack, attackVolume,
            usesRustle ? rustle : armorRustle, landing);
        motion.SetSound(sound);
    }
}
