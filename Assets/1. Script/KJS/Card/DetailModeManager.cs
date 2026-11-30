using TMPro;
using UnityEngine;

public class DetailModeManager : MonoBehaviour
{
    [SerializeField] private MarkerWorldPos markerWorldPos;
    [SerializeField] private TMP_Text debug2;
    [SerializeField] private GameObject detailPrefab;
    [SerializeField] private CardDatabase cardDatabase;
    [SerializeField] private CardArtwork[] artworkByCard;

    [System.Serializable]
    private struct CardArtwork
    {
        public Sprite illustration;
        public Sprite frontMarker;
    }

    private const float DetailRange = 0.26f;
    // The tracked ArUco plane points toward the camera and is a quarter turn from the card UI.
    private static readonly Quaternion MarkerToCard =
        Quaternion.AngleAxis(90f, Vector3.forward) * Quaternion.AngleAxis(180f, Vector3.right);
    // Card Frame.png is 1284 px tall, with the front marker center 247 px from the top.
    private const float BackToFrontMarkerHeight = 0.0881f * (0.5f - 247f / 1284f);
    private const int RequiredFrames = 4;
    private const float MarkerLossGraceTime = 0.5f;
    private const float DescriptionFadeTime = 0.2f;
    private const float HideFadeTime = 0.15f;
    private const float IllustrationFadeTime = 0.15f;
    private uint lastFrameVersion;
    private int candidateId = -1;
    private int consecutiveFrames;
    private float lastSeen;
    private float phaseStart;
    private float phaseDuration;
    private GameObject detailView;
    private CanvasGroup viewFade;
    private UnityEngine.UI.RectMask2D revealMask;
    private CanvasGroup descriptionFade;
    private CanvasGroup illustrationFade;
    private Vector3 markerOffset;
    private bool isBack;
    private bool fadingOut;
    private Transform displayedAnchor;
    private int displayedCardId = -1;

    public bool IsDetailMode => consecutiveFrames == RequiredFrames;
    public int DetailCardId { get; private set; } = -1;

    private void Update()
    {
        UpdateTracking(Time.unscaledTime);
        UpdateFadeOut(Time.unscaledDeltaTime);
    }

    private void UpdateTracking(float now)
    {
        if (markerWorldPos == null) return;
        if (IsDetailMode && now - lastSeen >= MarkerLossGraceTime) UpdateCandidate(-1);
        if (lastFrameVersion == markerWorldPos.FrameVersion) return;
        lastFrameVersion = markerWorldPos.FrameVersion;

        int activeCard = IsDetailMode ? DetailCardId : -1;
        bool sawActiveCard = false;
        MarkerPositionResult nearestMarker = null;
        const float rangeSquared = DetailRange * DetailRange;
        float nearestDistance = rangeSquared;
        foreach (var marker in markerWorldPos.FrameMarkers)
        {
            if (marker.cardId <= 0 || (cardDatabase != null && cardDatabase.GetCardById(marker.cardId) == null)) continue;
            float distance = (marker.worldPosition - markerWorldPos.CameraPosition).sqrMagnitude;
            if (marker.cardId == activeCard)
            {
                if (distance <= rangeSquared)
                {
                    lastSeen = now;
                    isBack = marker.isBack;
                    return;
                }
                sawActiveCard = true;
            }
            if (distance > nearestDistance) continue;
            nearestDistance = distance;
            nearestMarker = marker;
        }

        if (activeCard > 0 && !sawActiveCard) return;
        isBack = nearestMarker != null && nearestMarker.isBack;
        UpdateCandidate(nearestMarker?.cardId ?? -1);
        if (IsDetailMode) lastSeen = now;
    }

    internal static Vector3 GetDetailMarkerPosition(MarkerPositionResult marker)
    {
        if (!marker.isBack) return marker.worldPosition;
        return marker.worldPosition + marker.worldRotation * MarkerToCard * Vector3.up * BackToFrontMarkerHeight;
    }

    private void UpdateCandidate(int cardId)
    {
        if (cardId != candidateId || cardId <= 0)
        {
            candidateId = cardId;
            consecutiveFrames = cardId > 0 ? 1 : 0;
            phaseStart = Time.unscaledTime;
        }
        else if (consecutiveFrames < RequiredFrames)
        {
            phaseDuration = Mathf.Clamp(Time.unscaledTime - phaseStart, 0.04f, 0.5f);
            phaseStart = Time.unscaledTime;
            consecutiveFrames++;
        }
        DetailCardId = consecutiveFrames >= 2 ? cardId : -1;
        if (debug2 != null) debug2.text = IsDetailMode ? "detailMode" : $"Not Detail{consecutiveFrames}";
    }

