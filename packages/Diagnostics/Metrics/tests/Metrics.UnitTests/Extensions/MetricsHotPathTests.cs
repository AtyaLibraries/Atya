using System.Diagnostics;
using System.Diagnostics.Metrics;
using Atya.Diagnostics.Metrics.Extensions;
using Atya.Diagnostics.Metrics.Instruments;
using Atya.Diagnostics.Metrics.Options;
using Atya.Diagnostics.Metrics.Tags;
using Metrics.UnitTests.TestUtilities;

namespace Metrics.UnitTests.Extensions;

/// <summary>
/// ATYA-070: the allocation-free recording paths record the same measurements as the array paths, and they do not
/// allocate per call.
/// </summary>
public sealed class MetricsHotPathTests
{
    [Fact]
    public void Span_And_TagList_Paths_Record_The_Same_Value_And_Tags_As_The_Array_Path()
    {
        using var accessor = NewAccessor();
        using var collector = new MetricCollector<long>(accessor.Meter, "orders.total");
        var counter = accessor.CreateCounter<long>("orders.total");
        var operation = MetricTags.Operation("Create");
        var status = MetricTags.Status("ok");
        KeyValuePair<string, object?>[] array = [operation, status];
        var tagList = new TagList { operation, status };

        counter.Increment(array);
        counter.Increment(operation, status);
        counter.Increment(in tagList);
        counter.IncrementBy(5, array);
        counter.IncrementBy(5, operation, status);
        counter.IncrementBy(5, in tagList);

        _ = collector.Measurements.Select(m => m.Value).Should().Equal(1L, 1L, 1L, 5L, 5L, 5L);
        foreach (var measurement in collector.Measurements)
        {
            AssertTags(measurement.Tags, operation, status);
        }
    }

    [Fact]
    public void Success_And_Failure_Append_The_Outcome_Tag_On_Every_Path_And_Keep_The_Callers_Tags()
    {
        using var accessor = NewAccessor();
        using var collector = new MetricCollector<int>(accessor.Meter, "orders.total");
        var counter = accessor.CreateCounter<int>("orders.total");
        var operation = MetricTags.Operation("Create");
        KeyValuePair<string, object?>[] array = [operation];
        var tagList = new TagList { operation };

        counter.IncrementSuccess(array);
        counter.IncrementSuccess(operation);
        counter.IncrementSuccess(in tagList);
        counter.IncrementFailure(array);
        counter.IncrementFailure(operation);
        counter.IncrementFailure(in tagList);
        counter.IncrementSuccess();
        counter.IncrementFailure();

        var measurements = collector.Measurements;
        _ = measurements.Should().HaveCount(8);
        foreach (var measurement in measurements.Take(3))
        {
            AssertTags(measurement.Tags, operation, MetricTags.OutcomeSuccess());
        }

        foreach (var measurement in measurements.Skip(3).Take(3))
        {
            AssertTags(measurement.Tags, operation, MetricTags.OutcomeFailure());
        }

        AssertTags(measurements[6].Tags, MetricTags.OutcomeSuccess());
        AssertTags(measurements[7].Tags, MetricTags.OutcomeFailure());
        _ = tagList.Count.Should().Be(1, "the caller's TagList is copied, never mutated");
        AssertTags(array, operation);
    }

    [Fact]
    public void RecordDuration_Records_The_Same_Value_And_Tags_On_Every_Path()
    {
        using var accessor = NewAccessor();
        using var collector = new MetricCollector<double>(accessor.Meter, "duration");
        var histogram = accessor.CreateHistogram<double>("duration", "ms");
        var operation = MetricTags.Operation("Create");
        KeyValuePair<string, object?>[] array = [operation];
        var tagList = new TagList { operation };
        var elapsed = TimeSpan.FromMilliseconds(12.5);

        histogram.RecordDuration(elapsed, array);
        histogram.RecordDuration(elapsed, operation);
        histogram.RecordDuration(elapsed, in tagList);

        _ = collector.Measurements.Select(m => m.Value).Should().Equal(12.5, 12.5, 12.5);
        foreach (var measurement in collector.Measurements)
        {
            AssertTags(measurement.Tags, operation);
        }
    }

