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

        List<int> challengeIndices = GetChallengeIndices();

        int bonusIndex;
        Vector3 start, end;

        float[] clearLegPercentagers = new float[_destinations.Length];
        for (int i = 0; i < clearLegPercentagers.Length; i++)
        {
            clearLegPercentagers[i] = GameSettingsManager.GetFloat("Route Settings", $"Leg{i + 1}ClearPercentage", 0.3f);
        }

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
            if (challengeIndices.Count == 0)
            {
                challengeIndices = GetChallengeIndices();
            }

            bonusIndex = bonusIndices[UnityEngine.Random.Range(0, bonusIndices.Count)];
            bonusIndices.Remove(bonusIndex);

            // Get two different challenges of different types
            int firstChallengeIndex = challengeIndices[UnityEngine.Random.Range(0, challengeIndices.Count)];
            challengeIndices.Remove(firstChallengeIndex);

            int secondChallengeIndex = GetDifferentChallengeType(firstChallengeIndex, challengeIndices);
            if (secondChallengeIndex != -1)
                challengeIndices.Remove(secondChallengeIndex);

            GenerateLegCollectables(start, end, bonusIndex, firstChallengeIndex, secondChallengeIndex, _destinations[i].Destination, i);
        }
    }
    private List<int> GetChallengeIndices()
    {
        if (IsTesting)
        {
            return new List<int> { (int)_challengeToTest };
        }

        List<int> challengeIndices = new List<int>(LocationsManager.Challenges.Length);
        for (int i = 0; i < LocationsManager.Challenges.Length; i++)
            challengeIndices.Add(i);

        return challengeIndices;
    }

    /// <summary>
    /// Finds a challenge with a different type than the reference challenge.
    /// Prevents same-type challenges (e.g., Birds+BlackBirds, PortWind+StarboardWind) on same leg.
    /// The challenge type is determined by the index in LocationsManager.
    /// </summary>
    private int GetDifferentChallengeType(int referenceIndex, List<int> availableChallenges)
    {
        ChallengeType referenceType = (ChallengeType)referenceIndex;

        // Try to find a challenge with a different type
        foreach (int challengeIndex in availableChallenges)
        {
            switch (referenceType)
            {
                case ChallengeType.Birds:
                    if ((ChallengeType)challengeIndex == ChallengeType.BlackBirds)
                        continue;
                    break;
                case ChallengeType.BlackBirds:
                    if ((ChallengeType)challengeIndex == ChallengeType.Birds)
                        continue;
                    break;
                case ChallengeType.PortWind:
                    if ((ChallengeType)challengeIndex == ChallengeType.StarboardWind)
                        continue;
                    break;
                case ChallengeType.StarboardWind:
                    if ((ChallengeType)challengeIndex == ChallengeType.PortWind)
                        continue;
                    break;
            }

            if ((ChallengeType)challengeIndex != referenceType)
                return challengeIndex;
        }

        // If no different type found, return -1 (will skip second challenge)
        return -1;
    }

    private void GenerateLegCollectables(Vector3 start, Vector3 end, int bonus, int challenge1, int challenge2, int destinationID, int leg)
    {
        List<ChallengeHandler> challenges = new List<ChallengeHandler>();

        // Create first challenge
        ChallengeHandler challenge1Point = CreateChallenge(challenge1, leg);
        challenges.Add(challenge1Point);

        // Create second challenge if available (different type)
        if (challenge2 != -1)
        {
            ChallengeHandler challenge2Point = CreateChallenge(challenge2, leg);
            challenges.Add(challenge2Point);
        }

        // Space challenges across the leg
        PlaceCollectablesAlongPath(start, end, challenges.ToArray());
    }

    /// <summary>
    /// Creates and initializes a challenge handler with the specified data.
    /// </summary>
    private ChallengeHandler CreateChallenge(int challengeIndex, int leg)
    {
        ChallengeHandler challengePoint = Instantiate(challengePrefab);
        challengePoint.Leg = leg;
        ChallengeCollectableData challengeData = LocationsManager.Challenges[challengeIndex];
        ChallengeData data = new ChallengeData()
        {
            Challenge = (ChallengeType)challengeIndex,
            Duration = challengeData.Duration
        };
        challengePoint.Init(data, challengeData.FailPopupData, challengeData.CollectableData, challengeData.CollectionPopup, challengeData.NotificationPopup);
        return challengePoint;
    }

    /// <summary>
    /// Places challenges distributed along a leg path with lateral variance.
    /// 
    /// POSITIONING LOGIC:
    /// - Leg is divided into 4 segments: [Start] [Challenge1 at 20%] [Challenge2 at 75%] [End]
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
    private void PlaceCollectablesAlongPath(Vector3 start, Vector3 end, ChallengeHandler[] challenges)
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
        }
        else if (challenges.Length == 2)
        {
            challengePercentages[0] = 0.2f; // 20% along leg
            challengePercentages[1] = 0.75f; // 75% along leg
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