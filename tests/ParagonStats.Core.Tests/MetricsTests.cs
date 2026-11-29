using ParagonStats.Core.Stats;

namespace ParagonStats.Core.Tests;

public sealed class MetricsTests
{
    [Fact]
    public void Snapshot_rates_derive_from_value_over_window()
    {
        MetricSnapshot snapshot = MetricSnapshot.Compute(100m, TimeSpan.FromMinutes(2));
        Assert.Equal(100m, snapshot.Value);
        Assert.Equal(50m, snapshot.PerMinute);
        Assert.Equal(3000m, snapshot.PerHour);
    }

    [Fact]
    public void Zero_or_negative_window_yields_zero_rates_never_infinity()
    {
        Assert.Equal(0m, MetricSnapshot.Compute(100m, TimeSpan.Zero).PerMinute);
        Assert.Equal(0m, MetricSnapshot.Compute(100m, TimeSpan.FromSeconds(-5)).PerHour);
    }
}
