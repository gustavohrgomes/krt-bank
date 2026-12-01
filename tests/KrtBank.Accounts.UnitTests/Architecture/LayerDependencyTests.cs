using System.Reflection;
using NetArchTest.Rules;

namespace KrtBank.Accounts.UnitTests.Architecture;

public class LayerDependencyTests
{
    private const string Domain = "KrtBank.Accounts.Domain";
    private const string Application = "KrtBank.Accounts.Application";
    private const string Infrastructure = "KrtBank.Accounts.Infrastructure";
    private const string Api = "KrtBank.Accounts.Api";
    private const string Contracts = "KrtBank.Accounts.Contracts";

    [Fact]
    public void Domain_ThenDependsOnNoOtherProjectOrFramework()
    {
        var result = Types.InAssembly(Load(Domain))
            .ShouldNot()
            .HaveDependencyOnAny(Application, Infrastructure, Api, Contracts,
                "Wolverine", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(Describe(result));
    }

    [Fact]
    public void Application_ThenDoesNotDependOnInfrastructureOrApi()
    {
        var result = Types.InAssembly(Load(Application))
            .ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Api, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(Describe(result));
    }

    [Fact]
    public void Infrastructure_ThenDoesNotDependOnApi()
    {
        var result = Types.InAssembly(Load(Infrastructure))
            .ShouldNot()
            .HaveDependencyOn(Api)
            .GetResult();

        result.IsSuccessful.Should().BeTrue(Describe(result));
    }

    [Fact]
    public void Api_ThenDoesNotDependOnPersistence()
    {
        var result = Types.InAssembly(Load(Api))
            .ShouldNot()
            .HaveDependencyOnAny($"{Infrastructure}.Persistence", "Microsoft.EntityFrameworkCore", "Npgsql")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(Describe(result));
    }

    [Fact]
    public void Contracts_ThenDependsOnNoOtherProject()
    {
        var result = Types.InAssembly(Load(Contracts))
            .ShouldNot()
            .HaveDependencyOnAny(Domain, Application, Infrastructure, Api, "Wolverine")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(Describe(result));
    }

    private static Assembly Load(string name) => Assembly.Load(name);

    private static string Describe(NetArchTest.Rules.TestResult result) =>
        "these types break the layer rule: " + string.Join(", ", result.FailingTypeNames ?? []);
}
