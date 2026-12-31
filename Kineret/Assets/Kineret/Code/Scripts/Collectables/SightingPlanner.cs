using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>Where the route's sighting challenge happens, and what the player has to spot there.</summary>
public struct SightingPlan
{
    public ChallengeType Type;
    public int Leg;
    /// <summary>Position along the part of the leg that holds collectables, 0 to 1.</summary>
    public float LegFraction;
    /// <summary>XZ of the target. For a plane, which has no fixed place, a point on the route.</summary>
    public Vector3 Position;
    /// <summary>The point on the flight line that the target was chosen for.</summary>
    public Vector3 RoutePosition;
}

/// <summary>
/// Picks the sixth challenge from the route itself:
/// over the Kineret - a raft; otherwise over or next to a forest - a fire; otherwise - a plane.
/// </summary>
public static class SightingPlanner
{
    /// <summary>The two places along a leg where challenges go.</summary>
    public const float FirstSlot = 0.2f;
    public const float SecondSlot = 0.75f;

    private const float SampleStep = 200f;
    private const float SlotTolerance = 0.1f;
    private const float RaftShoreMargin = 400f;

    //A leg starts with a turn towards the next destination, so a raft any earlier is flown past unseen.
    private const float MinRaftLegShare = 0.2f;

    private struct Candidate
    {
        public int Leg;
        public float LegFraction;
        public Vector3 Position;
        public Vector3 RoutePosition;
    }

    private struct Forest
    {
        public Vector3[] Outline;
        public float MaxDistance;
    }

    public static bool IsSighting(ChallengeType type)
    {
        return type == ChallengeType.Raft || type == ChallengeType.ForestFire || type == ChallengeType.Plane;
    }

    /// <param name="waypoints">Start position followed by every destination.</param>
    /// <param name="clearPercentages">Share of each leg, from its start, that is kept free of collectables.</param>
    public static SightingPlan Plan(IReadOnlyList<Vector3> waypoints, float[] clearPercentages)
    {
        SightingPlan plan;
        if (TryPlanRaft(waypoints, clearPercentages, out plan)) { return plan; }
        if (TryPlanFire(waypoints, clearPercentages, out plan)) { return plan; }
        return PlanPlane(waypoints, clearPercentages);
    }

    public static bool TryPlanRaft(IReadOnlyList<Vector3> waypoints, float[] clearPercentages, out SightingPlan plan)
    {
        var open = new List<Candidate>();
        Candidate deepest = default;
        float deepestDistance = -1f;

        foreach (Candidate candidate in SampleRoute(waypoints, clearPercentages))
        {
            float shoreDistance;
            if (!KineretLakeMap.TryGetShoreDistance(candidate.Position, out shoreDistance)) { continue; }

            if (shoreDistance >= RaftShoreMargin) { open.Add(candidate); }
            if (shoreDistance > deepestDistance)
            {
                deepestDistance = shoreDistance;
                deepest = candidate;
            }
        }

        plan = default;
        if (deepestDistance < 0f) { return false; }

        //A route that only clips the edge of the lake still gets its raft, as far out as it reaches.
        Candidate chosen = open.Count > 0 ? PickNearSlot(open) : deepest;
        float clear = clearPercentages[chosen.Leg];
        float legShare = clear + chosen.LegFraction * (1f - clear);
        Candidate beside = default;
        if (legShare < MinRaftLegShare &&
            //Ahead of the player if possible, otherwise sooner and wide enough to need a turn.
            (TryFindWaterBesideLeg(waypoints, clear, chosen.Leg, MinRaftLegShare, 0.5f, 1f, out beside) ||
             TryFindWaterBesideLeg(waypoints, clear, chosen.Leg, 0.12f, MinRaftLegShare, 1.5f, out beside)))
        {
            plan = ToPlan(ChallengeType.Raft, beside);
            return true;
        }

        plan = ToPlan(ChallengeType.Raft, chosen);
        plan.Position = OffsetSideways(waypoints, chosen, IsOpenWater);
        return true;
    }

