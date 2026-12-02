using KrtBank.Accounts.IntegrationTests.Infrastructure;

// One API + one set of containers for the whole test run.
// Tests receive it by taking KrtBankApiFactory in their constructor.
[assembly: AssemblyFixture(typeof(KrtBankApiFactory))]
