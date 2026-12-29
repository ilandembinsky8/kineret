using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using System;

public class GameDestinationLoader : MonoBehaviour
{
    [SerializeField] private GameManager gameManager;
    [SerializeField] private PlayerMovementHandler player;
    [SerializeField] private WaypointPathController path;
    [SerializeField] private Vector2 terrainCenterXZ = new Vector2(50000f, 44707f);

    [Header("Prefabs")]
    [SerializeField] private DestinationHandler destinationPrefab;
    [SerializeField] private InterestPointHandler interestPointPrefab;
    [SerializeField] private CollectableHandler bonusPrefab;
    [SerializeField] private InfoPointHandler infoPointPrefab;
    [SerializeField] private ChallengeHandler challengePrefab;

    //Temp
    [Header("Collectiable")]
    [SerializeField] private DestinationCollectableData[] destinationCollectables;
    [SerializeField] private InfoCollectableData infoCollectable;
    [SerializeField] private InfoCollectableData interestCollectable;
    [SerializeField] private BonusCollectableData[] bonusCollectables;
    [SerializeField] private ChallengeCollectableData[] challenges;

    [Header("Challenge Testing")]
    [Tooltip("When enabled, every generated challenge uses the selected challenge type.")]
    public bool IsTesting;
    [SerializeField] private ChallengeType _challengeToTest = ChallengeType.StarboardWind;

    public DestinationHandler[] GetCurrentDestinations { get { return _destinations; } }
    private DestinationHandler[] _destinations;

    /// <summary>The raft, forest fire or plane challenge of this route. Null when there is none.</summary>
    public ChallengeHandler SightingChallenge { get; private set; }

    private void Awake()
    {
        //if (IsTesting)
        //{
        //    LocationsManager.DestinationCollectables = destinationCollectables;
        //    LocationsManager.InfoCollectable = infoCollectable;
        //    LocationsManager.InterestCollectable = interestCollectable;
        //    LocationsManager.BonusCollectables = bonusCollectables;
        //    LocationsManager.Challenges = challenges;
        //}

        GenerateDestinations();
        GenerateInterestPoints();
        GenerateRoute();
        gameManager.Destinations = _destinations;
    }

    private void GenerateDestinations()
    {
        _destinations = new DestinationHandler[LocationsManager.DestinationsCount];
        for (int i = 0; i < _destinations.Length; i++)
        {
            int destination = LocationsManager.SelectedDestinations[i];
            DestinationData destinationData = LocationsManager.GetDestination(destination);
            Vector3 position = GetDestinationWorldPosition(destinationData);
            DestinationHandler destinationHandler = Instantiate(destinationPrefab, position, Quaternion.identity);
            destinationHandler.Destination = destination;
            _destinations[i] = destinationHandler;
        }
    }