    /// <summary>
    /// For a leg that leaves the lake right after it starts: the open water closest to the rest of
    /// the leg.
    /// </summary>
    /// <param name="maxOffsetPerDistance">How far to the side it may be, per unit flown from the start of the leg.</param>
    private static bool TryFindWaterBesideLeg(IReadOnlyList<Vector3> waypoints, float clear, int leg,
        float minLegShare, float maxLegShare, float maxOffsetPerDistance, out Candidate found)
    {
        const float shareStep = 0.02f, offsetStep = 200f;

        found = default;
        Vector3 from = Flatten(waypoints[leg]);
        Vector3 path = Flatten(waypoints[leg + 1]) - from;
        Vector3 side = Vector3.Cross(Vector3.up, path.normalized);
        float bestOffset = float.MaxValue;

        for (float share = minLegShare; share <= maxLegShare; share += shareStep)
        {
            float maxOffset = path.magnitude * share * maxOffsetPerDistance;
            for (float offset = 0f; offset <= maxOffset && offset < bestOffset; offset += offsetStep)
            {
                foreach (float sign in new[] { -1f, 1f })
                {
                    Vector3 position = from + path * share + side * (offset * sign);
                    if (offset >= bestOffset || !IsOpenWater(position)) { continue; }

                    bestOffset = offset;
                    found = new Candidate
                    {
                        Leg = leg,
                        LegFraction = (share - clear) / Mathf.Max(0.01f, 1f - clear),
                        Position = position,
                        RoutePosition = from + path * share
                    };
                }
            }
        }
        return bestOffset < float.MaxValue;
    }

    public static bool TryPlanFire(IReadOnlyList<Vector3> waypoints, float[] clearPercentages, out SightingPlan plan)
    {
        plan = default;

        List<Forest> forests = LoadForests();
        var near = new List<Candidate>();

        foreach (Candidate candidate in SampleRoute(waypoints, clearPercentages))
        {
            foreach (Forest forest in forests)
            {
                Vector3 inForest = ClosestPointInside(candidate.Position, forest.Outline);
                if (Vector3.Distance(inForest, candidate.Position) > forest.MaxDistance) { continue; }

                Candidate fire = candidate;
                fire.Position = inForest;
                near.Add(fire);
            }
        }

        if (near.Count == 0) { return false; }

        plan = ToPlan(ChallengeType.ForestFire, PickNearSlot(near));
        if (TryGetFixedFirePosition(out Vector3 fixedPosition)) { plan.Position = Flatten(fixedPosition); }
        return true;
    }

    /// <summary>
    /// The exact place of the fire, from config.ini: X and Z in the world, Y counted from its
    /// challenge object. Without it the fire is lit at the edge of the forest closest to the
    /// route, on the ground.
    /// </summary>
    public static bool TryGetFixedFirePosition(out Vector3 position)
    {
        return GameSettingsManager.TryGetVector3("Game Settings", "ForestFirePosition", out position);
    }

    public static SightingPlan PlanPlane(IReadOnlyList<Vector3> waypoints, float[] clearPercentages)
    {
        int leg = UnityEngine.Random.Range(0, waypoints.Count - 1);
        float fraction = UnityEngine.Random.value < 0.5f ? FirstSlot : SecondSlot;
        Vector3 position = Vector3.Lerp(LegStart(waypoints, clearPercentages, leg), waypoints[leg + 1], fraction);

        return new SightingPlan
        {
            Type = ChallengeType.Plane,
            Leg = leg,
            LegFraction = fraction,
            Position = position,
            RoutePosition = position
        };
    }

    private static Vector3 LegStart(IReadOnlyList<Vector3> waypoints, float[] clearPercentages, int leg)
    {
        return Vector3.Lerp(waypoints[leg], waypoints[leg + 1], clearPercentages[leg]);
    }

