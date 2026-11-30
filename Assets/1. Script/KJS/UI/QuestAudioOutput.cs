using System.Collections;
using UnityEngine;

public sealed class QuestAudioOutput : MonoBehaviour
{
    private const float FocusSettleTime = 0.25f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        if (Application.platform != RuntimePlatform.Android) return;

        var recovery = new GameObject(nameof(QuestAudioOutput));
        DontDestroyOnLoad(recovery);
        recovery.AddComponent<QuestAudioOutput>();
    }

    private IEnumerator Start()
    {
        float focusedFor = 0f;
        while (focusedFor < FocusSettleTime)
        {
            yield return null;
            var headset = OVRManager.instance;
            bool focused = headset != null && headset.isUserPresent && OVRManager.hasVrFocus && OVRManager.hasInputFocus;
            focusedFor = focused ? focusedFor + Time.unscaledDeltaTime : 0f;
        }

        // A stream opened while Quest was asleep can remain muted after VR focus returns.
        if (!AudioSettings.Reset(AudioSettings.GetConfiguration()))
            Debug.LogWarning("Quest audio output could not be reopened.");

        Destroy(gameObject);
    }
}
