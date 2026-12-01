using TMPro;
using UnityEngine;

public sealed class BotMessageView : MonoBehaviour
{
    [SerializeField] private BotOpponent opponent;
    [SerializeField] private Transform quest;
    [SerializeField] private CanvasGroup message;
    [SerializeField] private TMP_Text messageText;
    [SerializeField, Min(0f)] private float bobHeight = 0.012f;
    [SerializeField, Min(0.1f)] private float bobPeriod = 2.5f;

    private const float FadeDuration = 0.25f;
    private const float HoldDuration = 3f;
    private Vector3 restPosition;
    private float startedAt, startAlpha;

    private void Awake()
    {
        restPosition = quest.localPosition;
        Hide();
    }

    private void OnEnable() => opponent.LineSpoken += Show;

    private void OnDisable()
    {
        opponent.LineSpoken -= Show;
        quest.localPosition = restPosition;
        Hide();
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        quest.localPosition = restPosition + Vector3.up * (bobHeight * Mathf.Sin(now * (2f * Mathf.PI / bobPeriod)));
        if (!message.gameObject.activeSelf) return;

        float elapsed = now - startedAt;
        if (elapsed < FadeDuration)
            message.alpha = Mathf.SmoothStep(startAlpha, 1f, elapsed / FadeDuration);
        else if (elapsed < FadeDuration + HoldDuration)
            message.alpha = 1f;
        else if (elapsed < 2f * FadeDuration + HoldDuration)
            message.alpha = Mathf.SmoothStep(1f, 0f, (elapsed - FadeDuration - HoldDuration) / FadeDuration);
        else Hide();
    }

    private void Show(string line)
    {
        messageText.SetText(line);
        startAlpha = message.alpha;
        startedAt = Time.unscaledTime;
        message.gameObject.SetActive(true);
    }

    private void Hide()
    {
        message.alpha = 0f;
        message.gameObject.SetActive(false);
    }
}
