using Cellini.GUILib.Text;

namespace Cellini.GUILib.Tests.Text;

public class NaturalStringComparerTests
{
    [Fact]
    public void Compare_OrdersNumbersByValue()
    {
        string[] names = ["file10.txt", "file2.txt", "File1.txt", "file02.txt", "file", "a100b2", "a100b10", "10", "9"];

        var sorted = names.Order(NaturalStringComparer.Instance).ToArray();

        Assert.Equal(["9", "10", "a100b2", "a100b10", "file", "File1.txt", "file2.txt", "file02.txt", "file10.txt"], sorted);
    }

    [Fact]
    public void Compare_IgnoresCaseButStaysTotal()
    {
        Assert.True(NaturalStringComparer.Instance.Compare("abc", "ABD") < 0);
        Assert.NotEqual(0, NaturalStringComparer.Instance.Compare("abc", "ABC"));
        Assert.Equal(0, NaturalStringComparer.Instance.Compare("abc", "abc"));
    }

    [Fact]
    public void Compare_HandlesLongNumbersAndNull()
    {
        Assert.True(NaturalStringComparer.Instance.Compare("x99999999999999999999", "x100000000000000000000") < 0);
        Assert.True(NaturalStringComparer.Instance.Compare(null, "a") < 0);
    }
}