    private static IEnumerable<Candidate> SampleRoute(IReadOnlyList<Vector3> waypoints, float[] clearPercentages)
    {
        for (int leg = 0; leg < waypoints.Count - 1; leg++)
        {
            Vector3 from = Flatten(waypoints[leg]);
            Vector3 to = Flatten(waypoints[leg + 1]);
            float clear = clearPercentages[leg];
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / SampleStep));

            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                yield return new Candidate
                {
                    Leg = leg,
                    LegFraction = (t - clear) / Mathf.Max(0.01f, 1f - clear),
                    Position = Vector3.Lerp(from, to, t),
                    RoutePosition = Vector3.Lerp(from, to, t)
                };
            }
        }
    }

    /// <summary>A random candidate close to one of the challenge slots, or the closest there is.</summary>
    private static Candidate PickNearSlot(List<Candidate> candidates)
    {
        List<Candidate> inSlot = candidates.FindAll(c => DistanceToSlot(c) <= SlotTolerance);
        if (inSlot.Count > 0) { return inSlot[UnityEngine.Random.Range(0, inSlot.Count)]; }

        Candidate best = candidates[0];
        foreach (Candidate candidate in candidates)
        {
            if (DistanceToSlot(candidate) < DistanceToSlot(best)) { best = candidate; }
        }
        return best;
    }

    private static float DistanceToSlot(Candidate candidate)
    {
        return Mathf.Min(Mathf.Abs(candidate.LegFraction - FirstSlot), Mathf.Abs(candidate.LegFraction - SecondSlot));
    }

    private static SightingPlan ToPlan(ChallengeType type, Candidate candidate)
    {
        return new SightingPlan
        {
            Type = type,
            Leg = candidate.Leg,
            LegFraction = Mathf.Clamp01(candidate.LegFraction),
            Position = candidate.Position,
            RoutePosition = candidate.RoutePosition
        };
    }

    /// <summary>Moves the target off the flight line, so it has to be looked for, if there is room.</summary>
    private static Vector3 OffsetSideways(IReadOnlyList<Vector3> waypoints, Candidate candidate, Predicate<Vector3> isAllowed)
    {
        float maxOffset = GameSettingsManager.GetFloat("Game Settings", "RaftMaxSideOffset", 1200f);
        Vector3 direction = Flatten(waypoints[candidate.Leg + 1] - waypoints[candidate.Leg]).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, direction);

        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector3 moved = candidate.Position + side * UnityEngine.Random.Range(-maxOffset, maxOffset);
            if (isAllowed(moved)) { return moved; }
        }
        return candidate.Position;
    }

    private static bool IsOpenWater(Vector3 position)
    {
        float shoreDistance;
        return KineretLakeMap.TryGetShoreDistance(position, out shoreDistance) && shoreDistance >= RaftShoreMargin;
    }

    /// <summary>The shapes in MapShapes.json that are marked as able to burn.</summary>
    private static List<Forest> LoadForests()
    {
        var forests = new List<Forest>();
        string path = Path.Combine(Application.streamingAssetsPath, MapShapesManager.DataFileName);
        if (!File.Exists(path))
        {
            Debug.LogError($"SightingPlanner: {MapShapesManager.DataFileName} not found.");
            return forests;
        }

        MapShapesData data = JsonUtility.FromJson<MapShapesData>(File.ReadAllText(path));
        foreach (MapShapeEntry shape in data.Shapes)
        {
            if (shape.ForestFireMaxDistance <= 0f || shape.Points.Count < 3) { continue; }
            forests.Add(new Forest
            {
                Outline = shape.Points.ConvertAll(p => MapShapeGeo.GeoToWorldXZ(p.lat, p.lon)).ToArray(),
                MaxDistance = shape.ForestFireMaxDistance
            });
        }
        return forests;
    }

    private static Vector3 ClosestPointInside(Vector3 point, Vector3[] polygon)
    {
        if (Contains(polygon, point)) { return point; }

        Vector3 closest = polygon[0];
        float closestDistance = float.MaxValue;
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector3 a = polygon[i];
            Vector3 edge = polygon[(i + 1) % polygon.Length] - a;
            float t = Mathf.Clamp01(Vector3.Dot(point - a, edge) / Mathf.Max(0.0001f, edge.sqrMagnitude));
            Vector3 onEdge = a + edge * t;
            float distance = (onEdge - point).sqrMagnitude;
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closest = onEdge;
            }
        }
        return closest;
    }

    private static bool Contains(Vector3[] polygon, Vector3 point)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            Vector3 a = polygon[i], b = polygon[j];
            if ((a.z > point.z) != (b.z > point.z) &&
                point.x < (b.x - a.x) * (point.z - a.z) / (b.z - a.z) + a.x)
            {
                inside = !inside;
            }
        }
        return inside;
    }

    private static Vector3 Flatten(Vector3 v) { return new Vector3(v.x, 0f, v.z); }
}
