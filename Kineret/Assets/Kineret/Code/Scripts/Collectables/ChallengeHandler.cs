using System.Collections;
using VolumetricClouds3;
using UnityEngine;

// Order matters: GameDestinationLoader maps a challenge by its index in
// LocationsManager.Challenges via (ChallengeType)challenge, so this must match
// the order of ChallengeDataList in GameData.json.
/// <summary>
/// starboard (right), port (wind comming from the left)
/// </summary>
public enum ChallengeType { Clouds, Birds, StarboardWind, PortWind, BlackBirds, Raft, ForestFire, Plane }
[System.Serializable]
public struct ChallengeData
{
    public ChallengeType Challenge;
    public float Duration;
}

public class ChallengeHandler : CollectableHandler
{
    private static readonly int CloudBaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int CloudVertexColorStrengthId = Shader.PropertyToID("_VertexColorStrength");
    private static readonly int VolCloudTransformId = Shader.PropertyToID("_CloudTransform");
    private static readonly int VolCloudCoverageId = Shader.PropertyToID("_Coverage");


    [SerializeField] protected PopupData _failPopupData;
    //[SerializeField] protected SkyCloud _cloudVisualPrefab;
    [SerializeField] protected BirdFlockChallengeVisual _blackBirdsVisualPrefab;
    [SerializeField] protected BirdFlockChallengeVisual _birdsVisualPrefab;
    [SerializeField] private GameObject _windVisualPrefab;
    [SerializeField] private GameObject _raftVisualPrefab;
    [SerializeField] private GameObject _fireVisualPrefab;

    /// <summary>The challenge being played now, so two never run on top of each other.</summary>
    private static ChallengeHandler _running;

    private Transform _playerTransform;
    private ChallengeData _challengeData;
    private Challenge _challenge;
    private BirdFlockChallengeVisual _birdsVisual;
    private GameObject _windVisual;
    private GameObject _sightingTarget;
    private AirEnvironmentObject _markedAircraft;
    private float _secondsThreshold;

    public void Init(ChallengeData challengeData, PopupTextData failPopupData, CollectableData collectableData, PopupTextData collectPopupData, PopupTextData notificationPopupData = new PopupTextData())
    {
        Init(collectableData, collectPopupData, notificationPopupData);
        _secondsThreshold = GameSettingsManager.GetFloat("Game Settings", "ChallengeRadioSilenceProximityThreshold", 10f);

        _challengeData = challengeData;

        _failPopupData.PopupTextData = failPopupData;
        InitPopup(ref _failPopupData, failPopupData);
        _notifyColor = Color.blue;
    }
    protected override void CheckCollectRange(Vector3 delta)
    {
        //Overrides to not run base.CheckCollectRange
    }

    protected override void HandlePlayerMoved(Transform playerTransform)
    {
        if (_playerTransform == null) { _playerTransform = playerTransform; }

        if (gameObject.activeInHierarchy && !GameManager.IsPlayerCloseToAChallenge)
            UpdatePlayerDistanceToChallenge(playerTransform);

        base.HandlePlayerMoved(playerTransform);
    }
    protected override void HandleLegStart(int leg)
    {
        base.HandleLegStart(leg);

        //Already in the world when the player gets there, instead of popping into view.
        if (leg == Leg && _sightingTarget == null) { SpawnSightingTarget(); }
    }

    /// <summary>The collect button is what the player presses on seeing the target.</summary>
    protected override void Collect()
    {
        if (GameManager.IsGamePaused || !(_challenge is SightingChallenge sighting)) { return; }

        if (IsTargetInView()) { sighting.OnTargetSpotted(); }
    }

    protected override void Notify(bool visualsOn)
    {
        if (_hasNotified) return;
        if (_running != null || GameManager.IsGamePaused) return;
        _running = this;
        _hasNotified = true;
        LoadPopup_EC.RaiseEvent(_notificationPopupData);
        StartCoroutine(ChallengeCoroutine(_challengeData.Duration));
    }