    private Vector3 GetDestinationWorldPosition(DestinationData destinationData)
    {
        double lat = destinationData.Data.GeoPosition.lat;
        double lon = destinationData.Data.GeoPosition.lon;

        float minLon = GameSettingsManager.GetFloat("Texture", "min_lon");
        float maxLon = GameSettingsManager.GetFloat("Texture", "max_lon");
        float minLat = GameSettingsManager.GetFloat("Texture", "min_lat");
        float maxLat = GameSettingsManager.GetFloat("Texture", "max_lat");

        float terrainWidth = GameSettingsManager.GetFloat("Texture", "width");
        float terrainHeight = GameSettingsManager.GetFloat("Texture", "height");

        float xNormalized = (float)((lon - minLon) / (maxLon - minLon));
        float zNormalized = (float)((lat - minLat) / (maxLat - minLat));

        float x = xNormalized * terrainWidth;
        float z = zNormalized * terrainHeight;

        float y = destinationData.Data.WorldPosition.y + GameSettingsManager.GetFloat("Route Settings", "LineStartingYBonus", -250);

        return new Vector3(x, y, z);
    }
    private Vector3 GetInterestPointWorldPosition(InterestPointData interestPointData)
    {
        double lat = interestPointData.Data.GeoPosition.lat;
        double lon = interestPointData.Data.GeoPosition.lon;

        float minLon = GameSettingsManager.GetFloat("Texture", "min_lon");
        float maxLon = GameSettingsManager.GetFloat("Texture", "max_lon");
        float minLat = GameSettingsManager.GetFloat("Texture", "min_lat");
        float maxLat = GameSettingsManager.GetFloat("Texture", "max_lat");

        float terrainWidth = GameSettingsManager.GetFloat("Texture", "width");
        float terrainHeight = GameSettingsManager.GetFloat("Texture", "height");

        float xNormalized = (float)((lon - minLon) / (maxLon - minLon));
        float zNormalized = (float)((lat - minLat) / (maxLat - minLat));

        float x = xNormalized * terrainWidth;
        float z = zNormalized * terrainHeight;

        float y = interestPointData.Data.WorldPosition.y;

        return new Vector3(x, y, z);
    }
    private void GenerateInterestPoints()
    {
        for (int i = 0; i < LocationsManager.InterestPoints.Count; i++)
        {
            InterestPointData interestPoint = LocationsManager.GetInterestPoint(i);
            InterestPointHandler interestPointHandler = Instantiate(interestPointPrefab, GetInterestPointWorldPosition(interestPoint), Quaternion.identity);
            interestPointHandler.Init(interestPoint, LocationsManager.InterestCollectable);
        }
    }

    private void GenerateRoute()
    {
        //Find the longest path
        float[] segemnts = new float[_destinations.Length];
        for (int i = 0; i < segemnts.Length; i++)
        {
            if (i == segemnts.Length - 1)
            {
                segemnts[i] = (_destinations[i].transform.position - _destinations[0].transform.position).sqrMagnitude;
                continue;
            }

            segemnts[i] = (_destinations[i].transform.position - _destinations[i + 1].transform.position).sqrMagnitude;
        }

        int minIndex = Array.IndexOf(segemnts, segemnts.Min());
        int middleDestinationIndex;
        if (minIndex - 1 < 0)
        {
            middleDestinationIndex = _destinations.Length - 1;
        }
        else
        {
            middleDestinationIndex = minIndex - 1;
        }

        DestinationHandler temp = _destinations[1];
        _destinations[1] = _destinations[middleDestinationIndex];
        _destinations[middleDestinationIndex] = temp;

        //Initialize destinations
        for (int i = 0; i < _destinations.Length; i++)
        {
            DestinationCollectableData destinationCollectable = LocationsManager.DestinationCollectables[i];
            _destinations[i].Leg = i;
            _destinations[i].Init(destinationCollectable.RangeData, destinationCollectable.CollectionPopup);
        }

        //Place Player
        Vector3 startPosition, direction;
        Vector3 firstDestinationPosition = _destinations[0].transform.position;


        if (GameSettingsManager.GetInt("Route Settings", "IsCenterStart", 0) == 0)
        {
            //Start in destinations line direction
            direction = (firstDestinationPosition - _destinations[1].transform.position).normalized;
            startPosition = firstDestinationPosition + (direction * GameSettingsManager.GetFloat("Route Settings", "FirstLegDistance", 20000));
        }
        else
        {
            //Start in center direction
            Vector3 terrainCenter = new Vector3(terrainCenterXZ.x, firstDestinationPosition.y, terrainCenterXZ.y);
            direction = (terrainCenter - firstDestinationPosition).normalized;
            startPosition = firstDestinationPosition + (direction * GameSettingsManager.GetFloat("Route Settings", "FirstLegDistance", 20000));
        }


        player.transform.position = startPosition + (Vector3.up * GameSettingsManager.GetFloat("Route Settings", "PlayerStartingYBonus", 500));
        player.YawBody.LookAt(new Vector3(firstDestinationPosition.x, player.transform.position.y, firstDestinationPosition.z));

        //Initialize the line path
        List<Vector3> waypoints = new(_destinations.Length + 1)
        {
            startPosition
        };

        for (int i = 0; i < _destinations.Length; i++)
        {
            waypoints.Add(_destinations[i].transform.position);
        }
        path.Init(waypoints, player.transform);

        //Generate Collectables
        List<int> bonusIndices = new List<int>();
        for (int i = 0; i < LocationsManager.BonusCollectables.Length; i++)
        {
            bonusIndices.Add(i);
        }

        int bonusIndex;
        Vector3 start, end;

        float[] clearLegPercentagers = new float[_destinations.Length];
        for (int i = 0; i < clearLegPercentagers.Length; i++)
        {
            clearLegPercentagers[i] = GameSettingsManager.GetFloat("Route Settings", $"Leg{i + 1}ClearPercentage", 0.3f);
        }

        bool hasSighting = TryPlanSighting(waypoints, clearLegPercentagers, out SightingPlan sighting);
        List<int>[] challengesPerLeg = AssignChallengesToLegs(_destinations.Length, hasSighting ? sighting.Leg : -1);

        for (int i = 0; i < _destinations.Length; i++)
        {
            end = waypoints[i + 1];
            start = waypoints[i] + (end - waypoints[i]) * clearLegPercentagers[i];

            //Refill the pools once exhausted, so fewer collectables than legs still works.
            if (bonusIndices.Count == 0)
            {
                for (int j = 0; j < LocationsManager.BonusCollectables.Length; j++)
                {
                    bonusIndices.Add(j);
                }
            }

            bonusIndex = bonusIndices[UnityEngine.Random.Range(0, bonusIndices.Count)];
            bonusIndices.Remove(bonusIndex);

            GenerateLegCollectables(start, end, challengesPerLeg[i], hasSighting && sighting.Leg == i ? sighting : (SightingPlan?)null, i);
        }
    }

