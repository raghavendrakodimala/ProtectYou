using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.RepairerNetwork;
using ProtectYou.Domain.SharedKernel;

namespace ProtectYou.Infrastructure.Persistence;

/// <summary>
/// The one EF Core context of the workbench (LLD-1 Persistence, HLD-9.1, LD-15). Each module's tables live in their
/// own PostgreSQL schema; the per-module configurations in <c>Configurations/&lt;Module&gt;/</c> are applied from this
/// assembly, so later modules add configuration files without editing this class. Registered with
/// <c>AddDbContext</c>, not pooled (LLD-H54 H54-2); the constructor takes only its options (no scoped dependency).
/// </summary>
/// <remarks>
/// Model-wide conventions: enums stored as text (HLD-9.11); <see cref="Currency"/> as its ISO code in
/// <c>char(3)</c> and <see cref="MarketCode"/> as <c>text</c> (no market check, SA-Q4); every <see langword="decimal"/>
/// (money amounts only) as <c>numeric(18,4)</c> (HLD-6.7, ADR-0011). Names are snake_case through
/// <see cref="NamingConvention"/>.
/// </remarks>
/// <param name="options">The context options.</param>
public sealed class WorkbenchDbContext(DbContextOptions<WorkbenchDbContext> options) : DbContext(options)
{
    /// <summary>Staff users (schema <c>identity</c>).</summary>
    public DbSet<User> Users => Set<User>();

    /// <summary>Policyholders (schema <c>policy</c>).</summary>
    public DbSet<Policyholder> Policyholders => Set<Policyholder>();

    /// <summary>Policies (schema <c>policy</c>).</summary>
    public DbSet<Policy> Policies => Set<Policy>();

    /// <summary>Repairers (schema <c>repairer_network</c>).</summary>
    public DbSet<Repairer> Repairers => Set<Repairer>();

    /// <summary>Vendors (schema <c>repairer_network</c>).</summary>
    public DbSet<Vendor> Vendors => Set<Vendor>();

    /// <inheritdoc />
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Properties<Enum>().HaveConversion<string>();
        configurationBuilder.Properties<Currency>().HaveConversion<CurrencyConverter>().HaveColumnType("char(3)");
        configurationBuilder.Properties<MarketCode>().HaveConversion<MarketCodeConverter>();
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(WorkbenchDbContext).Assembly);
        NamingConvention.Apply(modelBuilder);
    }

    /// <summary>Stores a <see cref="Currency"/> as its ISO code.</summary>
    private sealed class CurrencyConverter() : ValueConverter<Currency, string>(
        currency => currency.Code,
        code => new Currency(code));

    /// <summary>Stores a <see cref="MarketCode"/> as its configured value.</summary>
    private sealed class MarketCodeConverter() : ValueConverter<MarketCode, string>(
        market => market.Value,
        value => new MarketCode(value));
}