    public void ShowDetailOn(Transform anchor)
    {
        int cardId = DetailCardId;
        if (anchor == null || cardId <= 0 || detailPrefab == null || cardDatabase == null ||
            artworkByCard == null || cardId > artworkByCard.Length)
        {
            fadingOut = detailView != null && detailView.activeSelf;
            displayedAnchor = null;
            displayedCardId = -1;
            return;
        }
        if (detailView != null && displayedAnchor == anchor && displayedCardId == cardId)
        {
            UpdateViewPose(anchor);
            UpdateReveal(Time.unscaledDeltaTime);
            return;
        }

        var card = cardDatabase.GetCardById(cardId);
        if (card == null) return;
        fadingOut = false;
        if (detailView == null)
        {
            detailView = Instantiate(detailPrefab);
            viewFade = detailView.AddComponent<CanvasGroup>();
            var cardCanvas = detailView.transform.Find("Canvas");
            revealMask = cardCanvas.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            illustrationFade = cardCanvas.Find("Illust").gameObject.AddComponent<CanvasGroup>();
            descriptionFade = detailView.transform.Find("Explane").gameObject.AddComponent<CanvasGroup>();
            descriptionFade.blocksRaycasts = false;
            var markerCenter = (RectTransform)cardCanvas.Find("Marker");
            markerOffset = detailView.transform.InverseTransformPoint(markerCenter.TransformPoint(markerCenter.rect.center));
            markerOffset = Vector3.Scale(markerOffset, detailView.transform.localScale) + Vector3.forward * 0.002f;
        }

        PopulateCardFace(revealMask.transform, card);
        string ability = card.keywords == CardKeyword.None ? "이 카드는 특수능력이 없습니다" : card.description;
        descriptionFade.GetComponentInChildren<TMP_Text>(true).text = $"특수능력\n\n- {ability}";

        illustrationFade.alpha = isBack ? 0f : 1f;
        UpdateViewPose(anchor);
        UpdateReveal(0f);
        detailView.SetActive(true);
        displayedAnchor = anchor;
        displayedCardId = cardId;
    }

    internal RectTransform CreateTutorialCard(Transform parent)
    {
        var face = (RectTransform)Instantiate(detailPrefab.transform.Find("Canvas"), parent, false);
        face.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        face.localScale = Vector3.one * (0.07f / (face.rect.width * parent.lossyScale.x));
        face.GetComponent<UnityEngine.UI.GraphicRaycaster>().enabled = false;
        return face;
    }

    internal void PopulateCardFace(Transform canvas, CardData card)
    {
        var artwork = artworkByCard != null && card.cardId > 0 && card.cardId <= artworkByCard.Length
            ? artworkByCard[card.cardId - 1] : default;
        canvas.Find("Illust").GetComponent<UnityEngine.UI.Image>().sprite = artwork.illustration != null ? artwork.illustration : card.illustration;
        canvas.Find("Marker").GetComponent<UnityEngine.UI.Image>().sprite = artwork.frontMarker;
        bool unit = card.cardType == CardType.Unit;
        canvas.Find("AT").GetComponent<TMP_Text>().text = unit ? card.attack.ToString() : "";
        canvas.Find("HP").GetComponent<TMP_Text>().text = unit ? card.health.ToString() : "";
        canvas.Find("MN").GetComponent<TMP_Text>().text = card.CostAsRoman;
    }

    private void UpdateViewPose(Transform anchor)
    {
        Quaternion rotation = anchor.rotation * MarkerToCard * detailPrefab.transform.localRotation;
        detailView.transform.SetPositionAndRotation(anchor.position - rotation * markerOffset, rotation);
    }

    private void UpdateReveal(float delta)
    {
        float elapsed = Time.unscaledTime - phaseStart;
        float fraction = IsDetailMode ? 1f : Mathf.Min(0.99f,
            (consecutiveFrames - 2 + Mathf.Clamp01(elapsed / phaseDuration)) * 0.5f);
        revealMask.padding = new Vector4(0f, 0f, 0f, revealMask.rectTransform.rect.height * (1f - fraction));
        viewFade.alpha = fraction;
        illustrationFade.alpha = Mathf.MoveTowards(illustrationFade.alpha, isBack ? 0f : 1f, delta / IllustrationFadeTime);
        descriptionFade.alpha = IsDetailMode ? Mathf.Clamp01(elapsed / DescriptionFadeTime) : 0f;
    }

    private void UpdateFadeOut(float delta)
    {
        if (!fadingOut) return;
        viewFade.alpha = Mathf.MoveTowards(viewFade.alpha, 0f, delta / HideFadeTime);
        if (viewFade.alpha > 0f) return;
        detailView.SetActive(false);
        fadingOut = false;
    }

    private void OnDisable()
    {
        UpdateCandidate(-1);
        ShowDetailOn(null);
        if (detailView != null) detailView.SetActive(false);
        fadingOut = false;
    }

    private void OnDestroy()
    {
        if (detailView != null) Destroy(detailView);
    }
}
