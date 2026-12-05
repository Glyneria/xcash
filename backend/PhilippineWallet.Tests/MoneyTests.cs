using PhilippineWallet.Domain.Financial;

namespace PhilippineWallet.Tests;

[TestClass]
public sealed class MoneyTests
{
    [TestMethod]
    public void ParsesPesosAndCentavos()
    {
        Assert.IsTrue(Money.TryParse("1250.75", out var money));
        Assert.AreEqual(125075, money.Centavos);
        Assert.AreEqual("1250.75", money.ToString());
    }

    [TestMethod]
    public void RejectsNegativeAmounts()
    {
        Assert.IsFalse(Money.TryParse("-1.00", out _));
    }

    [TestMethod]
    public void RejectsMoreThanTwoDecimalPlaces()
    {
        Assert.IsFalse(Money.TryParse("10.001", out _));
    }
}
