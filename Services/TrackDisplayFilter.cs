using System.Globalization;
using GpsTcpProxy.Models;

namespace GpsTcpProxy.Services;

public static class TrackDisplayFilter
{
    public static TrackPointDto[] FilterDisplayOutliers(
        TrackPointDto[] points,
        TrackProcessingSettings settings)
    {
        if (points.Length < 3)
            return points;

        var keep = new bool[points.Length];
        Array.Fill(keep, true);

        for (var index = 1; index < points.Length - 1; index++)
        {
            if (!HasDisplayCoordinates(points[index - 1], points[index], points[index + 1]))
                continue;

            var distanceAb = DisplayDistanceMeters(points[index - 1], points[index]);
            var distanceBc = DisplayDistanceMeters(points[index], points[index + 1]);
            var distanceAc = DisplayDistanceMeters(points[index - 1], points[index + 1]);
            var timeAb = DisplayTimeDeltaSeconds(points[index - 1], points[index]);
            var timeBc = DisplayTimeDeltaSeconds(points[index], points[index + 1]);

            if (distanceAb > settings.JumpDistanceMeters &&
                distanceBc > settings.JumpDistanceMeters &&
                distanceAc < settings.ReturnDistanceMeters &&
                timeAb < settings.JumpTimeSeconds &&
                timeBc < settings.JumpTimeSeconds)
                keep[index] = false;
        }

        for (var index = 1; index < points.Length; index++)
        {
            if (!keep[index] || !HasDisplayCoordinates(points[index - 1], points[index]))
                continue;

            var distanceMeters = DisplayDistanceMeters(points[index - 1], points[index]);
            var timeSeconds = DisplayTimeDeltaSeconds(points[index - 1], points[index]);
            if (timeSeconds <= 0 || timeSeconds > settings.JumpTimeSeconds || distanceMeters <= settings.JumpDistanceMeters)
                continue;

            var speedKmh = distanceMeters / 1000d / (timeSeconds / 3600d);
            if (speedKmh <= settings.DisplayImpossibleSpeedKmh)
                continue;

            if (TryGetSpikeRecoveryLeg(points, index, settings, out var spikeIndex))
            {
                RemoveSpikeLandingCluster(points, spikeIndex, keep, settings);
                continue;
            }

            for (var clusterIndex = index; clusterIndex < points.Length; clusterIndex++)
            {
                if (!keep[clusterIndex])
                    break;

                if (DisplayDistanceMeters(points[index], points[clusterIndex]) > settings.ReturnDistanceMeters)
                    break;

                keep[clusterIndex] = false;
            }
        }

        return RemoveStickyFalseClusters(
            points.Where((_, index) => keep[index]).ToArray(),
            settings);
    }

    private static bool TryGetSpikeRecoveryLeg(
        TrackPointDto[] points,
        int index,
        TrackProcessingSettings settings,
        out int spikeIndex)
    {
        spikeIndex = -1;

        if (index < 2)
            return false;

        var anchorIndex = index - 2;
        while (anchorIndex >= 0)
        {
            var jumpToNext = DisplayDistanceMeters(points[anchorIndex], points[anchorIndex + 1]);
            if (jumpToNext > settings.JumpDistanceMeters)
                break;

            anchorIndex--;
        }

        if (anchorIndex < 0)
            return false;

        spikeIndex = anchorIndex + 1;
        var anchor = points[anchorIndex];
        var spike = points[spikeIndex];
        var current = points[index];
        var distSpikeToAnchor = DisplayDistanceMeters(anchor, spike);
        var distCurrentToAnchor = DisplayDistanceMeters(anchor, current);
        var distCurrentToSpike = DisplayDistanceMeters(spike, current);

        return distSpikeToAnchor > settings.JumpDistanceMeters
            && distCurrentToSpike > settings.ReturnDistanceMeters
            && distCurrentToAnchor < distSpikeToAnchor;
    }

    private static void RemoveSpikeLandingCluster(
        TrackPointDto[] points,
        int spikeIndex,
        bool[] keep,
        TrackProcessingSettings settings)
    {
        keep[spikeIndex] = false;

        for (var clusterIndex = spikeIndex + 1; clusterIndex < points.Length; clusterIndex++)
        {
            if (!keep[clusterIndex])
                continue;

            if (DisplayDistanceMeters(points[spikeIndex], points[clusterIndex]) > settings.ReturnDistanceMeters)
                break;

            keep[clusterIndex] = false;
        }
    }

    private static TrackPointDto[] RemoveStickyFalseClusters(
        TrackPointDto[] points,
        TrackProcessingSettings settings)
    {
        if (points.Length < 3)
            return points;

        var keep = Enumerable.Repeat(true, points.Length).ToArray();
        var index = 0;

        while (index < points.Length)
        {
            var clusterEnd = index;
            while (clusterEnd + 1 < points.Length &&
                   HasDisplayCoordinates(points[index], points[clusterEnd + 1]) &&
                   DisplayDistanceMeters(points[index], points[clusterEnd + 1]) <= settings.ReturnDistanceMeters)
                clusterEnd++;

            if (clusterEnd > index && index > 0 && clusterEnd < points.Length - 1)
            {
                var clusterDurationSec = DisplayTimeDeltaSeconds(points[index], points[clusterEnd]);
                var offsetFromPrev = DisplayDistanceMeters(points[index - 1], points[index]);
                var continuesFromPreviousRoute = DisplayDistanceMeters(
                    points[clusterEnd + 1],
                    points[index - 1]) <= settings.ReturnDistanceMeters;

                if (clusterDurationSec >= settings.StickyClusterMinSeconds &&
                    offsetFromPrev > settings.JumpDistanceMeters &&
                    DisplayDistanceMeters(points[clusterEnd], points[clusterEnd + 1]) > settings.ReturnDistanceMeters &&
                    continuesFromPreviousRoute)
                {
                    for (var clusterIndex = index; clusterIndex <= clusterEnd; clusterIndex++)
                        keep[clusterIndex] = false;
                }
            }

            index = clusterEnd + 1;
        }

        return points.Where((_, clusterIndex) => keep[clusterIndex]).ToArray();
    }

    private static bool HasDisplayCoordinates(params TrackPointDto[] points) =>
        points.All(point => point.Lat.HasValue && point.Lon.HasValue);

    private static double DisplayDistanceMeters(TrackPointDto from, TrackPointDto to) =>
        GeoDistance.HaversineMeters(from.Lat!.Value, from.Lon!.Value, to.Lat!.Value, to.Lon!.Value);

    private static double DisplayTimeDeltaSeconds(TrackPointDto from, TrackPointDto to)
    {
        if (!TryParseDisplayTimeUtc(from.TimeUtc, out var fromUtc) ||
            !TryParseDisplayTimeUtc(to.TimeUtc, out var toUtc))
            return double.MaxValue;

        return Math.Max(0, (toUtc - fromUtc).TotalSeconds);
    }

    private static bool TryParseDisplayTimeUtc(string timeUtc, out DateTime parsedUtc) =>
        DateTime.TryParse(
            timeUtc,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out parsedUtc);
}
