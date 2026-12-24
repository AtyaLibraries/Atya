// <copyright file="ExceptionMetadataPolicyTests.cs" company="Atya">
// Copyright (c) Atya. All rights reserved.
// </copyright>

using System.Text.Json;
using Atya.Errors.Exceptions;

namespace Exceptions.UnitTests;

public sealed class ExceptionMetadataPolicyTests
{
    private static readonly HashSet<string> s_allowed = new(StringComparer.Ordinal) { "keep", "kkkkk", "  " };

    private static readonly int[] s_pair = [1, 2];

    private enum Severity
    {
        High,
    }

    private static IReadOnlyDictionary<string, object?> Apply(IDictionary<string, object?> metadata, ExceptionMetadataPolicy? policy = null) =>
        (policy ?? ExceptionMetadataPolicy.Default).Apply(new Dictionary<string, object?>(metadata));

    [Fact]
    public void Scalars_PassThrough_AndEnumsAndCharsBecomeText()
    {
        var id = Guid.NewGuid();
        var when = DateTimeOffset.UtcNow;
        var projected = Apply(new Dictionary<string, object?>
        {
            ["n"] = 1,
            ["l"] = 2L,
            ["d"] = 1.5d,
            ["m"] = 2.5m,
            ["b"] = true,
            ["g"] = id,
            ["t"] = when,
            ["s"] = "text",
            ["e"] = Severity.High,
            ["c"] = 'x',
            ["null"] = null,
            ["span"] = TimeSpan.FromSeconds(1),
            ["date"] = new DateOnly(2026, 1, 2),
            ["time"] = new TimeOnly(1, 2),
        });

        projected["n"].Should().Be(1);
        projected["l"].Should().Be(2L);
        projected["d"].Should().Be(1.5d);
        projected["m"].Should().Be(2.5m);
        projected["b"].Should().Be(true);
        projected["g"].Should().Be(id);
        projected["t"].Should().Be(when);
        projected["s"].Should().Be("text");
        projected["e"].Should().Be("High");
        projected["c"].Should().Be("x");
        projected["null"].Should().BeNull();
        projected["span"].Should().Be(TimeSpan.FromSeconds(1));
        projected["date"].Should().Be(new DateOnly(2026, 1, 2));
        projected["time"].Should().Be(new TimeOnly(1, 2));
    }

    [Fact]
    public void LongStrings_AreTruncated_AtTheLimit()
    {
        var projected = Apply(
            new Dictionary<string, object?> { ["long"] = new string('a', 1000), ["exact"] = new string('b', 10) },
            new ExceptionMetadataPolicy { MaxStringLength = 10 });

        ((string)projected["long"]!).Should().HaveLength(10);
        ((string)projected["exact"]!).Should().HaveLength(10);
    }

    [Fact]
    public void Keys_AreFilteredByTheAllowlist_TheLengthLimit_AndBlankness()
    {
        var projected = Apply(
            new Dictionary<string, object?> { ["keep"] = 1, ["drop"] = 2, [new string('k', 5)] = 3, ["  "] = 4 },
            new ExceptionMetadataPolicy { AllowedKeys = s_allowed, MaxKeyLength = 4 });

        projected.Keys.Should().BeEquivalentTo(["keep"]);
    }

    [Fact]
    public void ANullAllowlist_AllowsEveryKey_AndTheAllowlistIsCaseSensitive()
    {
        Apply(new Dictionary<string, object?> { ["Any"] = 1 }).Should().ContainKey("Any");
        Apply(
                new Dictionary<string, object?> { ["Keep"] = 1 },
                new ExceptionMetadataPolicy { AllowedKeys = new HashSet<string> { "keep" } })
            .Should().BeEmpty();
    }

    [Fact]
    public void Entries_AreCapped_InOrdinalKeyOrder()
    {
        var source = Enumerable.Range(0, 50).ToDictionary(index => "k" + index.ToString("D2", System.Globalization.CultureInfo.InvariantCulture), index => (object?)index);

        var projected = Apply(source!, new ExceptionMetadataPolicy { MaxEntries = 3 });

        projected.Keys.Should().Equal("k00", "k01", "k02");
    }

    [Fact]
    public void NestedDictionariesAndSequences_AreProjected_UpToTheDepth_AndThenReplacedByTheTypeName()
    {
        var nested = new Dictionary<string, object?>
        {
            ["list"] = new List<object?> { 1, "two", new Dictionary<string, object?> { ["deep"] = s_pair } },
            ["map"] = new Dictionary<string, object?> { ["inner"] = new Dictionary<string, object?> { ["leaf"] = new Dictionary<string, object?> { ["x"] = 1 } } },
        };

        var projected = Apply(nested, new ExceptionMetadataPolicy { MaxDepth = 2 });

        var list = (object?[])projected["list"]!;
        list[0].Should().Be(1);
        list[1].Should().Be("two");
        ((IReadOnlyDictionary<string, object?>)list[2]!)["deep"].Should().Be("Int32[]");
        var map = (IReadOnlyDictionary<string, object?>)projected["map"]!;
        ((IReadOnlyDictionary<string, object?>)map["inner"]!)["leaf"].Should().Be("Dictionary`2");
    }