    private void UpdatePlayerDistanceToChallenge(Transform playerTransform)
    {
        Vector3 playerXZ = new Vector3(playerTransform.position.x, 0f, playerTransform.position.z);
        Vector3 challengeXZ = new Vector3(transform.position.x, 0f, transform.position.z);
        float distance = Vector3.Distance(playerXZ, challengeXZ);

        PlayerMovementHandler playerMovementHandler = playerTransform.GetComponent<PlayerMovementHandler>();
        if (playerMovementHandler == null) { Debug.LogError("Player Movement Handler is null"); return; }

        float playerSpeed = playerMovementHandler.CurrentMoveSpeed;
        if (playerSpeed <= 0) return;

        float timeToReachChallenge = distance / playerSpeed;
        if (timeToReachChallenge <= _secondsThreshold)
            GameManager.SetIsPlayerCloseToAChallenge(true);
    }

    /// <summary>
    /// Hitting any bird fails the challenge right away and throws the player back to behind where
    /// the challenge started, so the setback is unmistakable and they have to fly the stretch again.
    /// </summary>
    private void HandleBirdsHit()
    {
        if (_challenge == null || _challenge.HasFailed) { return; }

        _challenge.OnPlayerCollided();

        float pushback = GameSettingsManager.GetFloat("Game Settings", "BirdsFailPushbackDistance", 2000f);
        _playerTransform.position = _challenge.PlayerStartPosition - GetRouteDirection() * pushback;
    }

    /// <summary>Flat direction from the player toward the destination they are flying to.</summary>
    private Vector3 GetRouteDirection()
    {
        Vector3 routeDirection = GameManager.CurrentDestination.position - _playerTransform.position;
        routeDirection.y = 0f;

        return routeDirection.sqrMagnitude < 0.001f ? Vector3.zero : routeDirection.normalized;
    }

    /// <summary>
    /// Puts the flock on the route directly ahead of the player, at their current altitude, so
    /// staying on course flies straight into it.
    ///
    /// The challenge marker's own position is not used: it sits off to the side of the route line
    /// by a random Min/MaxVariancePointDistance (2000-4500 units per config.ini, in
    /// GameDestinationLoader.GenerateLegCollectables), and it is a full NotificationRange away when
    /// the challenge fires. The player travels legDistance/LegDuration,
    /// roughly 670 units per second, so a flock placed at the marker would still be ahead of them
    /// when the challenge was already scored. The spawn distance below is instead matched to the
    /// challenge Duration in GameData.json, so the encounter always lands inside the window.
    /// Raising one without the other breaks the challenge, so keep them in step.
    /// </summary>
    private Vector3 GetFlockPosition(bool isBirdChallenge)
    {
        Vector3 playerPosition = _playerTransform.position;
        Vector3 routeDirection = GetRouteDirection();

        if (routeDirection == Vector3.zero)
        {
            return new Vector3(transform.position.x, playerPosition.y, transform.position.z);
        }

        float spawnDistance = 1;
        if (isBirdChallenge)
            spawnDistance = GameSettingsManager.GetFloat("Game Settings", "BirdsSpawnDistance", 6750f);
        else
            spawnDistance = GameSettingsManager.GetFloat("Game Settings", "WindSpawnDistance", 7750f);

        return playerPosition + routeDirection * spawnDistance;
    }

