#pragma warning disable CS0618 // The tests exercise the obsolete init accessors on purpose: they must stay validated until 2.0.
using System.Reflection;
using Atya.Foundation.Primitives.Errors;
using Atya.Foundation.Primitives.Paging;
using Atya.Foundation.Primitives.StronglyTypedIds;

namespace Atya.Foundation.Primitives.UnitTests.Hardening;

public sealed class InitHoleTests
{
    private static readonly int[] Numbers = [1, 2, 3];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Error_With_BlankCode_Throws(string? code)
    {
        var error = new Error("a.b", "Message.");

        var act = () => error with { Code = code! };

        act.Should().Throw<ArgumentException>().Where(ex => ex.ParamName == "Code");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Error_With_BlankMessage_Throws(string? message)
    {
        var error = new Error("a.b", "Message.");

        var act = () => error with { Message = message! };

        act.Should().Throw<ArgumentException>().Where(ex => ex.ParamName == "Message");
    }

    [Fact]
    public void Error_With_ValidValues_StillWorks_AndLeavesTheOriginalUntouched()
    {
        var error = new Error("a.b", "Message.");

        var changed = error with { Code = "c.d", Message = "Other." };

        changed.Code.Should().Be("c.d");
        changed.Message.Should().Be("Other.");
        error.Code.Should().Be("a.b");
        Error.None.Code.Should().BeEmpty("the sentinel is still allowed to be empty");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void PagedRequest_With_NonPositiveValues_Throws(int value)
    {
        var request = new PagedRequest(2, 10);

        var pageNumber = () => request with { PageNumber = value };
        var pageSize = () => request with { PageSize = value };

        pageNumber.Should().Throw<ArgumentOutOfRangeException>().Where(ex => ex.ParamName == "PageNumber");
        pageSize.Should().Throw<ArgumentOutOfRangeException>().Where(ex => ex.ParamName == "PageSize");
        (request with { PageNumber = 5 }).Skip.Should().Be(40);
    }

    [Fact]
    public void PagedResult_With_InvalidValues_Throws_AndNullItemsAreRejected()
    {
        var result = new PagedResult<int>(Numbers, 1, 10, 3);

        var pageNumber = () => result with { PageNumber = 0 };
        var pageSize = () => result with { PageSize = 0 };
        var totalCount = () => result with { TotalCount = -1 };
        var items = () => result with { Items = null! };

        pageNumber.Should().Throw<ArgumentOutOfRangeException>().Where(ex => ex.ParamName == "PageNumber");
        pageSize.Should().Throw<ArgumentOutOfRangeException>().Where(ex => ex.ParamName == "PageSize");
        totalCount.Should().Throw<ArgumentOutOfRangeException>().Where(ex => ex.ParamName == "TotalCount");
        items.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void StronglyTypedId_With_NullValue_Throws()
    {
        var id = new Code("abc");

        var act = () => id with { Value = null! };

        act.Should().Throw<ArgumentNullException>();
        (id with { Value = "def" }).Value.Should().Be("def");
    }

    [Fact]
    public void EveryPublicInitAccessor_IsMarkedObsolete_ForRemovalIn2Point0()
    {
        var types = new[] { typeof(Error), typeof(PagedRequest), typeof(PagedResult<int>), typeof(StronglyTypedId<string>) };

        foreach (var type in types)
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var setter = property.SetMethod;
                if (setter is null)
                {
                    continue;
                }

                setter.GetCustomAttribute<ObsoleteAttribute>().Should().NotBeNull($"{type.Name}.{property.Name} init accessor");
                setter.GetCustomAttribute<ObsoleteAttribute>()!.Message.Should().Contain("2.0");
            }
        }
    }

    private sealed record Code(string Value) : StronglyTypedId<string>(Value);
}
