using GpsTcpProxy.Models;

namespace GpsTcpProxy.Services;

public static class TrackAlgorithmProfiles
{
    public const string Balanced = "balanced";
    public const string Strict = "strict";
    public const string Gentle = "gentle";
    public const string Smooth = "smooth";
    public const string Raw = "raw";

    public static readonly string DefaultId = Balanced;

    public sealed class Profile
    {
        public required string Id { get; init; }
        public required string Label { get; init; }
        public required string Description { get; init; }
        public bool UsesProcessedCache { get; init; }
        public bool CollapseCreep { get; init; }
        public bool ApplyJitterFilter { get; init; }
        public bool ApplyMedianSmooth { get; init; }
        public int MedianWindow { get; init; }
        public required Func<TrackProcessingSettings, TrackProcessingSettings> ResolveSettings { get; init; }
    }

    private static readonly IReadOnlyDictionary<string, Profile> Profiles =
        new Dictionary<string, Profile>(StringComparer.OrdinalIgnoreCase)
        {
            [Balanced] = new Profile
            {
                Id = Balanced,
                Label = "Сбалансированный",
                Description = "Кэш + улучшенный фильтр выбросов, умеренное сглаживание стоянок",
                UsesProcessedCache = true,
                CollapseCreep = true,
                ApplyJitterFilter = true,
                ApplyMedianSmooth = false,
                MedianWindow = 0,
                ResolveSettings = CloneBalanced
            },
            [Strict] = new Profile
            {
                Id = Strict,
                Label = "Строгий",
                Description = "Агрессивное удаление скачков и дребезга, компактные стоянки",
                UsesProcessedCache = false,
                CollapseCreep = true,
                ApplyJitterFilter = true,
                ApplyMedianSmooth = false,
                MedianWindow = 0,
                ResolveSettings = CloneStrict
            },
            [Gentle] = new Profile
            {
                Id = Gentle,
                Label = "Бережный",
                Description = "Минимум фильтрации — больше деталей маршрута и шума GPS",
                UsesProcessedCache = false,
                CollapseCreep = false,
                ApplyJitterFilter = false,
                ApplyMedianSmooth = false,
                MedianWindow = 0,
                ResolveSettings = CloneGentle
            },
            [Smooth] = new Profile
            {
                Id = Smooth,
                Label = "Сглаженный",
                Description = "Медианное сглаживание + сильное упрощение линии движения",
                UsesProcessedCache = false,
                CollapseCreep = true,
                ApplyJitterFilter = true,
                ApplyMedianSmooth = true,
                MedianWindow = 5,
                ResolveSettings = CloneSmooth
            },
            [Raw] = new Profile
            {
                Id = Raw,
                Label = "Сырой",
                Description = "Исходные точки с лёгким фильтром явных выбросов",
                UsesProcessedCache = false,
                CollapseCreep = false,
                ApplyJitterFilter = false,
                ApplyMedianSmooth = false,
                MedianWindow = 0,
                ResolveSettings = CloneRaw
            }
        };

    public static IReadOnlyList<TrackAlgorithmInfo> List() =>
        Profiles.Values
            .Select(profile => new TrackAlgorithmInfo
            {
                Id = profile.Id,
                Label = profile.Label,
                Description = profile.Description,
                UsesCache = profile.UsesProcessedCache
            })
            .ToArray();

    public static Profile Resolve(string? algorithmId)
    {
        if (string.IsNullOrWhiteSpace(algorithmId))
            return Profiles[Balanced];

        return Profiles.TryGetValue(algorithmId.Trim(), out var profile)
            ? profile
            : Profiles[Balanced];
    }

    public static bool IsKnown(string? algorithmId) =>
        !string.IsNullOrWhiteSpace(algorithmId) && Profiles.ContainsKey(algorithmId.Trim());

