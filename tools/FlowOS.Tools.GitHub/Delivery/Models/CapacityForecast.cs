namespace FlowOS.Tools.GitHub.Delivery.Models;

public sealed record CapacityForecast
{
    public double AverageThroughputPerIteration { get; init; }
    public int HistoricalIterationCount { get; init; }
    public IReadOnlyList<IterationForecast> Iterations { get; init; } = Array.Empty<IterationForecast>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

public sealed record IterationForecast(int IterationNumber, double ForecastedCapacity);
