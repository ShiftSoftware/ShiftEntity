using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShiftSoftware.ShiftEntity.Core;
using ShiftSoftware.ShiftEntity.EFCore;
using Xunit;

namespace ShiftSoftware.ShiftEntity.Tests.Repository;

/// <summary>A model contributor gets the context its model is for, so it can serve one context of a host with several.</summary>
public sealed class ModelContributorTests
{
    public sealed class Badge : ShiftEntity<Badge>
    {
        public string Label { get; set; } = "";
    }

    public sealed class FirstDb(DbContextOptions<FirstDb> options) : ShiftDbContext(options);

    public sealed class SecondDb(DbContextOptions<SecondDb> options) : ShiftDbContext(options);

    /// <summary>Contributes to one context only, and knows its database.</summary>
    public sealed class FirstOnly : IModelBuildingContributor
    {
        public static string? Provider { get; private set; }

        public void Configure(ModelBuilder modelBuilder) => throw new InvalidOperationException("The framework calls the overload with the context.");

        public void Configure(ModelBuilder modelBuilder, ShiftDbContext context)
        {
            if (context is not FirstDb)
                return;

            Provider = context.Database.ProviderName;

            modelBuilder.Entity<Badge>();
        }
    }

    /// <summary>Written before the context was passed: it contributes to every context, as it did.</summary>
    public sealed class Everywhere : IModelBuildingContributor
    {
        public void Configure(ModelBuilder modelBuilder) => modelBuilder.Entity<Badge>().ToTable("Badges");
    }

    [Fact]
    public async Task A_contributor_chooses_the_context_it_contributes_to()
    {
        await using var provider = Host<FirstOnly>();
        await using var scope = provider.CreateAsyncScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<FirstDb>().Model.FindEntityType(typeof(Badge)));
        Assert.Null(scope.ServiceProvider.GetRequiredService<SecondDb>().Model.FindEntityType(typeof(Badge)));
        Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", FirstOnly.Provider);
    }

    [Fact]
    public async Task A_contributor_without_the_overload_still_contributes_to_every_context()
    {
        await using var provider = Host<Everywhere>();
        await using var scope = provider.CreateAsyncScope();

        Assert.Equal("Badges", scope.ServiceProvider.GetRequiredService<FirstDb>().Model.FindEntityType(typeof(Badge))!.GetTableName());
        Assert.Equal("Badges", scope.ServiceProvider.GetRequiredService<SecondDb>().Model.FindEntityType(typeof(Badge))!.GetTableName());
    }

    // EF keeps one model per context type for options that are alike, so each host gets services of its own.
    private static ServiceProvider Host<TContributor>() where TContributor : class, IModelBuildingContributor
    {
        var services = new ServiceCollection();

        services.AddDbContext<FirstDb>(o => o.UseSqlite("Data Source=:memory:").EnableServiceProviderCaching(false));
        services.AddDbContext<SecondDb>(o => o.UseSqlite("Data Source=:memory:").EnableServiceProviderCaching(false));
        services.AddSingleton<IModelBuildingContributor, TContributor>();

        return services.BuildServiceProvider();
    }
}