    [Fact]
    public void Every_Counter_Width_Records_Value_And_Tags_On_Every_Path()
    {
        using var accessor = NewAccessor();
        using var longCollector = new MetricCollector<long>(accessor.Meter, "wide.total");
        using var intCollector = new MetricCollector<int>(accessor.Meter, "narrow.total");
        var wide = accessor.CreateCounter<long>("wide.total");
        var narrow = accessor.CreateCounter<int>("narrow.total");
        var operation = MetricTags.Operation("Create");
        KeyValuePair<string, object?>[] array = [operation];
        var tagList = new TagList { operation };

        wide.IncrementSuccess(array);
        wide.IncrementSuccess(operation);
        wide.IncrementSuccess(in tagList);
        wide.IncrementFailure(array);
        wide.IncrementFailure(operation);
        wide.IncrementFailure(in tagList);

        narrow.Increment(array);
        narrow.Increment(operation);
        narrow.Increment(in tagList);
        narrow.IncrementBy(4, array);
        narrow.IncrementBy(4, operation);
        narrow.IncrementBy(4, in tagList);

        _ = longCollector.Measurements.Should().HaveCount(6);
        foreach (var measurement in longCollector.Measurements.Take(3))
        {
            AssertTags(measurement.Tags, operation, MetricTags.OutcomeSuccess());
        }

        foreach (var measurement in longCollector.Measurements.Skip(3))
        {
            AssertTags(measurement.Tags, operation, MetricTags.OutcomeFailure());
        }

        _ = intCollector.Measurements.Select(m => m.Value).Should().Equal(1, 1, 1, 4, 4, 4);
        foreach (var measurement in intCollector.Measurements)
        {
            AssertTags(measurement.Tags, operation);
        }
    }

    [Fact]
    public void Every_Histogram_Width_And_Elapsed_Kind_Records_On_Every_Path()
    {
        using var accessor = NewAccessor();
        using var doubleCollector = new MetricCollector<double>(accessor.Meter, "d.duration");
        using var longCollector = new MetricCollector<long>(accessor.Meter, "l.duration");
        var doubles = accessor.CreateHistogram<double>("d.duration", "ms");
        var longs = accessor.CreateHistogram<long>("l.duration", "ms");
        var operation = MetricTags.Operation("Create");
        KeyValuePair<string, object?>[] array = [operation];
        var tagList = new TagList { operation };
        var elapsed = TimeSpan.FromMilliseconds(7);
        var stopwatch = Stopwatch.StartNew();

        doubles.RecordDuration(stopwatch, array);
        doubles.RecordDuration(stopwatch, operation);
        doubles.RecordDuration(stopwatch, in tagList);
        longs.RecordDuration(elapsed, array);
        longs.RecordDuration(elapsed, operation);
        longs.RecordDuration(elapsed, in tagList);
        longs.RecordDuration(stopwatch, array);
        longs.RecordDuration(stopwatch, operation);
        longs.RecordDuration(stopwatch, in tagList);

        _ = doubleCollector.Measurements.Should().HaveCount(3);
        _ = longCollector.Measurements.Should().HaveCount(6);
        _ = longCollector.Measurements.Take(3).Select(m => m.Value).Should().Equal(7L, 7L, 7L);
        foreach (var measurement in doubleCollector.Measurements.Select(m => m.Tags).Concat(longCollector.Measurements.Select(m => m.Tags)))
        {
            AssertTags(measurement, operation);
        }
    }

    [Fact]
    public void The_Inline_Paths_Do_Not_Allocate_Per_Call()
    {
        using var accessor = NewAccessor();
        var counter = accessor.CreateCounter<long>("orders.total");
        var histogram = accessor.CreateHistogram<double>("duration", "ms");
        var operation = MetricTags.Operation("Create");
        var status = MetricTags.Status("ok");
        var elapsed = TimeSpan.FromMilliseconds(3);
        var tagList = new TagList { operation, status };
        using var listener = Listen(accessor.Meter);

        static void Warm(Counter<long> counter, Histogram<double> histogram, KeyValuePair<string, object?> a, KeyValuePair<string, object?> b, TimeSpan elapsed)
        {
            counter.Increment(a, b);
            counter.IncrementSuccess(a, b);
            counter.IncrementFailure(a, b);
            histogram.RecordDuration(elapsed, a, b);
        }

        Warm(counter, histogram, operation, status, elapsed);
        const int iterations = 20_000;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < iterations; i++)
        {
            Warm(counter, histogram, operation, status, elapsed);
            counter.IncrementSuccess(in tagList);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        _ = allocated.Should().BeLessThan(
            iterations,
            "5 recordings x {0} iterations must not cost even one byte per iteration on the inline paths (measured: {1} bytes)",
            iterations,
            allocated);
    }

    private static void AssertTags(IEnumerable<KeyValuePair<string, object?>> actual, params KeyValuePair<string, object?>[] expected) =>
        actual.Select(tag => $"{tag.Key}={tag.Value}").Should().Equal(expected.Select(tag => $"{tag.Key}={tag.Value}"));

    private static MeterAccessor NewAccessor() =>
        new(Microsoft.Extensions.Options.Options.Create(new MetricsOptions { MeterName = "Samples.HotPath" }));

    private static MeterListener Listen(Meter meter)
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter == meter)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>(static (_, _, _, _) => { });
        listener.SetMeasurementEventCallback<double>(static (_, _, _, _) => { });
        listener.Start();
        return listener;
    }
}