    /// <summary>
    /// The route decides the sixth challenge (raft, forest fire or plane) and the leg it sits on.
    /// In testing mode it only runs when one of those is the challenge under test.
    /// </summary>
    private bool TryPlanSighting(List<Vector3> waypoints, float[] clearPercentages, out SightingPlan plan)
    {
        plan = default;

        if (IsTesting)
        {
            switch (_challengeToTest)
            {
                case ChallengeType.Raft:
                    if (SightingPlanner.TryPlanRaft(waypoints, clearPercentages, out plan)) { return true; }
                    break;
                case ChallengeType.ForestFire:
                    if (SightingPlanner.TryPlanFire(waypoints, clearPercentages, out plan)) { return true; }
                    break;
                case ChallengeType.Plane:
                    plan = SightingPlanner.PlanPlane(waypoints, clearPercentages);
                    return true;
                default:
                    return false;
            }

            Debug.LogWarning($"This route cannot hold a {_challengeToTest} challenge. Pick other destinations to test it.");
            return false;
        }

        plan = SightingPlanner.Plan(waypoints, clearPercentages);
        if ((int)plan.Type < LocationsManager.Challenges.Length) { return true; }

        Debug.LogError($"GameData.json has no challenge data for {plan.Type}.");
        return false;
    }

    /// <summary>Indices of the regular challenges, the ones that fit on any route.</summary>
    private List<int> GetChallengeIndices()
    {
        List<int> challengeIndices = new List<int>(LocationsManager.Challenges.Length);
        for (int i = 0; i < LocationsManager.Challenges.Length; i++)
        {
            if (!SightingPlanner.IsSighting((ChallengeType)i)) { challengeIndices.Add(i); }
        }

        return challengeIndices;
    }