    private IEnumerator ChallengeCoroutine(float duration)
    {
        _challenge = null;
        //SkyCloud cloudVisual = null;
        RaymarchedClouds volCloudVisual = null;

        switch (_challengeData.Challenge)
        {
            case ChallengeType.Clouds:
                //cloudVisual = Instantiate(_cloudVisualPrefab, transform.position + Vector3.up * 1300f, Quaternion.identity, transform);
                //StartCoroutine(FadeInCloud(cloudVisual, 2f));

                _challenge = new CloudChallenge(_playerTransform);
                volCloudVisual = Camera.main.GetComponent<RaymarchedClouds>();
                StartCoroutine(FadeInVolumetricCloud(volCloudVisual, 8f));
                break;
            case ChallengeType.StarboardWind:
            case ChallengeType.PortWind:
                _challenge = new WindChallenge(_playerTransform.position, GameManager.CurrentDestination.position, _challengeData.Challenge);
                _windVisual = Instantiate(_windVisualPrefab, GetFlockPosition(false), GetWindRotation(_challengeData.Challenge), transform);
                break;
            case ChallengeType.Birds:
                _challenge = new BirdChallenge(_playerTransform.position);
                _birdsVisual = Instantiate(_birdsVisualPrefab, GetFlockPosition(true), Quaternion.identity, transform);
                _birdsVisual.OnPlayerHit += HandleBirdsHit;
                break;
            case ChallengeType.BlackBirds:
                _challenge = new BirdChallenge(_playerTransform.position);
                _birdsVisual = Instantiate(_blackBirdsVisualPrefab, GetFlockPosition(true), Quaternion.identity, transform);
                _birdsVisual.OnPlayerHit += HandleBirdsHit;
                break;
            case ChallengeType.Raft:
            case ChallengeType.ForestFire:
            case ChallengeType.Plane:
                PlaceSightingTarget();
                visuals.SetActive(false); //The marker sits on the target and would cover it.
                _challenge = new SightingChallenge(_playerTransform.position);
                _isCollectable = true;
                break;
        }

        AudioManager.Instance.PlayChallengeNarration(_challengeData.Challenge);

        float timePassed = 0;

        while (true)
        {
            if (duration <= timePassed) break;
            if (_challenge.HasFailed || _challenge.HasSucceeded) break;
            if (!GameManager.IsGamePaused)
            {
                timePassed += Time.deltaTime;
            }

            yield return null;
        }

        bool result = _challenge.WasSuccessful(_playerTransform.position);
        //Debug.LogError(@$"Challenge {_challengeData.Challenge} completed with result: {result}");
        _wasCollected = true;
        _isCollectable = false;
        _running = null;

        if (_sightingTarget != null)
        {
            Destroy(_sightingTarget, SightingTargetLingerSeconds);
        }

        if (volCloudVisual != null)
        {
            StartCoroutine(FadeOutVolumetricCloud(volCloudVisual, 5));
        }

        if (_birdsVisual != null)
        {
            _birdsVisual.OnPlayerHit -= HandleBirdsHit;
            Destroy(_birdsVisual.gameObject);
            _birdsVisual = null;
        }
        if (_windVisual != null)
        {
            Destroy(_windVisual.gameObject);
            _windVisual = null;
        }

        if (result)
        {
            LoadPopup_EC.RaiseEvent(_collectPopupData);
            EventsRelay.OnScoreGain.Invoke(_collectableData.MaxScore);
            AudioManager.Instance.PlayPointCollected();
        }
        else
        {
            LoadPopup_EC.RaiseEvent(_failPopupData);
        }

        visuals.SetActive(false);
        OnDisable();
    }

    #region Sighting challenges (raft, forest fire, plane)

    //The target stays behind for a while, so it does not vanish in front of the player.
    private const float SightingTargetLingerSeconds = 30f;

