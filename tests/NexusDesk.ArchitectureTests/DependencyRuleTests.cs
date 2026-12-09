using System.Reflection;
using NexusDesk.Audit.Infrastructure;
using NexusDesk.Billing.Core.Domain;
using NexusDesk.Billing.Infrastructure;
using NexusDesk.Catalog.Core.Domain;
using NexusDesk.Catalog.Infrastructure;
using NexusDesk.Crm.Core.Domain;
using NexusDesk.Crm.Infrastructure;
using NexusDesk.Identity.Core.Domain;
using NexusDesk.Identity.Infrastructure;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.ArchitectureTests;

/// <summary>
/// Clean Architecture dependency rules, checked on compiled assemblies.
/// When modules are added, extend <see cref="CoreAssemblies"/> with each module's Core assembly.
/// </summary>
public class DependencyRuleTests
{
    /// <summary>Assembly name prefixes that business logic must never depend on.</summary>
    private static readonly string[] InfrastructurePrefixes =
    [
        "Microsoft.AspNetCore",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.Extensions.Identity",
        "Npgsql",
        "NexusDesk.Api",
        "NexusDesk.Http",
        "NexusDesk.Persistence",
    ];

    public static TheoryData<string> CoreAssemblies =>
    [
        typeof(Entity<>).Assembly.GetName().Name!,
        typeof(Tenant).Assembly.GetName().Name!,
        typeof(Customer).Assembly.GetName().Name!,
        typeof(Product).Assembly.GetName().Name!,
        typeof(Invoice).Assembly.GetName().Name!,
        // Contracts are what other modules' Core projects depend on, so they must stay infrastructure-free too.
        typeof(Identity.Contracts.ICompanyDirectory).Assembly.GetName().Name!,
        typeof(Crm.Contracts.ICustomerDirectory).Assembly.GetName().Name!,
        typeof(Catalog.Contracts.IProductCatalog).Assembly.GetName().Name!,
    ];

    /// <summary>Every module assembly. Add each new module's Core and Infrastructure here.</summary>
    public static TheoryData<string> ModuleAssemblies =>
    [
        typeof(Tenant).Assembly.GetName().Name!,
        typeof(IdentityModule).Assembly.GetName().Name!,
        typeof(Customer).Assembly.GetName().Name!,
        typeof(CrmModule).Assembly.GetName().Name!,
        typeof(Product).Assembly.GetName().Name!,
        typeof(CatalogModule).Assembly.GetName().Name!,
        typeof(Invoice).Assembly.GetName().Name!,
        typeof(BillingModule).Assembly.GetName().Name!,
        typeof(Identity.Contracts.ICompanyDirectory).Assembly.GetName().Name!,
        typeof(Crm.Contracts.ICustomerDirectory).Assembly.GetName().Name!,
        typeof(Catalog.Contracts.IProductCatalog).Assembly.GetName().Name!,
        typeof(AuditModule).Assembly.GetName().Name!,
    ];

    [Theory]
    [MemberData(nameof(CoreAssemblies))]
    public void CoreAssemblies_DoNotReferenceInfrastructure(string assemblyName)
    {
        var assembly = Assembly.Load(assemblyName);

        var violations = assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => InfrastructurePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))
                || name.EndsWith(".Infrastructure", StringComparison.Ordinal))
            .ToList();

        Assert.True(violations.Count == 0, $"{assemblyName} must not reference: {string.Join(", ", violations)}");
    }

    /// <summary>Billing really is decoupled: it sees the other modules only through their Contracts.</summary>
    [Fact]
    public void Billing_UsesTheOtherModulesContracts()
    {
        var references = typeof(Invoice).Assembly.GetReferencedAssemblies().Select(r => r.Name).ToList();

        Assert.Contains("NexusDesk.Crm.Contracts", references);
        Assert.Contains("NexusDesk.Catalog.Contracts", references);
        Assert.Contains("NexusDesk.Identity.Contracts", references);
    }

    [Fact]
    public void SharedKernel_DoesNotReferenceAnyOtherNexusDeskAssembly()
    {
        var violations = typeof(Entity<>).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => name.StartsWith("NexusDesk.", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(violations);
    }

    /// <summary>Modules stay independent: one module may use another only through its "Contracts" assembly.</summary>
    [Theory]
    [MemberData(nameof(ModuleAssemblies))]
    public void Modules_ReferenceOtherModulesOnlyThroughContracts(string assemblyName)
    {
        var module = ModuleOf(assemblyName);

        var violations = Assembly.Load(assemblyName).GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => ModuleOf(name) is { } other && other != module && !name.EndsWith(".Contracts", StringComparison.Ordinal))
            .ToList();

        Assert.True(violations.Count == 0, $"{assemblyName} must not reference: {string.Join(", ", violations)}");
    }

    /// <summary>
    /// Every module's DbContext writes the audit log and sets the tenant for row-level security: a DbContext that skips
    /// the shared interceptors would write unaudited changes and see no rows at all (fail closed, but confusing).
    /// </summary>
    [Fact]
    public void EveryModuleInfrastructure_UsesTheSharedPersistence()
    {
        var modules = ModuleAssemblies.Select(row => row.Data).Where(name => name.EndsWith(".Infrastructure", StringComparison.Ordinal));

        var missing = modules
            .Where(name => Assembly.Load(name).GetReferencedAssemblies().All(r => r.Name != "NexusDesk.Persistence"))
            .ToList();

        Assert.Empty(missing);
    }

    /// <summary>"NexusDesk.Crm.Core" → "Crm"; null for shared assemblies (SharedKernel, Http, Persistence, Api) and third-party ones.</summary>
    private static string? ModuleOf(string assemblyName)
    {
        var parts = assemblyName.Split('.');
        return parts.Length == 3 && parts[0] == "NexusDesk" && parts[2] is "Core" or "Infrastructure" or "Contracts"
            ? parts[1]
            : null;
    }
}
