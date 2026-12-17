using Microsoft.EntityFrameworkCore;

namespace ShiftSoftware.ShiftEntity.EFCore;

/// <summary>
/// Implement this interface to contribute entity configurations to <see cref="ShiftDbContext.OnModelCreating"/>.
/// Register implementations in DI and they will be automatically invoked during model building.
/// </summary>
public interface IModelBuildingContributor
{
    void Configure(ModelBuilder modelBuilder);

    /// <summary>
    /// <see cref="Configure(ModelBuilder)"/> with the context whose model is being built: the method the framework calls.
    /// A module that belongs to one context of a host with several, or whose model depends on the database, implements
    /// this one and checks the context's type or its provider; by default it calls the other.
    /// </summary>
    /// <param name="modelBuilder">The model being built.</param>
    /// <param name="context">The context it is built for. Read its type and its provider only: it cannot query yet.</param>
    void Configure(ModelBuilder modelBuilder, ShiftDbContext context) => Configure(modelBuilder);

    /// <summary>
    /// The save handlers that belong to the entity types this module contributes. They run in every host whose
    /// context the module contributes to, with nothing for the host to register. Called once per context type and
    /// host, like <see cref="Configure(ModelBuilder)"/>.
    /// </summary>
    /// <remarks>
    /// Among handlers with the same order, a context's own run first, then the modules', then the host's. A handler
    /// declared here is created as one the context declares: from the services of the saving context, or with
    /// <c>new</c> when its only constructor takes nothing, which it then needs no services for.
    /// </remarks>
    void ConfigureSaveHandlers(SaveHandlerSet handlers) { }
}
