using System.Collections;
using UnityEngine;

public class InterestPointHandler : CollectableHandler
{
    //[SerializeField] protected GameObject ForestVisuals;
    //[SerializeField] protected GameObject MountainVisuals;
    [SerializeField] protected PopupData infoPopupData;
    [SerializeField] private System.Collections.Generic.List<SpriteRenderer> InterestPointSpriteCollection;

    [Header("Interest Point Colors")]
    [SerializeField] Color32 _forestColor = new Color32(84, 254, 81, 255);
    [SerializeField] Color32 _mountainColor = new Color32(81, 178, 248, 255);
    [SerializeField] Color32 _caveColor = new Color32(101, 217, 0, 1);
    [SerializeField] Color32 _valleyColor = new Color32(255, 184, 0, 1);
    [SerializeField] Color32 _reserveColor = new Color32(0, 191, 165, 1);
    [SerializeField] Color32 _riverColor = new Color32(0, 159, 255, 1);

    [Header("Marker Parts")]
    [Tooltip("Parts of the marker that sit outside the billboarded badge and must be shown with it: the stem and the ground base.")]
    [SerializeField] private System.Collections.Generic.List<GameObject> _markerParts;

    private bool _hasInitPlayerPositionCollected = false;
    private Vector3 _initPlayerPosition;
    private string _audioClipName;
    private string _myMapIconName;
    private bool _isMarkerShown;
    private bool _hasAccurateGround;

    public void Init(InterestPointData interestPoint, InfoCollectableData collectableData)
    {
        _audioClipName = interestPoint.Data.AudioClipName;
        _myMapIconName = interestPoint.Data.IconImageName;

        if (_myMapIconName != null)
        {
            switch (_myMapIconName)
            {
                case "Icon-Route-Forest":
                    SetInterestPointSpriteColor(_forestColor);
                    break;
                case "Icon-Route-Mountain":
                    SetInterestPointSpriteColor(_mountainColor);
                    break;
                case "Icon-Route-Cave":
                    SetInterestPointSpriteColor(_caveColor);
                    break;
                case "Icon-Route-Valley":
                    SetInterestPointSpriteColor(_valleyColor);
                    break;
                case "Icon-Route-Reserve":
                    SetInterestPointSpriteColor(_reserveColor);
                    break;
                case "Icon-Route-River":
                    SetInterestPointSpriteColor(_riverColor);
                    break;
                default:
                    break;
            }
        }

        Init(collectableData.RangeData, collectableData.CollectionPopup, collectableData.NotificationPopup);
        infoPopupData.PopupTextData = collectableData.InfoPopup;
        infoPopupData.IconSprite = interestPoint.Icon;

        infoPopupData.PopupTextData.TextData.HebTitle = interestPoint.Data.Name.HebText;
        infoPopupData.PopupTextData.TextData.HebDescription = interestPoint.Data.InfoText.HebText;
        _collectPopupData.PopupTextData.TextData.HebDescription = interestPoint.Data.CollectText.HebText;
        infoPopupData.PopupTextData.TextData.EngTitle = interestPoint.Data.Name.EngText;
        infoPopupData.PopupTextData.TextData.EngDescription = interestPoint.Data.InfoText.EngText;
        _collectPopupData.PopupTextData.TextData.EngDescription = interestPoint.Data.CollectText.EngText;

        _isActive = true;
        SetMarkerVisible(false);

        //Best effort while the legacy full-map terrain is still active and covers the whole country.
        TrySnapToGround();
    }

    /// <summary>
    /// Puts the marker's base on the terrain instead of the height in GameData.json, where
    /// WorldPosition.y is a leftover placeholder: ten of the sixteen points carry the same 950, so
    /// the Hermon and the Kinneret shore are authored at one height. Only GeoPosition, which gives
    /// the marker its X and Z, is real data.
    ///
    /// The ground is sampled at load, when the legacy full-map terrain still covers every point and
    /// gives a coarse height, and again just before the marker is first shown, by when the streamed
    /// tile under it has arrived and gives the accurate one. The height is frozen only once a
    /// sample has actually succeeded on a marker that is on screen, so a visible marker never
    /// drifts, and a point whose tile had not streamed in yet is not left stuck on the placeholder.
    /// </summary>
    private void TrySnapToGround()
    {
        if (_hasAccurateGround) { return; }

        if (!MapShapePath.TrySampleGround(transform.position, out float ground)) { return; }

        Vector3 position = transform.position;

        //The marker is authored around its own origin: the ground base hangs 350 units below it
        //and the badge floats 1750 above it. Lifting the origin by that much drops the base
        //exactly onto the terrain and keeps the authored proportions.
        position.y = ground + GameSettingsManager.GetFloat("Game Settings", "InterestPointGroundOffset", 350f);
        transform.position = position;

        _hasAccurateGround = _isMarkerShown;
    }

