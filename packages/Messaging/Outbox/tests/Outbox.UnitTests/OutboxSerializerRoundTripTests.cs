using System.Text.Json;
using Atya.Messaging.Abstractions;

namespace Atya.Messaging.Outbox.UnitTests;

/// <summary>
/// ATYA-061 property-style tests for the outbox serializer: many seeded random messages must survive
/// serialize-then-deserialize unchanged, and hostile payloads must fail as terminal payload errors, never crash.
/// </summary>
public sealed class OutboxSerializerRoundTripTests
{
    private static readonly DateTimeOffset s_now = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    private readonly OutboxMessageSerializer _serializer = new(new OutboxContractRegistry()
        .Register<Sample>("samples.sample")
        .Register<SampleV2>("samples.sample", 2));

    public enum Color
    {
        Red = 0,
        Green = 1,
        Blue = 2,
    }

    [Fact]
    public void Random_Messages_Round_Trip_Exactly()
    {
        var random = new Random(20261209);
        for (int iteration = 0; iteration < 500; iteration++)
        {
            Sample original = NextSample(random);
            var envelope = MessageEnvelope.Create(original, new MessagePublishOptions("m-" + iteration, "c-" + iteration, new Dictionary<string, string> { ["tenant"] = NextText(random, 20) }));

            OutboxMessage row = _serializer.Serialize(envelope, s_now);
            (Type type, object message) = _serializer.Deserialize(row);

            type.Should().Be(typeof(Sample));
            message.Should().BeEquivalentTo(original, "iteration {0}", iteration);
            row.ContractName.Should().Be("samples.sample");
            row.SchemaVersion.Should().Be(1);
            row.MessageId.Should().Be("m-" + iteration);
            row.CorrelationId.Should().Be("c-" + iteration);
            row.Headers.Should().ContainKey("tenant");
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\"quoted\" and \\backslashed\\")]
    [InlineData("line1\nline2\r\n\ttabbed")]
    [InlineData("control \u0001\u0002\u001f chars")]
    [InlineData("unicode é中文 emoji \U0001F600 surrogate")]
    [InlineData("</script><!-- html-ish & <b>markup</b> -->")]
    [InlineData("{\"nested\":\"json\"}")]
    [InlineData("null")]
    public void Awkward_Strings_Round_Trip(string text)
    {
        Sample original = NewSample(text);

        (_, object message) = _serializer.Deserialize(_serializer.Serialize(MessageEnvelope.Create(original, null), s_now));

        message.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void Numeric_And_Temporal_Extremes_Round_Trip()
    {
        Sample[] extremes =
        [
            NewSample("min") with { Number = long.MinValue, Amount = decimal.MinValue, Ratio = double.Epsilon, At = DateTimeOffset.MinValue, Items = [int.MinValue] },
            NewSample("max") with { Number = long.MaxValue, Amount = decimal.MaxValue, Ratio = double.MaxValue, At = DateTimeOffset.MaxValue, Items = [int.MaxValue] },
            NewSample("precise") with { Amount = 0.0000000000000000000000000001m, Ratio = 0.1 + 0.2, At = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(5.5)) },
            NewSample("empty") with { Items = [], Tags = [], Optional = null },
        ];

        foreach (Sample original in extremes)
        {
            (_, object message) = _serializer.Deserialize(_serializer.Serialize(MessageEnvelope.Create(original, null), s_now));

            message.Should().BeEquivalentTo(original, o => o.Using<DateTimeOffset>(c => c.Subject.Should().Be(c.Expectation)).WhenTypeIs<DateTimeOffset>());
        }
    }

    [Fact]
    public void A_One_Hundred_Kilobyte_Payload_Round_Trips()
    {
        Sample original = NewSample(new string('x', 100_000));

        (_, object message) = _serializer.Deserialize(_serializer.Serialize(MessageEnvelope.Create(original, null), s_now));

        ((Sample)message).Text.Should().HaveLength(100_000);
    }

    [Fact]
    public void Every_Serialized_Row_Gets_A_Distinct_Id_And_The_Occurrence_Time()
    {
        Sample original = NewSample("same");

        OutboxMessage[] rows = Enumerable.Range(0, 100).Select(_ => _serializer.Serialize(MessageEnvelope.Create(original, null), s_now)).ToArray();

        rows.Select(row => row.Id).Should().OnlyHaveUniqueItems();
        rows.Should().OnlyContain(row => row.OccurredAt == s_now && row.Status == OutboxMessageStatus.Pending);
    }

    [Fact]
    public void Serializing_An_Unregistered_Type_Is_An_Error_Not_A_Silent_Fallback()
    {
        Action serialize = () => _serializer.Serialize(MessageEnvelope.Create(new Unregistered("x"), null), s_now);

        serialize.Should().Throw<InvalidOperationException>().WithMessage("*not registered*");
    }

