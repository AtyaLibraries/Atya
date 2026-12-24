using System.Globalization;
using System.Text.Json;
using Atya.Foundation.Primitives.StronglyTypedIds;

namespace Atya.Foundation.Primitives.UnitTests.Hardening;

public sealed class StronglyTypedIdJsonTests
{
    private static readonly Guid Sample = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly JsonSerializerOptions Options = new() { Converters = { new StronglyTypedIdJsonConverterFactory() } };

    private static readonly JsonSerializerOptions StructOptions = new()
    {
        Converters =
        {
            new StronglyTypedIdJsonConverter<ProductId, int>(id => id.Value, value => new ProductId(value)),
        },
    };

    [Fact]
    public void WithoutTheConverter_TheIdIsAnObject_AsBefore()
    {
        JsonSerializer.Serialize(new OrderId(Sample)).Should().Contain("\"Value\"");
    }

    [Fact]
    public void Guid_Id_RoundTripsAsABareString()
    {
        var id = new OrderId(Sample);

        var json = JsonSerializer.Serialize(id, Options);
        var back = JsonSerializer.Deserialize<OrderId>(json, Options);

        json.Should().Be("\"11111111-1111-1111-1111-111111111111\"");
        back.Should().Be(id);
    }

    [Fact]
    public void String_And_Int_Ids_RoundTrip_AndWorkInsideAnObject()
    {
        var holder = new Holder(new CustomerCode("c-1"), new NumberId(42));

        var json = JsonSerializer.Serialize(holder, Options);
        var back = JsonSerializer.Deserialize<Holder>(json, Options);

        json.Should().Be("""{"Customer":"c-1","Number":42}""");
        back.Should().Be(holder);
    }

    [Fact]
    public void Dictionary_KeysAreNotAffected_ButValuesAre()
    {
        var map = new Dictionary<string, OrderId> { ["a"] = new OrderId(Sample) };

        var json = JsonSerializer.Serialize(map, Options);

        json.Should().Be("""{"a":"11111111-1111-1111-1111-111111111111"}""");
    }

    [Fact]
    public void InvalidValues_AreRejectedAsJsonExceptions_AndNullStaysNull()
    {
        var emptyGuid = () => JsonSerializer.Deserialize<OrderId>("\"00000000-0000-0000-0000-000000000000\"", Options);
        var wrongType = () => JsonSerializer.Deserialize<OrderId>("123", Options);

        JsonSerializer.Deserialize<NumberId>("null", Options).Should().BeNull("a null token is a null reference, as for any reference type");
        emptyGuid.Should().Throw<JsonException>().WithMessage("*not a valid OrderId*");
        wrongType.Should().Throw<JsonException>();
    }

    [Fact]
    public void ReadOnlyRecordStruct_UsesTheExplicitConverter()
    {
        var json = JsonSerializer.Serialize(new ProductId(7), StructOptions);
        var back = JsonSerializer.Deserialize<ProductId>(json, StructOptions);

        json.Should().Be("7");
        back.Should().Be(new ProductId(7));
    }

    [Fact]
    public void TheStructRecipe_SupportsTryParseRouteBindingAndAValueConverterPair()
    {
        // The compile-tested recipes from the README: IParsable for route and query binding, and the delegate pair an EF Core
        // ValueConverter takes (model-to-provider and provider-to-model).
        ProductId.TryParse("12", CultureInfo.InvariantCulture, out var parsed).Should().BeTrue();
        ProductId.TryParse("x", CultureInfo.InvariantCulture, out _).Should().BeFalse();
        ProductId.TryParse(null, CultureInfo.InvariantCulture, out _).Should().BeFalse();
        Func<ProductId, int> toProvider = id => id.Value;
        Func<int, ProductId> toModel = value => new ProductId(value);

        toModel(toProvider(parsed)).Should().Be(parsed);
        ProductId.Parse("5", CultureInfo.InvariantCulture).Value.Should().Be(5);
    }

    [Fact]
    public void Factory_OnlyHandlesIdsWithAValueConstructor()
    {
        var factory = new StronglyTypedIdJsonConverterFactory();

        factory.CanConvert(typeof(OrderId)).Should().BeTrue();
        factory.CanConvert(typeof(string)).Should().BeFalse();
        factory.CanConvert(typeof(NoValueConstructorId)).Should().BeFalse();
        factory.CreateConverter(typeof(string), Options).Should().BeNull();
    }

    [Fact]
    public void ConverterConstructor_RejectsNullDelegates()
    {
        var getter = () => new StronglyTypedIdJsonConverter<ProductId, int>(null!, value => new ProductId(value));
        var creator = () => new StronglyTypedIdJsonConverter<ProductId, int>(id => id.Value, null!);

        getter.Should().Throw<ArgumentNullException>();
        creator.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ConstructorFailures_ThatAreNotArgumentExceptions_Propagate()
    {
        var act = () => JsonSerializer.Deserialize<ExplodingId>("1", Options);

        act.Should().Throw<InvalidOperationException>();
    }

    private sealed record OrderId : StronglyTypedId<Guid>
    {
        public OrderId(Guid value)
            : base(Atya.Foundation.Guards.Guard.AgainstEmpty(value))
        {
        }
    }

    private sealed record CustomerCode(string Value) : StronglyTypedId<string>(Value);

    private sealed record NumberId(int Value) : StronglyTypedId<int>(Value);

    private sealed record Holder(CustomerCode Customer, NumberId Number);

    private sealed record NoValueConstructorId : StronglyTypedId<int>
    {
        public NoValueConstructorId()
            : base(1)
        {
        }
    }

    private sealed record ExplodingId : StronglyTypedId<int>
    {
        public ExplodingId(int value)
            : base(value > 0 ? throw new InvalidOperationException("boom") : value)
        {
        }
    }

    private readonly record struct ProductId(int Value) : IParsable<ProductId>
    {
        public static ProductId Parse(string s, IFormatProvider? provider) => new(int.Parse(s, provider));

        public static bool TryParse(string? s, IFormatProvider? provider, out ProductId result)
        {
            if (int.TryParse(s, NumberStyles.Integer, provider, out var value))
            {
                result = new ProductId(value);
                return true;
            }

            result = default;
            return false;
        }
    }
}
