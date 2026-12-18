using NUnit.Framework;
using PhilippineWallet.Domain.Financial;

namespace PhilippineWallet.UnitTests;

[Category("Unit")]
[TestFixture]
public sealed class MoneyParsingTests
{
    [Test]
    public void TryParse_ValidPesosAndCentavos_ConvertsAndRoundTrips()
    {
        // Arrange
        const string input = "1250.75";

        // Act
        var parsed = Money.TryParse(input, out var money);

        // Assert
        Assert.That(parsed, Is.True);
        Assert.That(money.Centavos, Is.EqualTo(125075L));
        Assert.That(money.ToString(), Is.EqualTo("1250.75"));
    }

    [Test]
    public void TryParse_WholePesos_UsesTwoDecimalPlacesWhenFormatted()
    {
        // Arrange
        const string input = "42";

        // Act
        var parsed = Money.TryParse(input, out var money);

        // Assert
        Assert.That(parsed, Is.True);
        Assert.That(money.Centavos, Is.EqualTo(4200L));
        Assert.That(money.ToString(), Is.EqualTo("42.00"));
    }

    [Test]
    public void TryParse_OneFractionalDigit_PadsCentavos()
    {
        // Arrange
        const string input = "10.5";

        // Act
        var parsed = Money.TryParse(input, out var money);

        // Assert
        Assert.That(parsed, Is.True);
        Assert.That(money.Centavos, Is.EqualTo(1050L));
        Assert.That(money.ToString(), Is.EqualTo("10.50"));
    }

    [Test]
    public void TryParse_OneCentavo_PreservesSmallestPositiveAmount()
    {
        // Arrange
        const string input = "0.01";

        // Act
        var parsed = Money.TryParse(input, out var money);

        // Assert
        Assert.That(parsed, Is.True);
        Assert.That(money.Centavos, Is.EqualTo(1L));
        Assert.That(money.ToString(), Is.EqualTo("0.01"));
    }

    [TestCase("")]
    [TestCase("   ")]
    public void TryParse_EmptyOrWhitespaceInput_ReturnsFalse(string input)
    {
        // Arrange
        var amount = input;

        // Act
        var parsed = Money.TryParse(amount, out _);

        // Assert
        Assert.That(parsed, Is.False);
    }

    [Test]
    public void TryParse_NullInput_ReturnsFalse()
    {
        // Arrange
        string? input = null;

        // Act
        var parsed = Money.TryParse(input, out _);

        // Assert
        Assert.That(parsed, Is.False);
    }

    [TestCase("-1.00")]
    [TestCase("0")]
    [TestCase("0.00")]
    [TestCase("10.001")]
    [TestCase("+10.00")]
    [TestCase("10.+1")]
    [TestCase("10. 1")]
    [TestCase("1 0.00")]
    [TestCase("10.")]
    [TestCase(".50")]
    [TestCase("not-a-number")]
    [TestCase("92233720368547758.08")]
    public void TryParse_InvalidOrUnsupportedAmount_ReturnsFalse(string input)
    {
        // Arrange
        var amount = input;

        // Act
        var parsed = Money.TryParse(amount, out _);

        // Assert
        Assert.That(parsed, Is.False);
    }

    [Test]
    public void FromCentavos_NegativeValue_ThrowsOutOfRangeException()
    {
        // Arrange
        const long negativeCentavos = -1;

        // Act
        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            () => Money.FromCentavos(negativeCentavos));

        // Assert
        Assert.That(exception?.ParamName, Is.EqualTo("centavos"));
    }
}
