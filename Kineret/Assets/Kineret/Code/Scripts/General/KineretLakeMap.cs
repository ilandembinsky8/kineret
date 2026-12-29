using System.IO;
using UnityEngine;

/// <summary>
/// Answers "is this point on the Kineret, and how far from the shore?" from the same baked shore
/// map that KineretLakeWater renders with. It reads the files itself because the route is planned
/// in Awake, before the water object is guaranteed to exist, and because the renderer's copy of the
/// texture is not readable.
/// </summary>
public static class KineretLakeMap
{
    private const byte WaterMaskThreshold = 64;

    private static bool _loaded;
    private static KineretWaterSettings _settings;
    private static Color32[] _pixels;
    private static int _width, _height;

    /// <summary>World height of the drawn water surface.</summary>
    public static float WaterY
    {
        get
        {
            EnsureLoaded();
            return _settings == null ? 0f : _settings.SurfaceY + _settings.HeightAboveSurface;
        }
    }

    /// <summary>Distance to the nearest shore, capped at the map's MaxShoreDistance. False on land.</summary>
    public static bool TryGetShoreDistance(Vector3 world, out float shoreDistance)
    {
        shoreDistance = 0f;
        EnsureLoaded();

        if (_pixels == null) { return false; }

        float u = Mathf.InverseLerp(_settings.XMin, _settings.XMax, world.x);
        float v = Mathf.InverseLerp(_settings.ZMin, _settings.ZMax, world.z);
        if (u <= 0f || u >= 1f || v <= 0f || v >= 1f) { return false; }

        Color32 pixel = _pixels[(int)(v * _height) * _width + (int)(u * _width)];
        if (pixel.g < WaterMaskThreshold) { return false; }

        shoreDistance = pixel.r / 255f * _settings.MaxShoreDistance;
        return true;
    }

    private static void EnsureLoaded()
    {
        if (_loaded) { return; }
        _loaded = true;

        string settingsPath = Path.Combine(Application.streamingAssetsPath, KineretLakeWater.DataFileName);
        string mapPath = Path.Combine(Application.streamingAssetsPath, KineretLakeWater.ShoreMapFileName);
        if (!File.Exists(settingsPath) || !File.Exists(mapPath))
        {
            Debug.LogError("KineretLakeMap: lake data is missing from StreamingAssets.");
            return;
        }

        _settings = JsonUtility.FromJson<KineretWaterSettings>(File.ReadAllText(settingsPath));

        var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        if (_settings != null && texture.LoadImage(File.ReadAllBytes(mapPath)))
        {
            _pixels = texture.GetPixels32();
            _width = texture.width;
            _height = texture.height;
        }
        else
        {
            Debug.LogError("KineretLakeMap: could not read the lake data.");
        }

        Object.Destroy(texture);
    }
}
