using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace KJH.Characters
{
    public sealed class CharacterMotion : MonoBehaviour
    {
        public Animator animator;
        public AnimationClip attackClip;
        public AnimationClip hitClip;
        [SerializeField] AudioClip attackSoundOverride;
        internal AudioClip AttackSoundOverride => attackSoundOverride;
        [SerializeField] Transform hitRecoil;
        [SerializeField, Tooltip("Move in from behind and below the slot when summoned.")]
        bool moveOnSummon = true;
        internal bool MoveOnSummon => moveOnSummon;
        readonly Queue<(bool hit, int? attackPower)> pending = new Queue<(bool, int?)>();
        MinionAttackSound sound;
        Coroutine playback;
        Quaternion recoilRestRotation;
        bool recoiling;
        public bool IsPlaying => playback != null;
        public float AttackDuration => attackClip != null ? attackClip.length : 0.5f;
        public bool IsAttackAnimating => animator != null && animator.isActiveAndEnabled &&
            (animator.GetCurrentAnimatorStateInfo(0).IsName("Attack") ||
             (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Attack")));

        [ContextMenu("Preview/Attack")]
        public void Attack() => Enqueue(false);
        internal void Attack(int attackPower) => Enqueue(false, attackPower);
        internal void SetSound(MinionAttackSound value) => sound = value;

        [ContextMenu("Preview/Hit")]
        public void Hit() => Enqueue(true);

        void Enqueue(bool hit, int? attackPower = null)
        {
            if (!isActiveAndEnabled || animator == null) return;
            pending.Enqueue((hit, attackPower));
            if (playback == null) playback = StartCoroutine(PlayPending());
        }

        IEnumerator PlayPending()
        {
            while (pending.Count > 0)
            {
                var (hit, attackPower) = pending.Dequeue();
                if (hit && hitClip == null && hitRecoil != null)
                {
                    yield return PlayHitRecoil();
                    continue;
                }
                if (!hit && attackPower.HasValue && sound != null) sound.SetAttackPower(attackPower.Value);
                animator.SetTrigger(hit ? "Hit" : "Attack");
                var clip = hit ? hitClip : attackClip;
                yield return new WaitForSeconds((clip != null ? clip.length : 0.5f) + 0.1f);
            }
            playback = null;
        }

        IEnumerator PlayHitRecoil()
        {
            const float duration = 0.24f;
            recoilRestRotation = hitRecoil.localRotation;
            recoiling = true;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float strength = Mathf.Sin(elapsed / duration * Mathf.PI);
                hitRecoil.localRotation = recoilRestRotation * Quaternion.Euler(-12f * strength, 0f, 0f);
                yield return null;
            }
            ResetRecoil();
        }

        void ResetRecoil()
        {
            if (recoiling && hitRecoil != null) hitRecoil.localRotation = recoilRestRotation;
            recoiling = false;
        }

        void OnDisable()
        {
            StopAllCoroutines();
            ResetRecoil();
            playback = null;
            pending.Clear();
        }
    }
}