    /// <summary>
    /// Shares the regular challenges between the legs, two per leg and one on the leg that already
    /// holds the sighting challenge, never putting two of a kind on the same leg.
    /// </summary>
    private List<int>[] AssignChallengesToLegs(int legCount, int sightingLeg)
    {
        const int maxAttempts = 100;

        var perLeg = new List<int>[legCount];
        if (IsTesting)
        {
            for (int leg = 0; leg < legCount; leg++)
            {
                perLeg[leg] = new List<int>();
                if (!SightingPlanner.IsSighting(_challengeToTest)) { perLeg[leg].Add((int)_challengeToTest); }
            }
            return perLeg;
        }

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            bool hasRepeats = false;
            var pool = new List<int>();
            bool poolUsedUp = false;

            for (int leg = 0; leg < legCount; leg++)
            {
                perLeg[leg] = new List<int>();
                int count = leg == sightingLeg ? 1 : 2;

                for (int i = 0; i < count; i++)
                {
                    if (pool.Count == 0)
                    {
                        //Refill between legs only, so every challenge is used before any repeats.
                        if (poolUsedUp && i > 0) { break; }
                        pool = GetChallengeIndices();
                        poolUsedUp = true;
                    }

                    int challenge = pool[UnityEngine.Random.Range(0, pool.Count)];
                    pool.Remove(challenge);

                    if (perLeg[leg].Exists(other => IsSameKind((ChallengeType)other, (ChallengeType)challenge)))
                    {
                        hasRepeats = true;
                        continue;
                    }
                    perLeg[leg].Add(challenge);
                }
            }

            if (!hasRepeats) { break; }
        }

