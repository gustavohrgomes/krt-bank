using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.UnitTests.Domain;

public class HolderNameTests
{
    [Theory]
    [InlineData("Maria da Silva", "Maria da Silva")]
    [InlineData("  João   D'Ávila-Souza  ", "João D'Ávila-Souza")]
    [InlineData("Jo", "Jo")]
    public void Create_GivenValidName_ThenTrimsAndCollapsesSpaces(string input, string expected)
    {
        HolderName.Create(input).Value.Should().Be(expected);
    }

    [Theory]
    [InlineData("Jose\u0301 da Silva", "Jos\u00E9 da Silva")]   // NFD (macOS) becomes NFC
    [InlineData("Maria D\u2019\u00C1vila", "Maria D'\u00C1vila")] // ’ typed by phone keyboards
    [InlineData("Maria D\u2018Avila", "Maria D'Avila")]           // ‘
    [InlineData("Maria D\u02BCAvila", "Maria D'Avila")]           // ʼ modifier letter apostrophe
    [InlineData("Maria D\u00B4Avila", "Maria D'Avila")]           // ´ acute accent used as apostrophe
    [InlineData("Ana Souza\u2010Lima", "Ana Souza-Lima")]         // Unicode hyphen
    public void Create_GivenTypographicVariants_ThenNormalizesToCanonicalForm(string input, string expected)
    {
        HolderName.Create(input).Value.Should().Be(expected);
    }

    [Fact]
    public void Create_GivenSameNameInNfcAndNfd_ThenValuesAreEqual()
    {
        HolderName.Create("Jos\u00E9").Should().Be(HolderName.Create("Jose\u0301"));
    }

    [Fact]
    public void Create_GivenNameWithMaxLength_ThenAccepts()
    {
        var name = new string('a', HolderName.MaxLength);

        HolderName.Create(name).Value.Should().HaveLength(150);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("J")]              // too short
    [InlineData("Maria 2")]        // digit
    [InlineData("Maria@Silva")]    // symbol
    [InlineData("'-.")]            // no letter
    public void Create_GivenInvalidName_ThenThrowsDomainExceptionWithInvalidHolderNameCode(string? input)
    {
        var act = () => HolderName.Create(input);

        act.Should().Throw<DomainException>().Which.Code.Should().Be("account.invalid_holder_name");
    }

    [Fact]
    public void Create_GivenNameLongerThanMaxLength_ThenThrowsDomainException()
    {
        var act = () => HolderName.Create(new string('a', 151));

        act.Should().Throw<DomainException>().Which.Code.Should().Be("account.invalid_holder_name");
    }
}
