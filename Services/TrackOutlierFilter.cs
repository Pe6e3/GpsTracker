using GpsTcpProxy.Models;

namespace GpsTcpProxy.Services;

public static class TrackOutlierFilter
{
    public static IReadOnlyList<TelemetryPoint> RemoveOutliers(
        IReadOnlyList<TelemetryPoint> points,
        TrackProcessingSettings settings,
        DeviceProtocol protocol,
        bool applyJitterFilter = true)
    {
        if (points.Count < 3)
            return points;

        var keep = Enumerable.Repeat(true, points.Count).ToArray();
        MarkJumpOutliers(points, settings, keep);
        MarkImpossibleSpeedOutliers(points, settings, protocol, keep);

        var cleaned = points.Where((_, index) => keep[index]).ToArray();
        if (!applyJitterFilter || cleaned.Length < 4)
            return cleaned;

        return RemoveJitterOscillations(cleaned, settings);
    }

    public static IReadOnlyList<TelemetryPoint> FilterForRuntime(
        IReadOnlyList<TelemetryPoint> points,
        TrackProcessingSettings settings,
        DeviceProtocol protocol,
        bool applyJitterFilter = true) =>
        RemoveOutliers(points, settings, protocol, applyJitterFilter);

    private static void MarkJumpOutliers(
        IReadOnlyList<TelemetryPoint> points,
        TrackProcessingSettings settings,
        bool[] keep)
    {
        for (var i = 1; i < points.Count - 1; i++)
        {
            if (!keep[i - 1] || !keep[i] || !keep[i + 1])
                continue;

            var previous = points[i - 1];
            var current = points[i];
            var next = points[i + 1];

            if (!HasCoordinates(previous, current, next))
                continue;

            if (IsSingleJumpOutlier(previous, current, next, settings))
                keep[i] = false;
        }

        // Цепочки из 2 ложных точек: A → B → C → D, где B+C далеко, а A≈D.
        for (var i = 1; i < points.Count - 2; i++)
        {
            if (!keep[i - 1] || !keep[i] || !keep[i + 1] || !keep[i + 2])
                continue;

            var a = points[i - 1];
            var b = points[i];
            var c = points[i + 1];
            var d = points[i + 2];

            if (!HasCoordinates(a, b, c, d))
                continue;

            var ab = DistanceMeters(a, b);
            var cd = DistanceMeters(c, d);
            var ad = DistanceMeters(a, d);
            var timeAb = (b.GpsTimeUtc - a.GpsTimeUtc).TotalSeconds;
            var timeCd = (d.GpsTimeUtc - c.GpsTimeUtc).TotalSeconds;
            var timeSpan = (d.GpsTimeUtc - a.GpsTimeUtc).TotalSeconds;

            if (ab > settings.JumpDistanceMeters &&
                cd > settings.JumpDistanceMeters &&
                ad < settings.ReturnDistanceMeters &&
                timeAb < settings.JumpTimeSeconds &&
                timeCd < settings.JumpTimeSeconds &&
                timeSpan < settings.JumpTimeSeconds * 2)
            {
                keep[i] = false;
                keep[i + 1] = false;
            }
        }
    }

    private static void MarkImpossibleSpeedOutliers(
        IReadOnlyList<TelemetryPoint> points,
        TrackProcessingSettings settings,
        DeviceProtocol protocol,
        bool[] keep)
    {
        var maxSpeedKmh = GetMaxSpeedKmh(protocol, settings);
        var hardMaxSpeedKmh = maxSpeedKmh * 1.5;

        for (var i = 1; i < points.Count; i++)
        {
            if (!keep[i])
                continue;

            var previousIndex = FindPreviousKept(keep, i - 1);
            if (previousIndex < 0)
                continue;

            var previous = points[previousIndex];
            var current = points[i];
            if (!HasCoordinates(previous, current))
                continue;

            if (!TryGetSpeedKmh(previous, current, out var speedKmh) || speedKmh <= maxSpeedKmh)
                continue;

            var distanceMeters = DistanceMeters(previous, current);
            var nextIndex = FindNextKept(keep, i + 1, points.Count);

            if (nextIndex >= 0 && HasCoordinates(current, points[nextIndex]))
            {
                var next = points[nextIndex];
                if (IsSingleJumpOutlier(previous, current, next, settings) ||
                    DistanceMeters(previous, next) < settings.ReturnDistanceMeters)
                {
                    keep[i] = false;
                    continue;
                }

                // Односторонний телепорт: скачок далеко, а следующая точка ближе к якорю.
                var distPrevCurrent = distanceMeters;
                var distPrevNext = DistanceMeters(previous, next);
                if (distPrevCurrent > settings.JumpDistanceMeters &&
                    distPrevNext < distPrevCurrent * 0.5)
                {
                    keep[i] = false;
                    continue;
                }
            }

            // Явный телепорт (очень высокая скорость и большой прыжок) — удаляем даже без возврата.
            if (speedKmh > hardMaxSpeedKmh && distanceMeters > settings.JumpDistanceMeters)
                keep[i] = false;
        }
    }

