using UnityEngine;

public sealed class ButtonSound : MonoBehaviour
{
    [SerializeField] private AudioClip click;
    private static AudioSource source;

    public void PlayClick()
    {
        if (click == null) return;
        if (source == null)
        {
            var player = new GameObject("Button Audio");
            DontDestroyOnLoad(player);
            source = player.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }
        source.PlayOneShot(click);
    }
}
