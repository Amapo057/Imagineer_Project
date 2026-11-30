using UnityEngine;
using UnityEngine.UI;

internal sealed class TutorialArrow
{
    private readonly Transform target;
    private readonly RectTransform view;
    private readonly CanvasGroup fade;
    private readonly float height;

    internal TutorialArrow(RectTransform template, Transform parent, Transform target, float height, bool red = false)
    {
        this.target = target;
        this.height = height;
        view = Object.Instantiate(template, parent, false);
        view.name = target.name + " 안내 화살표";
        view.localScale *= 0.6f;
        foreach (var image in view.GetComponentsInChildren<Image>(true))
        {
            image.fillAmount = 1f;
            image.raycastTarget = false;
            if (red) image.color = new Color(1f, 0.12f, 0.12f, image.color.a);
        }
        fade = view.TryGetComponent<CanvasGroup>(out var group) ? group : view.gameObject.AddComponent<CanvasGroup>();
        fade.alpha = 0f;
        fade.blocksRaycasts = false;
        view.gameObject.SetActive(false);
    }

    internal void Tick(bool visible, Transform viewer, float fadeStep)
    {
        fade.alpha = Mathf.MoveTowards(fade.alpha, visible ? 1f : 0f, fadeStep);
        bool active = fade.alpha > 0f;
        if (view.gameObject.activeSelf != active) view.gameObject.SetActive(active);
        if (!active) return;
        float bob = Mathf.Sin(Time.unscaledTime * 5f) * 0.006f;
        Vector3 at = target.position + Vector3.up * (height + bob);
        Vector3 direction = at - viewer.position;
        if (direction.sqrMagnitude > 0.0001f)
            view.SetPositionAndRotation(at, Quaternion.LookRotation(direction, viewer.up));
    }
}
