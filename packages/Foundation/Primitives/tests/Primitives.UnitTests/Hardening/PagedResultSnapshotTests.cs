using Atya.Foundation.Primitives.Paging;

namespace Atya.Foundation.Primitives.UnitTests.Hardening;

public sealed class PagedResultSnapshotTests
{
    private static readonly string[] AB = ["a", "b"];
    private static readonly string[] AC = ["a", "c"];
    private static readonly int[] OneTwo = [1, 2];
    private static readonly int[] OneTwoThree = [1, 2, 3];
    private static readonly int[] One = [1];

    [Fact]
    public void Items_AreASnapshot_LaterChangesToTheSourceAreNotVisible()
    {
        var source = new List<int> { 1, 2, 3 };
        var page = new PagedResult<int>(source, 1, 10, 3);

        source.Add(4);
        source[0] = 99;

        page.Items.Should().Equal(1, 2, 3);
    }

    [Fact]
    public void Items_CannotBeCastBackToAMutableCollection()
    {
        var page = new PagedResult<int>(new List<int> { 1 }, 1, 10, 1);

        (page.Items is IList<int> list && !list.IsReadOnly).Should().BeFalse();
        (page.Items is List<int>).Should().BeFalse();
    }

    [Fact]
    public void Equality_ComparesTheItemsBySequence_AndTheHashCodeIsStable()
    {
        var first = new PagedResult<string>(new List<string> { "a", "b" }, 1, 10, 2);
        var second = new PagedResult<string>(AB, 1, 10, 2);
        var different = new PagedResult<string>(AC, 1, 10, 2);

        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
        first.Should().NotBe(different);
        first.Equals((PagedResult<string>?)null).Should().BeFalse();
        object.Equals(first, (object)second).Should().BeTrue();
    }

    [Fact]
    public void Equality_ConsidersEveryMetadataField()
    {
        var items = One;
        var baseline = new PagedResult<int>(items, 1, 10, 5);

        baseline.Should().NotBe(new PagedResult<int>(items, 2, 10, 5));
        baseline.Should().NotBe(new PagedResult<int>(items, 1, 20, 5));
        baseline.Should().NotBe(new PagedResult<int>(items, 1, 10, 6));
    }

    [Fact]
    public void ValidWithExpression_KeepsTheOtherValues_AndTheHashChangesWithTheItems()
    {
        var page = new PagedResult<int>(OneTwo, 1, 10, 2);

#pragma warning disable CS0618
        var changed = page with { PageNumber = 3 };
#pragma warning restore CS0618

        changed.PageNumber.Should().Be(3);
        changed.Items.Should().Equal(1, 2);
        page.GetHashCode().Should().NotBe(new PagedResult<int>(OneTwoThree, 1, 10, 3).GetHashCode());
    }
}
