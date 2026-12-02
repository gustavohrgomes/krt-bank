using KrtBank.Accounts.Infrastructure.Persistence;

namespace KrtBank.Accounts.UnitTests.Infrastructure;

public class AccountQueriesTests
{
    [Theory]
    [InlineData(1, 20, 0L)]
    [InlineData(3, 20, 40L)]
    [InlineData(int.MaxValue, 20, 42_949_672_920L)]
    [InlineData(107374184, 20, 2_147_483_660L)]
    [InlineData(42949674, 100, 4_294_967_300L)]
    public void Offset_GivenPageAndPageSize_ThenDoesNotOverflow(int page, int pageSize, long expected)
    {
        AccountQueries.Offset(page, pageSize).Should().Be(expected);
    }
}