    private void SpawnSightingTarget()
    {
        GameObject prefab;
        float scale;
        switch (_challengeData.Challenge)
        {
            case ChallengeType.Raft:
                prefab = _raftVisualPrefab;
                scale = GameSettingsManager.GetFloat("Game Settings", "RaftScale", 200f);
                break;
            case ChallengeType.ForestFire:
                prefab = _fireVisualPrefab;
                scale = GameSettingsManager.GetFloat("Game Settings", "ForestFireScale", 150f);
                break;
            default:
                return; //Planes already fly in the scene, see AirObjectsManager.
        }

        _sightingTarget = Instantiate(prefab, transform.position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), transform);
        _sightingTarget.transform.localScale = Vector3.one * scale;
        PlaceSightingTarget();
    }

    /// <summary>Called again when the challenge starts, because the terrain under a fire streams in late.</summary>
    private void PlaceSightingTarget()
    {
        if (_sightingTarget == null) { return; }

        Vector3 position = transform.position;
        if (_challengeData.Challenge == ChallengeType.Raft)
        {
            position.y = KineretLakeMap.WaterY + RaftFreeboard * _sightingTarget.transform.localScale.y;
        }
        else if (MapShapePath.TrySampleGround(position, out float ground))
        {
            position.y = ground;
        }
        _sightingTarget.transform.position = position;
    }

    //The raft model's origin is on its deck and it is 0.36 thick, so this leaves about half above water.
    private const float RaftFreeboard = 0.2f;

    /// <summary>
    /// Where the minimap marks this challenge, from the start of its leg until it is over.
    /// Planes cross the sky all the time, so one is marked only once the player is asked to find it.
    /// </summary>
    public bool TryGetSightingPosition(out Vector3 position)
    {
        position = transform.position;

        if (_challengeData.Challenge != ChallengeType.Plane)
        {
            return _isActive && !_wasCollected && _sightingTarget != null;
        }

        if (_running != this) { return false; }

        //Stays on the same plane, so the marker does not jump around while the player turns to it.
        if (_markedAircraft == null) { _markedAircraft = FindAircraftNearestToView(); }
        if (_markedAircraft == null) { return false; }

        position = _markedAircraft.transform.position;
        return true;
    }

    private static AirEnvironmentObject FindAircraftNearestToView()
    {
        Transform view = Camera.main.transform;
        AirEnvironmentObject nearest = null;
        float smallestAngle = float.MaxValue;

        foreach (AirEnvironmentObject aircraft in AirObjectsManager.ActiveAircrafts)
        {
            float angle = Vector3.Angle(view.forward, aircraft.transform.position - view.position);
            if (angle >= smallestAngle) { continue; }
            smallestAngle = angle;
            nearest = aircraft;
        }
        return nearest;
    }

    private bool IsTargetInView()
    {
        Camera view = Camera.main;

        if (_challengeData.Challenge == ChallengeType.Plane)
        {
            foreach (AirEnvironmentObject aircraft in AirObjectsManager.ActiveAircrafts)
            {
                if (SightingView.TryGetBounds(aircraft.gameObject, out Bounds aircraftBounds) &&
                    SightingView.IsVisible(view, aircraftBounds))
                {
                    return true;
                }
            }
            return false;
        }

        return _sightingTarget != null &&
               SightingView.TryGetBounds(_sightingTarget, out Bounds bounds) &&
               SightingView.IsVisible(view, bounds);
    }

    #endregion

    // offset from its forward axis. Tweak this if the model still looks slightly off.
    [SerializeField] private float _windVisualYawOffset = 15f;

    /// <summary>
    /// World rotation that points the wind visual the same way the wind pushes the player,
    /// </summary>
    private Quaternion GetWindRotation(ChallengeType type)
    {
        PlayerMovementHandler player = _playerTransform.GetComponent<PlayerMovementHandler>();
        Transform yaw = player.YawBody;

        // Starboard wind pushes the player left (-right), port wind pushes right (+right)
        Vector3 windDirection = type == ChallengeType.StarboardWind ? -yaw.right : yaw.right;
        windDirection.y = 0f;

        return Quaternion.LookRotation(windDirection.normalized, Vector3.up) * Quaternion.Euler(0f, _windVisualYawOffset, 0f);
    }

    #region deprecated collision-able clouds

    //private void OnTriggerEnter(Collider other)
    //{
    //    if (!other.CompareTag("Player")) { return; }

    //    switch (_challengeData.Challenge)
    //    {
    //        case ChallengeType.Clouds:
    //            _challenge?.OnPlayerCollided();
    //            break;
    //    }
    //}

    //private IEnumerator FadeInCloud(SkyCloud cloud, float duration)
    //{
    //    MeshRenderer renderer = cloud.GetComponent<MeshRenderer>();

    //    if (renderer == null)
    //        yield break;

    //    Material material = renderer.material;

    //    // Save the original value so the cloud looks exactly as intended afterward.
    //    float originalVertexColorStrength = material.GetFloat(CloudVertexColorStrengthId);

    //    // Prevent vertex color from contributing opacity during the fade.
    //    material.SetFloat(CloudVertexColorStrengthId, 0f);

    //    Color color = material.GetColor(CloudBaseColorId);
    //    color.a = 0f;
    //    material.SetColor(CloudBaseColorId, color);

    //    float timePassed = 0f;

    //    while (timePassed < duration)
    //    {
    //        timePassed += Time.deltaTime;

    //        float t = Mathf.Clamp01(timePassed / duration);

    //        color.a = t;
    //        material.SetColor(CloudBaseColorId, color);

    //        yield return null;
    //    }

    //    // Restore the original appearance.
    //    color.a = 1f;
    //    material.SetColor(CloudBaseColorId, color);
    //    material.SetFloat(CloudVertexColorStrengthId, originalVertexColorStrength);
    //}
    #endregion

    private IEnumerator FadeInVolumetricCloud(RaymarchedClouds cloud, float duration)
    {
        Material material = cloud.materialUsed;

        material.SetFloat(VolCloudCoverageId, -1);
        cloud.enabled = true;

        Vector4 current = material.GetVector(VolCloudTransformId);
        material.SetVector(VolCloudTransformId, new(_playerTransform.position.y, current.y, current.z, current.w));

        float timePassed = 0f;

        while (timePassed < duration)
        {
            timePassed += Time.deltaTime;

            float t = timePassed / duration - 1;

            material.SetFloat(VolCloudCoverageId, t);

            yield return null;
        }
    }

    private IEnumerator FadeOutVolumetricCloud(RaymarchedClouds cloud, float duration)
    {
        Material material = cloud.materialUsed;

        float timePassed = 0f;
        while (timePassed < duration)
        {
            timePassed += Time.deltaTime;

            float t = Mathf.Lerp(0, -1.2f, timePassed / duration);

            material.SetFloat(VolCloudCoverageId, t);

            yield return null;
        }

        cloud.enabled = false;
    }
}