    private static TrackProcessingSettings CloneBase(TrackProcessingSettings source) =>
        new()
        {
            Enabled = source.Enabled,
            RunEverySeconds = source.RunEverySeconds,
            ProcessingDelayMinutes = source.ProcessingDelayMinutes,
            StationaryMinDurationMinutes = source.StationaryMinDurationMinutes,
            StationaryMinPoints = source.StationaryMinPoints,
            StationaryRadiusMeters = source.StationaryRadiusMeters,
            StationaryMaxAverageSpeedKmh = source.StationaryMaxAverageSpeedKmh,
            StationaryMaxPeakSpeedKmh = source.StationaryMaxPeakSpeedKmh,
            StationaryHourlyIntervalMinutes = source.StationaryHourlyIntervalMinutes,
            MaxStationarySegmentHours = source.MaxStationarySegmentHours,
            InitialLookbackDays = source.InitialLookbackDays,
            JumpDistanceMeters = source.JumpDistanceMeters,
            ReturnDistanceMeters = source.ReturnDistanceMeters,
            JumpTimeSeconds = source.JumpTimeSeconds,
            DouglasPeuckerToleranceMeters = source.DouglasPeuckerToleranceMeters,
            BriefStopMinDurationSeconds = source.BriefStopMinDurationSeconds,
            BriefStopMaxDurationMinutes = source.BriefStopMaxDurationMinutes,
            BriefStopMinPoints = source.BriefStopMinPoints,
            BriefStopRadiusMeters = source.BriefStopRadiusMeters,
            BriefStopMaxAverageSpeedKmh = source.BriefStopMaxAverageSpeedKmh,
            BriefStopMaxPeakSpeedKmh = source.BriefStopMaxPeakSpeedKmh,
            VehicleMaxSpeedKmh = source.VehicleMaxSpeedKmh,
            PhoneMaxSpeedKmh = source.PhoneMaxSpeedKmh,
            JitterDistanceMeters = source.JitterDistanceMeters,
            JitterWindowSeconds = source.JitterWindowSeconds,
            JitterMinOscillations = source.JitterMinOscillations,
            StickyClusterMinSeconds = source.StickyClusterMinSeconds,
            DisplayImpossibleSpeedKmh = source.DisplayImpossibleSpeedKmh,
            CollapseCreep = source.CollapseCreep
        };

    private static TrackProcessingSettings CloneBalanced(TrackProcessingSettings source)
    {
        var settings = CloneBase(source);
        settings.StationaryRadiusMeters = Math.Min(settings.StationaryRadiusMeters, 150);
        settings.CollapseCreep = true;
        return settings;
    }

    private static TrackProcessingSettings CloneStrict(TrackProcessingSettings source)
    {
        var settings = CloneBase(source);
        settings.JumpDistanceMeters = Math.Min(settings.JumpDistanceMeters, 180);
        settings.ReturnDistanceMeters = Math.Min(settings.ReturnDistanceMeters, 80);
        settings.JumpTimeSeconds = Math.Max(settings.JumpTimeSeconds, 180);
        settings.StationaryRadiusMeters = Math.Min(settings.StationaryRadiusMeters, 90);
        settings.DouglasPeuckerToleranceMeters = Math.Max(settings.DouglasPeuckerToleranceMeters, 28);
        settings.JitterDistanceMeters = Math.Min(settings.JitterDistanceMeters, 35);
        settings.JitterMinOscillations = 2;
        settings.VehicleMaxSpeedKmh = Math.Min(settings.VehicleMaxSpeedKmh, 150);
        settings.PhoneMaxSpeedKmh = Math.Min(settings.PhoneMaxSpeedKmh, 70);
        settings.DisplayImpossibleSpeedKmh = Math.Min(settings.DisplayImpossibleSpeedKmh, 100);
        settings.CollapseCreep = true;
        return settings;
    }

    private static TrackProcessingSettings CloneGentle(TrackProcessingSettings source)
    {
        var settings = CloneBase(source);
        settings.JumpDistanceMeters = Math.Max(settings.JumpDistanceMeters, 450);
        settings.ReturnDistanceMeters = Math.Max(settings.ReturnDistanceMeters, 140);
        settings.StationaryRadiusMeters = Math.Max(settings.StationaryRadiusMeters, 250);
        settings.DouglasPeuckerToleranceMeters = Math.Min(settings.DouglasPeuckerToleranceMeters, 8);
        settings.JitterDistanceMeters = Math.Max(settings.JitterDistanceMeters, 70);
        settings.DisplayImpossibleSpeedKmh = Math.Max(settings.DisplayImpossibleSpeedKmh, 160);
        settings.CollapseCreep = false;
        return settings;
    }

    private static TrackProcessingSettings CloneSmooth(TrackProcessingSettings source)
    {
        var settings = CloneBase(source);
        settings.StationaryRadiusMeters = Math.Min(settings.StationaryRadiusMeters, 120);
        settings.DouglasPeuckerToleranceMeters = Math.Max(settings.DouglasPeuckerToleranceMeters, 35);
        settings.JitterDistanceMeters = Math.Min(settings.JitterDistanceMeters, 45);
        settings.CollapseCreep = true;
        return settings;
    }

    private static TrackProcessingSettings CloneRaw(TrackProcessingSettings source)
    {
        var settings = CloneBase(source);
        settings.JumpDistanceMeters = Math.Max(settings.JumpDistanceMeters, 400);
        settings.ReturnDistanceMeters = Math.Max(settings.ReturnDistanceMeters, 120);
        settings.CollapseCreep = false;
        return settings;
    }
}