    [Fact]
    public void Contract_Versions_Resolve_By_Name_And_Version_Only()
    {
        OutboxMessage v1 = Row("samples.sample", 1, "{\"text\":\"a\"}");
        OutboxMessage v2 = Row("samples.sample", 2, "{\"text\":\"a\"}");
        OutboxMessage wrongVersion = Row("samples.sample", 3, "{\"text\":\"a\"}");
        OutboxMessage wrongCase = Row("Samples.Sample", 1, "{\"text\":\"a\"}");

        _serializer.Deserialize(v1).MessageType.Should().Be(typeof(Sample));
        _serializer.Deserialize(v2).MessageType.Should().Be(typeof(SampleV2));
        new Action(() => _serializer.Deserialize(wrongVersion)).Should().Throw<OutboxUnknownContractException>();
        new Action(() => _serializer.Deserialize(wrongCase)).Should().Throw<OutboxUnknownContractException>();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    [InlineData("{\"number\":\"not-a-number\"}")]
    [InlineData("{\"number\":99999999999999999999999999}")]
    [InlineData("{\"id\":\"not-a-guid\"}")]
    [InlineData("{\"color\":\"Purple\"}")]
    [InlineData("{\"text\":\"truncated")]
    [InlineData("null")]
    public void Malformed_Payloads_Fail_As_Payload_Errors_And_Never_Crash(string payload)
    {
        OutboxMessage row = Row("samples.sample", 1, payload);

        Action deserialize = () => _serializer.Deserialize(row);

        deserialize.Should().Throw<OutboxPayloadException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_Row_With_A_Blank_Payload_Cannot_Exist(string payload)
    {
        Action create = () => Row("samples.sample", 1, payload);

        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_Payload_Cannot_Choose_The_Type_To_Load()
    {
        string hostile = "{\"$type\":\"System.Diagnostics.Process, System.Diagnostics.Process\",\"text\":\"a\",\"@type\":\"x\"}";

        (Type type, object message) = _serializer.Deserialize(Row("samples.sample", 1, hostile));

        type.Should().Be(typeof(Sample));
        message.Should().BeOfType<Sample>().Which.Text.Should().Be("a");
    }

    [Fact]
    public void Deeply_Nested_Payloads_Fail_Cleanly_Instead_Of_Overflowing_The_Stack()
    {
        string deep = new string('[', 5000) + new string(']', 5000);

        Action deserialize = () => _serializer.Deserialize(Row("samples.sample", 1, "{\"tags\":" + deep + "}"));

        deserialize.Should().Throw<OutboxPayloadException>();
    }

    private static OutboxMessage Row(string contract, int version, string payload) =>
        new("id-" + Guid.NewGuid().ToString("N"), contract, version, payload, "m", null, null, s_now);

    private static Sample NewSample(string text) =>
        new(text, 1, 1.5m, 0.5, s_now, Guid.Parse("00000000-0000-0000-0000-00000000000a"), Color.Green, [1, 2], new Dictionary<string, string> { ["k"] = "v" }, "opt");

    private static string NextText(Random random, int maxLength)
    {
        int length = random.Next(maxLength + 1);
        var chars = new char[length];
        for (int i = 0; i < length; i++)
        {
            chars[i] = random.Next(10) switch
            {
                0 => '"',
                1 => '\\',
                2 => (char)random.Next(0, 32),
                3 => (char)random.Next(0x4e00, 0x4e80),
                _ => (char)random.Next('a', 'z' + 1),
            };
        }

        return new string(chars);
    }

    private static Sample NextSample(Random random)
    {
        int itemCount = random.Next(0, 6);
        int[] items = Enumerable.Range(0, itemCount).Select(_ => random.Next(int.MinValue, int.MaxValue)).ToArray();
        var tags = new Dictionary<string, string>();
        for (int i = 0; i < random.Next(0, 4); i++)
        {
            tags["tag" + i] = NextText(random, 12);
        }

        return new Sample(
            NextText(random, 200),
            random.NextInt64(long.MinValue, long.MaxValue),
            new decimal(random.Next(), random.Next(), random.Next(0, 1000), random.Next(2) == 0, (byte)random.Next(0, 10)),
            random.NextDouble() * Math.Pow(10, random.Next(-20, 20)),
            s_now.AddSeconds(random.Next(-100_000_000, 100_000_000)),
            new Guid(random.Next(), (short)random.Next(), (short)random.Next(), (byte)random.Next(), (byte)random.Next(), (byte)random.Next(), (byte)random.Next(), (byte)random.Next(), (byte)random.Next(), (byte)random.Next(), (byte)random.Next()),
            (Color)random.Next(0, 3),
            items,
            tags,
            random.Next(3) == 0 ? null : NextText(random, 30));
    }

    public sealed record Sample(
        string Text,
        long Number,
        decimal Amount,
        double Ratio,
        DateTimeOffset At,
        Guid Id,
        Color Color,
        int[] Items,
        Dictionary<string, string> Tags,
        string? Optional);

    public sealed record SampleV2(string Text);

    private sealed record Unregistered(string Value);
}
