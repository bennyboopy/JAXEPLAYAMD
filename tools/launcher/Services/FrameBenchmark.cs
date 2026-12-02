using System.Globalization;
using System.IO;

namespace JaxeLauncher.Services;

internal sealed record FrameBenchmark(int Frames, double MeanMs, double P95Ms, double P99Ms)
{
    public double Fps => 1000 / MeanMs;

    public static FrameBenchmark Read(string path, double start, double duration)
    {
        if (!double.IsFinite(start) || start < 0 || !double.IsFinite(duration) || duration < 5 ||
            !double.IsFinite(start + duration))
            throw new ArgumentException("Use a nonnegative start and a duration of at least 5 seconds.");

        using var file = File.OpenText(path);
        if (file.ReadLine() != "elapsed_s,dt_ms,draws")
            throw new InvalidDataException("Expected a jaxe frame-time CSV (elapsed_s,dt_ms,draws).");

        var end = start + duration;
        var last = 0.0;
        var times = new List<double>();
        while (file.ReadLine() is { } line)
        {
            var fields = line.Split(',');
            if (fields.Length != 3 || !Number(fields[0], out var elapsed) || elapsed < last ||
                !Number(fields[1], out var ms) || ms <= 0 ||
                !ulong.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out _))
                throw new InvalidDataException("Invalid or out-of-order frame data.");
            last = elapsed;
            if (elapsed > end)
                break;
            if (elapsed - ms / 1000 >= start - 0.001)
                times.Add(ms);
        }

        if (last < end || times.Count < 2)
            throw new InvalidDataException("The recording does not cover the requested window. Run longer or shorten the window.");
        times.Sort();
        return new FrameBenchmark(times.Count, times.Average(), Percentile(times, .95), Percentile(times, .99));
    }

    private static bool Number(string value, out double number) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);

    private static double Percentile(List<double> times, double fraction) =>
        times[(int)Math.Ceiling(times.Count * fraction) - 1];
}
