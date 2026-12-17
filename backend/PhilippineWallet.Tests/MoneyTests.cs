using PhilippineWallet.Domain.Financial;
using Xunit;

namespace PhilippineWallet.Tests;

public sealed class MoneyTests
{
    [Fact]
    public void ParsesPesosAndCentavos()
    {
        Assert.True(Money.TryParse("1250.75", out var money));
        Assert.Equal(125075, money.Centavos);
        Assert.Equal("1250.75", money.ToString());
    }

    [Fact]
    public void RejectsNegativeAmounts()
    {
        Assert.False(Money.TryParse("-1.00", out _));
    }

    [Fact]
    public void RejectsMoreThanTwoDecimalPlaces()
    {
        Assert.False(Money.TryParse("10.001", out _));
    }

    [Theory]
    [InlineData("+10.00")]
    [InlineData("10.+1")]
    [InlineData("10. 1")]
    [InlineData("1 0.00")]
    public void RejectsSignsAndWhitespaceInsideAmount(string value)
    {
        Assert.False(Money.TryParse(value, out _));
    }
}
