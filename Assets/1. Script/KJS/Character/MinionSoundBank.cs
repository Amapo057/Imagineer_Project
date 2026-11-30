using KJH.Characters;
using UnityEngine;

public sealed class MinionSoundBank : MonoBehaviour
{
    [SerializeField] private AudioClip spawnSound;
    [SerializeField] private AudioClip slapAttack;
    [SerializeField] private AudioClip swordAttack;
    [SerializeField] private AudioClip heavyAttack;

    internal void PlaySpawn(CharacterMotion motion, CardData card)
    {
        if (motion == null || motion.animator == null) return;
        // The animation event is delivered to the GameObject that owns the Animator.
        var sound = motion.animator.gameObject.AddComponent<MinionAttackSound>();
        bool usesSlap = card.cardId is 1 or 2 or 3 or 4 or 5 or 6 or 7 or 10 or 12 or 13;
        AudioClip attack = usesSlap ? slapAttack : swordAttack;
        sound.Initialize(spawnSound, attack, heavyAttack, card.attack, usesSlap ? 1f : 0.8f);
        motion.SetSound(sound);
    }
}
