using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace EntityFrameworkCore.Triggered;

/// <summary>What a trigger receives. The library's has more members; the tests need only the type.</summary>
public interface ITriggerContext<out TEntity> where TEntity : class
{
    TEntity Entity { get; }
}

/// <summary>The library's before-save trigger.</summary>
public interface IBeforeSaveTrigger<in TEntity> where TEntity : class
{
    Task BeforeSave(ITriggerContext<TEntity> context, CancellationToken cancellationToken);
}

/// <summary>The library's after-save trigger.</summary>
public interface IAfterSaveTrigger<in TEntity> where TEntity : class
{
    Task AfterSave(ITriggerContext<TEntity> context, CancellationToken cancellationToken);
}

/// <summary>
/// The library's <c>UseTriggers</c>: it adds an options extension from the library's assembly to the context's
/// options. That extension is what the check looks for. This one registers nothing and changes nothing.
/// </summary>
public static class TriggersContextOptionsBuilderExtensions
{
    public static DbContextOptionsBuilder UseTriggers(this DbContextOptionsBuilder optionsBuilder)
    {
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(
            optionsBuilder.Options.FindExtension<TriggersOptionExtension>() ?? new TriggersOptionExtension());
        return optionsBuilder;
    }

    public static DbContextOptionsBuilder<TContext> UseTriggers<TContext>(this DbContextOptionsBuilder<TContext> optionsBuilder)
        where TContext : DbContext
    {
        UseTriggers((DbContextOptionsBuilder)optionsBuilder);
        return optionsBuilder;
    }
}

/// <summary>The options extension that <see cref="TriggersContextOptionsBuilderExtensions.UseTriggers"/> adds.</summary>
public sealed class TriggersOptionExtension : IDbContextOptionsExtension
{
    public TriggersOptionExtension() => Info = new ExtensionInfo(this);

    public DbContextOptionsExtensionInfo Info { get; }

    public void ApplyServices(IServiceCollection services) { }

    public void Validate(IDbContextOptions options) { }

    private sealed class ExtensionInfo(IDbContextOptionsExtension extension) : DbContextOptionsExtensionInfo(extension)
    {
        public override bool IsDatabaseProvider => false;
        public override string LogFragment => "";
        public override int GetServiceProviderHashCode() => 0;
        public override bool ShouldUseSameServiceProvider(DbContextOptionsExtensionInfo other) => other is ExtensionInfo;
        public override void PopulateDebugInfo(IDictionary<string, string> debugInfo) { }
    }
}