    private static bool TryGetSpeedKmh(TelemetryPoint previous, TelemetryPoint current, out double speedKmh)
    {
        speedKmh = 0;
        var timeDeltaSeconds = (current.GpsTimeUtc - previous.GpsTimeUtc).TotalSeconds;
        if (timeDeltaSeconds <= 0)
            return false;

        var distanceKm = GeoDistance.HaversineKm(
            previous.Latitude!.Value,
            previous.Longitude!.Value,
            current.Latitude!.Value,
            current.Longitude!.Value);
        speedKmh = distanceKm / (timeDeltaSeconds / 3600.0);
        return true;
    }

    private static IReadOnlyList<TelemetryPoint> RemoveJitterOscillations(
        IReadOnlyList<TelemetryPoint> points,
        TrackProcessingSettings settings)
    {
        if (points.Count < 4)
            return points;

        var keep = Enumerable.Repeat(true, points.Count).ToArray();
        var index = 1;

        while (index < points.Count - 1)
        {
            if (!HasCoordinates(points[index - 1], points[index]))
            {
                index++;
                continue;
            }

            var windowEnd = index;
            var oscillations = 0;
            var lastDirection = 0;

            while (windowEnd + 1 < points.Count)
            {
                var left = points[windowEnd];
                var right = points[windowEnd + 1];
                if (!HasCoordinates(left, right))
                    break;

                var stepMeters = DistanceMeters(left, right);
                var stepSeconds = (right.GpsTimeUtc - left.GpsTimeUtc).TotalSeconds;
                if (stepMeters > settings.JitterDistanceMeters || stepSeconds > settings.JitterWindowSeconds)
                    break;

                if (windowEnd > index)
                {
                    var back = DistanceMeters(points[windowEnd - 1], right);
                    var forward = DistanceMeters(left, right);
                    var direction = back < forward ? -1 : 1;
                    if (lastDirection != 0 && direction != lastDirection)
                        oscillations++;
                    lastDirection = direction;
                }

                windowEnd++;

                if ((right.GpsTimeUtc - points[index].GpsTimeUtc).TotalSeconds > settings.JitterWindowSeconds)
                    break;
            }

            if (windowEnd > index && oscillations >= settings.JitterMinOscillations)
            {
                var anchor = points[index - 1];
                var radius = settings.JitterDistanceMeters;
                for (var jitterIndex = index; jitterIndex <= windowEnd; jitterIndex++)
                {
                    if (!HasCoordinates(anchor, points[jitterIndex]))
                        continue;

                    if (DistanceMeters(anchor, points[jitterIndex]) <= radius)
                        keep[jitterIndex] = false;
                }

                index = windowEnd + 1;
                continue;
            }

            index++;
        }

        // Сохраняем первую и последнюю точки окна для непрерывности трека.
        keep[0] = true;
        keep[^1] = true;

        return points.Where((_, i) => keep[i]).ToArray();
    }

    private static bool IsSingleJumpOutlier(
        TelemetryPoint previous,
        TelemetryPoint current,
        TelemetryPoint next,
        TrackProcessingSettings settings)
    {
        var distanceAb = DistanceMeters(previous, current);
        var distanceBc = DistanceMeters(current, next);
        var distanceAc = DistanceMeters(previous, next);
        var timeAb = (current.GpsTimeUtc - previous.GpsTimeUtc).TotalSeconds;
        var timeBc = (next.GpsTimeUtc - current.GpsTimeUtc).TotalSeconds;

        return distanceAb > settings.JumpDistanceMeters
            && distanceBc > settings.JumpDistanceMeters
            && distanceAc < settings.ReturnDistanceMeters
            && timeAb < settings.JumpTimeSeconds
            && timeBc < settings.JumpTimeSeconds;
    }

    private static double GetMaxSpeedKmh(DeviceProtocol protocol, TrackProcessingSettings settings) =>
        protocol == DeviceProtocol.OwnTracks
            ? settings.PhoneMaxSpeedKmh
            : settings.VehicleMaxSpeedKmh;

    private static int FindPreviousKept(bool[] keep, int startIndex)
    {
        for (var index = startIndex; index >= 0; index--)
        {
            if (keep[index])
                return index;
        }

        return -1;
    }

    private static int FindNextKept(bool[] keep, int startIndex, int count)
    {
        for (var index = startIndex; index < count; index++)
        {
            if (keep[index])
                return index;
        }

        return -1;
    }

    private static bool HasCoordinates(params TelemetryPoint[] points) =>
        points.All(p => p.Latitude.HasValue && p.Longitude.HasValue);

    private static double DistanceMeters(TelemetryPoint from, TelemetryPoint to) =>
        GeoDistance.HaversineMeters(
            from.Latitude!.Value,
            from.Longitude!.Value,
            to.Latitude!.Value,
            to.Longitude!.Value);
}
