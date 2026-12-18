namespace GpsTcpProxy.Models;

public sealed class TrackAlgorithmInfo
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public required string Description { get; init; }
    public bool UsesCache { get; init; }
}

public sealed class TrackAlgorithmsResponse
{
    public required string DefaultAlgorithm { get; init; }
    public required IReadOnlyList<TrackAlgorithmInfo> Algorithms { get; init; }
}
