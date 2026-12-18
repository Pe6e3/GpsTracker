using GpsTcpProxy.Models;

namespace GpsTcpProxy.Services;

public static class TrackMedianSmoother
{
    public static IReadOnlyList<TelemetryPoint> SmoothMovingPoints(
        IReadOnlyList<TelemetryPoint> points,
        int windowSize)
    {
        if (points.Count < 3 || windowSize < 3)
            return points;

        if (windowSize % 2 == 0)
            windowSize++;

        var half = windowSize / 2;
        var result = new TelemetryPoint[points.Count];

        for (var index = 0; index < points.Count; index++)
        {
            var point = points[index];
            if (!point.Latitude.HasValue || !point.Longitude.HasValue)
            {
                result[index] = point;
                continue;
            }

            var start = Math.Max(0, index - half);
            var end = Math.Min(points.Count - 1, index + half);
            var latitudes = new List<double>();
            var longitudes = new List<double>();

            for (var windowIndex = start; windowIndex <= end; windowIndex++)
            {
                var candidate = points[windowIndex];
                if (!candidate.Latitude.HasValue || !candidate.Longitude.HasValue)
                    continue;

                latitudes.Add(candidate.Latitude.Value);
                longitudes.Add(candidate.Longitude.Value);
            }

            if (latitudes.Count < 3)
            {
                result[index] = point;
                continue;
            }

            latitudes.Sort();
            longitudes.Sort();
            result[index] = CloneWithCoordinates(point, Median(latitudes), Median(longitudes));
        }

        return result;
    }

    private static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
            return 0;

        if (values.Count % 2 == 1)
            return values[values.Count / 2];

        return (values[values.Count / 2 - 1] + values[values.Count / 2]) / 2.0;
    }

    private static TelemetryPoint CloneWithCoordinates(TelemetryPoint source, double latitude, double longitude) =>
        new()
        {
            Id = source.Id,
            DeviceId = source.DeviceId,
            DeviceName = source.DeviceName,
            Latitude = latitude,
            Longitude = longitude,
            Accuracy = source.Accuracy,
            Altitude = source.Altitude,
            SpeedKmh = source.SpeedKmh,
            Direction = source.Direction,
            GpsTimeUtc = source.GpsTimeUtc,
            ReceivedAtUtc = source.ReceivedAtUtc,
            Battery = source.Battery,
            Geofences = source.Geofences
        };
}