        return perLeg;
    }

    /// <summary>Birds and black birds, or wind from either side, feel like the same challenge.</summary>
    private static bool IsSameKind(ChallengeType a, ChallengeType b)
    {
        return a == b || (IsBirds(a) && IsBirds(b)) || (IsWind(a) && IsWind(b));
    }
    private static bool IsBirds(ChallengeType type) { return type == ChallengeType.Birds || type == ChallengeType.BlackBirds; }
    private static bool IsWind(ChallengeType type) { return type == ChallengeType.StarboardWind || type == ChallengeType.PortWind; }

    private void GenerateLegCollectables(Vector3 start, Vector3 end, List<int> challengeIndices, SightingPlan? sighting, int leg)
    {
        List<ChallengeHandler> challenges = new List<ChallengeHandler>();
        foreach (int challengeIndex in challengeIndices)
        {
            challenges.Add(CreateChallenge(challengeIndex, leg));
        }

        // Space challenges across the leg
        PlaceCollectablesAlongPath(start, end, challenges.ToArray(), sighting);

        if (sighting.HasValue)
        {
            ChallengeHandler sightingPoint = CreateChallenge((int)sighting.Value.Type, leg, GetSightingNotificationRange(sighting.Value));
            SightingChallenge = sightingPoint;
            sightingPoint.transform.position = new Vector3(sighting.Value.Position.x, end.y, sighting.Value.Position.z);
        }
    }

    /// <summary>
    /// Creates and initializes a challenge handler with the specified data.
    /// </summary>
    private ChallengeHandler CreateChallenge(int challengeIndex, int leg, float notificationRange = 0f)
    {
        ChallengeHandler challengePoint = Instantiate(challengePrefab);
        challengePoint.Leg = leg;
        ChallengeCollectableData challengeData = LocationsManager.Challenges[challengeIndex];
        ChallengeData data = new ChallengeData()
        {
            Challenge = (ChallengeType)challengeIndex,
            Duration = challengeData.Duration
        };
        if (notificationRange > 0f)
        {
            challengeData.CollectableData.NotificationRange = Mathf.Max(challengeData.CollectableData.NotificationRange, notificationRange);
        }

        challengePoint.Init(data, challengeData.FailPopupData, challengeData.CollectableData, challengeData.CollectionPopup, challengeData.NotificationPopup);
        return challengePoint;
    }

    /// <summary>
    /// Legs are flown at different speeds and a target can be far off the line, so the warning is
    /// placed by time: this is how far the target is when the player is that many seconds short of it.
    /// </summary>
    private float GetSightingNotificationRange(SightingPlan sighting)
    {
        if (sighting.Type == ChallengeType.Plane) { return 0f; }

        float speed = GetLegSpeed(sighting.Leg);
        Vector3 legEnd = _destinations[sighting.Leg].transform.position;
        legEnd.y = 0f;

        //Early enough for the whole challenge to fit before the destination.
        const float spareSeconds = 3f;
        float secondsToLegEnd = Vector3.Distance(sighting.RoutePosition, legEnd) / speed;
        float noticeSeconds = Mathf.Max(GameSettingsManager.GetFloat("Game Settings", "SightingNoticeSeconds", 12f),
            LocationsManager.Challenges[(int)sighting.Type].Duration + spareSeconds - secondsToLegEnd);

        Vector3 legStart = sighting.Leg == 0 ? player.transform.position : _destinations[sighting.Leg - 1].transform.position;
        legStart.y = 0f;

        Vector3 noticePosition = Vector3.MoveTowards(sighting.RoutePosition, legStart, speed * noticeSeconds);
        return Vector3.Distance(noticePosition, sighting.Position);
    }

    /// <summary>The speed GameManager gives the player on this leg.</summary>
    private float GetLegSpeed(int leg)
    {
        Vector3 from = leg == 0 ? player.transform.position : _destinations[leg - 1].transform.position;
        Vector3 distance = _destinations[leg].transform.position - from;
        distance.y = 0f;
        return distance.magnitude / GameSettingsManager.GetFloat("Game Settings", "LegDuration", 15f);
    }

    /// <summary>
    /// Places challenges distributed along a leg path with lateral variance.
    /// 
    /// POSITIONING LOGIC:
    /// - Leg is divided into 4 segments: [Start] [Challenge1 at 20%] [Challenge2 at 75%] [End]
    /// - A leg with a sighting challenge puts its other challenge at whichever of the two is farther from it
    /// - For 2 challenges: positioned at 20% and 75% along the leg to prevent overlap
    /// - Formula: position = start + direction * (legDistance * percentage)
    /// 
    /// LATERAL VARIANCE:
    /// - Each challenge gets a random perpendicular offset (orthogonal to path direction)
    /// - Offset range: minVarianceDistance to maxVarianceDistance
    /// - Direction: randomly inverted 50/50 to distribute left/right
    /// - Calculation: position += orthogonalDirection * randomOffset
    ///   where orthogonalDirection = Cross(up, pathDirection).normalized
    /// </summary>
    private void PlaceCollectablesAlongPath(Vector3 start, Vector3 end, ChallengeHandler[] challenges, SightingPlan? sighting)
    {
        Vector3 direction = (end - start).normalized;
        Vector3 orthogonalDirection = Vector3.Cross(Vector3.up, direction).normalized;

        float maxVarianceDistance = GameSettingsManager.GetFloat("Route Settings", "MaxVariancePointDistance", 1000);
        float minVarianceDistance = GameSettingsManager.GetFloat("Route Settings", "MinVariancePointDistance", 200);

        float legDistance = Vector3.Distance(start, end);

        // Position challenges at specific percentages along the leg to prevent overlap
        float[] challengePercentages = new float[challenges.Length];
        if (challenges.Length == 1)
        {
            challengePercentages[0] = 0.5f; // Middle of leg
            if (sighting.HasValue)
            {
                bool isSightingLate = sighting.Value.LegFraction > (SightingPlanner.FirstSlot + SightingPlanner.SecondSlot) * 0.5f;
                challengePercentages[0] = isSightingLate ? SightingPlanner.FirstSlot : SightingPlanner.SecondSlot;
            }
        }
        else if (challenges.Length == 2)
        {
            challengePercentages[0] = SightingPlanner.FirstSlot; // 20% along leg
            challengePercentages[1] = SightingPlanner.SecondSlot; // 75% along leg
        }

        for (int i = 0; i < challenges.Length; i++)
        {
            // Position along the path at specified percentage
            Vector3 pathPosition = start + direction * (legDistance * challengePercentages[i]);

            // Random lateral offset for natural variation
            float randomOffset = UnityEngine.Random.Range(minVarianceDistance, maxVarianceDistance);
            if (UnityEngine.Random.value < 0.5f)
                randomOffset *= -1f;

            challenges[i].transform.position = pathPosition + orthogonalDirection * randomOffset;
        }
    }

}