    /// <summary>
    /// The stem and the ground base live outside the billboarded badge, so they are shown and
    /// hidden alongside it rather than with it.
    /// </summary>
    private void SetMarkerVisible(bool isVisible)
    {
        visuals.SetActive(isVisible);

        if (_markerParts == null) { return; }

        foreach (GameObject part in _markerParts)
        {
            if (part != null) { part.SetActive(isVisible); }
        }
    }

    protected override void Collect()
    {
        //base.Collect();
        //StartCoroutine(LoadInfoPopup(_collectPopupData.PopupTextData.Duration));
        //AudioManager.Instance.PlayInterestPointNarration();
    }

    protected override void UpdateVisual(string spriteStreamingName)
    {
        SpriteRenderer renderer = visuals.GetComponent<SpriteRenderer>();
        Sprite sprite;
        if (!LocationsManager.TryGetIconImageData(_myMapIconName, out sprite))
        {
            Debug.LogError($"Failed to pull image data for interest point icon: {_myMapIconName}");
        }
        renderer.sprite = sprite;
    }

    protected override void Notify(bool visualsOn)
    {
        //Settles on the real terrain height before it is ever seen.
        _isMarkerShown = true;
        TrySnapToGround();

        SetMarkerVisible(!visualsOn);//this is marked not as it's alawys sent as false.

        //Narration only, the icon still appears. _hasNotified stays false while the window is shut,
        //so the point keeps its narration for the next leg instead of being used up in silence.
        if (!GameManager.AreInterestPointsOpen) return;

        base.Notify(visualsOn);
        if (!string.IsNullOrEmpty(_audioClipName))
        {
            AudioManager.Instance.PlayInterestPointNarration(_audioClipName);
            //MapShapesManager.Instance.Show(_audioClipName);

            //if (_audioClipName == "IP-Meron")
            //{
            //    if (MountainVisuals == null)
            //        Debug.LogError("MountainVisuals is not assigned in InterestPointHandler.");
            //    else
            //        MountainVisuals.SetActive(true);
            //}
            //else
            //{
            //    if (ForestVisuals == null)
            //        Debug.LogError("ForestVisuals is not assigned in InterestPointHandler.");
            //    else
            //        ForestVisuals.SetActive(true);
            //}
        }
    }

    protected override void HandlePlayerMoved(Transform playerTransform)
    {
        base.HandlePlayerMoved(playerTransform);

        //A marker shown before its terrain tile arrived is still on the GameData.json placeholder.
        //Notify is not called again once it has fired, so the retry lives here and stops the moment
        //a sample lands.
        if (_isMarkerShown && !_hasAccurateGround) { TrySnapToGround(); }

        if (!_hasInitPlayerPositionCollected)
        {
            _initPlayerPosition = playerTransform.position;
            _hasInitPlayerPositionCollected = true;
        }

        if (gameObject.activeInHierarchy && _initPlayerPosition != null)
        {
            float heightOffset = playerTransform.position.y - _initPlayerPosition.y;
            float scaleFactor = 0.5f; //Ranges increase/decrease by 0.5 units of height offset
            SetRangesByHeightOffset(heightOffset, scaleFactor);
        }
    }

    //Overrides for them to do nothing
    protected override void HandleLegStart(int leg)
    {

    }

    private void SetInterestPointSpriteColor(Color newColor)
    {
        foreach (SpriteRenderer spriteRenderer in InterestPointSpriteCollection)
            if (spriteRenderer != null)
                spriteRenderer.color = newColor;
    }

    private IEnumerator LoadInfoPopup(float delay)
    {
        yield return new WaitForSeconds(delay);
        LoadPopup_EC.RaiseEvent(infoPopupData);
    }
}
