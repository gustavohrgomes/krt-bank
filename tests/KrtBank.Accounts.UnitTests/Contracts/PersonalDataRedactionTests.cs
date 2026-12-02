using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Contracts;

namespace KrtBank.Accounts.UnitTests.Contracts;

public class PersonalDataRedactionTests
{
    private const string Cpf = "52998224725";
    private const string HolderName = "Maria da Silva";

    [Theory]
    [InlineData("52998224725", "***.***.***-25")]
    [InlineData(" 529.982.247-25 ", "***.***.***-25")]
    [InlineData("7", "***")]
    [InlineData("abc", "***")]
    [InlineData("", "***")]
    [InlineData(null, "")]
    public void RedactCpf_GivenAnyInput_ThenKeepsOnlyTheCheckDigits(string? input, string expected)
    {
        PersonalDataRedaction.RedactCpf(input).Should().Be(expected);
    }

    public static TheoryData<object> RecordsCarryingPersonalData()
    {
        var now = DateTimeOffset.UnixEpoch;
        var id = Guid.CreateVersion7();
        return
        [
            new OpenAccount(HolderName, "529.982.247-25"),
            new ListAccounts(1, 20, Cpf: Cpf),
            new AccountOpened(id, now, 1, id, HolderName, Cpf, AccountStatus.Active, now, now),
            new AccountChanged(id, now, 2, AccountChange.HolderNameChanged, id, HolderName, Cpf, AccountStatus.Active, now, now),
            new AccountRemoved(id, now, 3, now, id, HolderName, Cpf, AccountStatus.Active, now, now),
        ];
    }

    [Theory]
    [MemberData(nameof(RecordsCarryingPersonalData))]
    public void ToString_GivenRecordWithHolderData_ThenRedactsIt(object record)
    {
        // Wolverine logs a failed message with ToString(): neither the CPF nor the name may show up.
        var text = record.ToString();

        text.Should().NotContain("529").And.NotContain("982").And.NotContain("Maria");
        text.Should().Contain("Cpf = ***.***.***-25");
    }
}