    [Fact]
    public void ADepthOfZero_ReplacesEveryCollectionByItsTypeName()
    {
        var projected = Apply(
            new Dictionary<string, object?> { ["list"] = new List<int> { 1 }, ["map"] = new Dictionary<string, int>(), ["scalar"] = 1 },
            new ExceptionMetadataPolicy { MaxDepth = 0 });

        projected["list"].Should().Be("List`1");
        projected["map"].Should().Be("Dictionary`2");
        projected["scalar"].Should().Be(1);
    }

    [Fact]
    public void Sequences_AreCapped_PerCollection()
    {
        var projected = Apply(
            new Dictionary<string, object?> { ["list"] = Enumerable.Range(0, 100).ToList() },
            new ExceptionMetadataPolicy { MaxCollectionItems = 4 });

        ((object?[])projected["list"]!).Should().HaveCount(4);
    }

    [Fact]
    public void ArbitraryObjects_AreNeverStringified_SoSecretsDoNotLeak()
    {
        var projected = Apply(new Dictionary<string, object?> { ["connection"] = new Secretive() });

        projected["connection"].Should().Be(nameof(Secretive));
        JsonSerializer.Serialize(projected).Should().NotContain("hunter2");
    }

    [Fact]
    public void ACyclicStructure_IsBoundedByTheDepth()
    {
        var loop = new Dictionary<string, object?>();
        loop["self"] = loop;

        var projected = Apply(new Dictionary<string, object?> { ["loop"] = loop });

        JsonSerializer.Serialize(projected).Length.Should().BeLessThan(200);
    }

    [Fact]
    public void NonStringDictionaryKeys_AreReadAsText()
    {
        var projected = Apply(new Dictionary<string, object?> { ["map"] = new Dictionary<int, string> { [7] = "seven" } });

        ((IReadOnlyDictionary<string, object?>)projected["map"]!)["7"].Should().Be("seven");
    }

    [Fact]
    public void TheProjection_IsReadOnly_AndDoesNotMutateTheSource()
    {
        var source = new Dictionary<string, object?> { ["a"] = new string('x', 1000) };

        var projected = ExceptionMetadataPolicy.Default.Apply(source);

        ((string)source["a"]!).Should().HaveLength(1000);
        (projected as IDictionary<string, object?>)!.IsReadOnly.Should().BeTrue();
    }

    [Fact]
    public void Apply_NullMetadata_Throws()
    {
        var act = () => ExceptionMetadataPolicy.Default.Apply(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(0, 1, 1, 0, 1)]
    [InlineData(1, 0, 1, 0, 1)]
    [InlineData(1, 1, 0, 0, 1)]
    [InlineData(1, 1, 1, -1, 1)]
    [InlineData(1, 1, 1, 0, 0)]
    public void ANonPositiveLimit_IsRejected(int entries, int keyLength, int stringLength, int depth, int items)
    {
        var policy = new ExceptionMetadataPolicy
        {
            MaxEntries = entries,
            MaxKeyLength = keyLength,
            MaxStringLength = stringLength,
            MaxDepth = depth,
            MaxCollectionItems = items,
        };

        var act = () => policy.Apply(new Dictionary<string, object?>());

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void GetBoundedMetadata_UsesTheDefaultOrTheSuppliedPolicy()
    {
        var exception = new NotFoundException(
            "Missing.",
            metadata: new Dictionary<string, object?> { ["keep"] = new string('a', 500), ["other"] = 1 });

        var byDefault = exception.GetBoundedMetadata();
        var custom = exception.GetBoundedMetadata(new ExceptionMetadataPolicy { AllowedKeys = new HashSet<string> { "other" } });

        ((string)byDefault["keep"]!).Should().HaveLength(256);
        custom.Keys.Should().BeEquivalentTo(["other"]);
        ((string)exception.Metadata["keep"]!).Should().HaveLength(500, "the original metadata is untouched");
    }

    [Fact]
    public void TheMetadataOfAnException_IsASnapshot_ThatTheCallerCannotMutate()
    {
        var source = new Dictionary<string, object?> { ["a"] = 1 };
        var exception = new ConflictException("Conflict.", metadata: source);

        source["a"] = 2;
        source["b"] = 3;

        exception.Metadata.Should().HaveCount(1);
        exception.Metadata["a"].Should().Be(1);
        (exception.Metadata is IDictionary<string, object?> writable && !writable.IsReadOnly).Should().BeFalse();
    }

    private sealed class Secretive
    {
        public static string Password => "hunter2";

        public override string ToString() => "Server=db;Password=hunter2";
    }
}
