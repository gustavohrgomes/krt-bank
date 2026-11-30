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
