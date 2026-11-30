using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.UnitTests.Domain;

public class CpfTests
{
    [Theory]
    [InlineData("52998224725", "52998224725")]
    [InlineData("529.982.247-25", "52998224725")]
    [InlineData(" 111.444.777-35 ", "11144477735")]
    public void Create_GivenValidCpfWithOrWithoutMask_ThenNormalizesToDigits(string input, string expected)
    {
        var cpf = Cpf.Create(input);

        cpf.Value.Should().Be(expected);
    }

    [Theory]
    [InlineData("52998224724")]      // wrong second check digit
    [InlineData("52998224715")]      // wrong first check digit
    [InlineData("11111111111")]      // all digits equal
    [InlineData("000.000.000-00")]   // all digits equal, masked
    [InlineData("5299822472")]       // too short
    [InlineData("529982247250")]     // too long
    [InlineData("529.982.247-2X")]   // non-digit
    [InlineData("")]
    [InlineData("   ")]
    public void Create_GivenInvalidCpf_ThenThrowsDomainExceptionWithInvalidCpfCode(string input)
    {
        var act = () => Cpf.Create(input);

        act.Should().Throw<DomainException>().Which.Code.Should().Be("account.invalid_cpf");
    }

    [Fact]
    public void Create_GivenSameCpfWithAndWithoutMask_ThenValuesAreEqual()
    {
        Cpf.Create("529.982.247-25").Should().Be(Cpf.Create("52998224725"));
    }
}
