using UnityEngine;

/// <summary>Decides whether the player can actually see something through a camera right now.</summary>
public static class SightingView
{
    private const float GroundSampleStep = 250f;
    private const int MaxGroundSamples = 60;

    /// <summary>In frame, big enough on screen to be noticed, and not behind a hill.</summary>
    public static bool IsVisible(Camera camera, Bounds bounds)
    {
        if (camera == null) { return false; }

        Vector3 viewport = camera.WorldToViewportPoint(bounds.center);
        if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f) { return false; }

        float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        float screenHeightAtTarget = 2f * viewport.z * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float minScreenSize = GameSettingsManager.GetFloat("Game Settings", "SightingMinScreenSize", 0.015f);
        if (size / screenHeightAtTarget < minScreenSize) { return false; }

        return !IsBehindTerrain(camera.transform.position, new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
    }

    /// <summary>
    /// Compares the line of sight with the terrain heights rather than raycasting, because the
    /// streamed tiles are not guaranteed to have colliders.
    /// </summary>
    private static bool IsBehindTerrain(Vector3 eye, Vector3 target)
    {
        int samples = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(eye, target) / GroundSampleStep), 2, MaxGroundSamples);
        for (int i = 1; i < samples; i++)
        {
            Vector3 point = Vector3.Lerp(eye, target, i / (float)samples);
            float ground;
            if (MapShapePath.TrySampleGround(point, out ground) && ground > point.y) { return true; }
        }
        return false;
    }

    public static bool TryGetBounds(GameObject target, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
        {
            if (!found) { bounds = renderer.bounds; found = true; }
            else { bounds.Encapsulate(renderer.bounds); }
        }
        return found;
    }
}
