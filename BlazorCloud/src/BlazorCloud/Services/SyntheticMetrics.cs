namespace BlazorCloud.Services;

/// <summary>
/// Deterministic synthetic metrics: smooth, realistic-looking CPU/RAM/GPU/network series
/// derived from resource name + wall clock, so every page shows consistent values without storage.
/// </summary>
public class SyntheticMetrics
{
    private static double Noise(int seed, double t)
    {
        // layered sines pseudo-noise, range roughly [-1, 1]
        return (Math.Sin(t * 0.11 + seed) + Math.Sin(t * 0.041 + seed * 2.7) * 0.6 + Math.Sin(t * 0.007 + seed * 0.3) * 0.9) / 2.5;
    }

    private static int SeedOf(string key) => Math.Abs(key.GetHashCode(StringComparison.OrdinalIgnoreCase) % 1000);

    /// <summary>Current value in [min,max] with a daily usage curve.</summary>
    public double Now(string resourceKey, string metric, double min = 3, double max = 97)
    {
        var seed = SeedOf(resourceKey + metric);
        var t = DateTime.UtcNow.Subtract(DateTime.UnixEpoch).TotalMinutes;
        var daily = Math.Sin((DateTime.UtcNow.Hour * 60 + DateTime.UtcNow.Minute) / 1440.0 * Math.PI * 2 - Math.PI / 2) * 0.25 + 0.5;
        var v = daily + Noise(seed, t) * 0.35;
        return Math.Clamp(min + v * (max - min), min, max);
    }

    /// <summary>Series of <paramref name="points"/> samples at <paramref name="stepMinutes"/> intervals, ending now.</summary>
    public double[] Series(string resourceKey, string metric, int points = 30, int stepMinutes = 2, double min = 3, double max = 97)
    {
        var seed = SeedOf(resourceKey + metric);
        var end = DateTime.UtcNow.Subtract(DateTime.UnixEpoch).TotalMinutes;
        var result = new double[points];
        for (var i = 0; i < points; i++)
        {
            var t = end - (points - 1 - i) * stepMinutes;
            var v = 0.5 + Noise(seed, t) * 0.4;
            result[i] = Math.Round(Math.Clamp(min + v * (max - min), min, max), 1);
        }
        return result;
    }

    public string[] SeriesLabels(int points = 30, int stepMinutes = 2)
    {
        var now = DateTime.Now;
        return Enumerable.Range(0, points).Select(i => now.AddMinutes(-(points - 1 - i) * stepMinutes).ToString("HH:mm")).ToArray();
    }
}