public abstract class Challenge
{
    protected Vector3 _playerStartPosition;
    protected Vector3 _destinationPosition;

    /// <summary>Where the player was when the challenge was triggered.</summary>
    public Vector3 PlayerStartPosition => _playerStartPosition;

    /// <summary>True once the challenge is already lost, so it can end before its duration runs out.</summary>
    public virtual bool HasFailed => false;

    /// <summary>True once the challenge is already won, so it can end before its duration runs out.</summary>
    public virtual bool HasSucceeded => false;

    public Challenge(Vector3 playerStartPosition, Vector3 destinationPosition)
    {
        _playerStartPosition = playerStartPosition;
        _destinationPosition = destinationPosition;
    }

    public virtual void OnPlayerCollided()
    {
        // Default implementation does nothing
    }

    public abstract bool WasSuccessful(Vector3 playerEndPosition);
}

public class BirdChallenge : Challenge
{
    private bool _playerHitFlock;

    public BirdChallenge(Vector3 playerStartPosition) : base(playerStartPosition, Vector3.zero)
    {
        _playerHitFlock = false;
    }

    public override bool HasFailed => _playerHitFlock;

    public override void OnPlayerCollided()
    {
        if (_playerHitFlock) { return; }

        _playerHitFlock = true;
    }
    public override bool WasSuccessful(Vector3 playerEndPosition)
    {
        return !_playerHitFlock;
    }
}
/// <summary>Won by pressing the button while the target is in the camera, lost when time runs out.</summary>
public class SightingChallenge : Challenge
{
    private bool _spotted;

    public SightingChallenge(Vector3 playerStartPosition) : base(playerStartPosition, Vector3.zero) { }

    public override bool HasSucceeded => _spotted;

    public void OnTargetSpotted() { _spotted = true; }

    public override bool WasSuccessful(Vector3 playerEndPosition) { return _spotted; }
}
public class CloudChallenge : Challenge
{
    //public bool _playerEnteredClouds;
    //private Transform _playerTranformPointer;

    //public override void OnPlayerCollided()
    //{
    //    if (_playerEnteredClouds) { return; }

    //    _playerEnteredClouds = true;
    //}

    public CloudChallenge(Transform playerTransform) : base(playerTransform.position, Vector3.zero)
    {
        //_playerTranformPointer = playerTransform;
        //_playerEnteredClouds = false;
    }

    public override bool WasSuccessful(Vector3 playerEndPosition)
    {
        //return !_playerEnteredClouds;
        //if (!_playerTranformPointer) { Debug.LogError("Player Transform pointer is null"); return false; }

        float requiredCloudDistance = 50; //get from file
        float diff = Mathf.Abs(playerEndPosition.y - PlayerStartPosition.y);
        return diff > requiredCloudDistance;
    }
}
public class WindChallenge : Challenge
{
    public WindChallenge(Vector3 playerStartPosition, Vector3 destinationPosition, ChallengeType type)
        : base(playerStartPosition, destinationPosition)
    {
        EventsRelay.OnWindEvent.Invoke(type, true);
    }

    public override bool WasSuccessful(Vector3 playerEndPosition)
    {
        float requiredTravelDistance = GameSettingsManager.GetFloat("Game Settings", "RequiredTravelDistance", 1000);
        EventsRelay.OnWindEvent.Invoke(ChallengeType.StarboardWind, false);

        Vector3 startDiff = _destinationPosition - _playerStartPosition;
        Vector3 endDiff = _destinationPosition - playerEndPosition;
        return startDiff.sqrMagnitude > endDiff.sqrMagnitude + requiredTravelDistance;
    }

}