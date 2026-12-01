using UnityEngine;

public sealed class ButtonSound : MonoBehaviour
{
    [SerializeField] private AudioClip click;
    [SerializeField] private AudioClip modelClick;
    private static AudioSource source;

    public void PlayClick() => Play(click);

    public void PlayModelClick() => Play(modelClick);

    private static void Play(AudioClip clip)
    {
        if (clip == null) return;
        if (source == null)
        {
            var player = new GameObject("Button Audio");
            DontDestroyOnLoad(player);
            source = player.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }
        source.PlayOneShot(clip);
    }
}
