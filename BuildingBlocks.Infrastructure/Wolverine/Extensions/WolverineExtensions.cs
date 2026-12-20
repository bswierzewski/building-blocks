using System.Globalization;
using BuildingBlocks.Core.Interfaces;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.FluentValidation;
using Wolverine.Http;
using Wolverine.Postgresql;

namespace BuildingBlocks.Infrastructure.Wolverine.Extensions;

/// <summary>
/// Provides Wolverine bootstrap extension methods for modular ASP.NET Core applications.
/// </summary>
public static class WolverineExtensions
{
    /// <summary>
    /// Allows Wolverine to resolve <typeparamref name="TService"/> from the scoped service provider.
    /// Use this only for registrations intentionally backed by an opaque factory, such as typed HTTP clients.
    /// </summary>
    public static IServiceCollection AllowWolverineServiceLocationFor<TService>(this IServiceCollection services)
        where TService : class
    {
        ArgumentNullException.ThrowIfNull(services);

        // Modules register their services before Wolverine is configured, so each adds its setting to the options here.
        return services.ConfigureWolverine(opts => opts.CodeGeneration.AlwaysUseServiceLocationFor(typeof(TService)));
    }

    /// <summary>
    /// Registers Wolverine in metadata-only mode for scenarios such as build-time OpenAPI generation,
    /// where HTTP endpoints must be discovered without activating database-backed messaging infrastructure.
    /// </summary>
    public static void AddWolverine(
        this WebApplicationBuilder builder,
        IModule[] modules,
        Action<WolverineOptions>? configure = null)
    {
        builder.AddWolverine(modules, dataSource: null, configure);
    }

    /// <summary>
    /// Registers shared Wolverine infrastructure for the provided modules.
    /// </summary>
    public static void AddWolverine(
        this WebApplicationBuilder builder,
        IModule[] modules,
        NpgsqlDataSource? dataSource,
        Action<WolverineOptions>? configure = null)
    {
        // Register attribute-driven Wolverine HTTP endpoints.
        builder.Services.AddWolverineHttp();

        // Validation messages are shown to users as they are, so use FluentValidation's built-in Polish translations.
        ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("pl");

        builder.Host.UseWolverine(opts =>
        {
            // Enable FluentValidation integration so message and HTTP handler validation
            // failures are automatically converted to structured problem details responses.
            opts.UseFluentValidation();

            // Metadata-only modes such as build-time OpenAPI generation don't provision a database connection.
            // In those modes we still want Wolverine to discover HTTP endpoints, but we must skip the durable
            // outbox and EF transaction wiring because both require a live PostgreSQL-backed data source.
            if (dataSource is not null)
            {
                // Use the durable outbox pattern with PostgreSQL to ensure messages are not lost in the event of a failure
                opts.PersistMessagesWithPostgresql(dataSource, "wolverine");

                // Enlist Wolverine in EF Core transactions so that message dispatch and database
                // writes participate in the same unit of work and commit atomically.
                opts.UseEntityFrameworkCoreTransactions();

                // Automatically wrap every handler that opens a DbContext in the transactional
                // outbox policy without requiring per-handler opt-in attributes.
                opts.Policies.AutoApplyTransactions();
            }

            // Scan each module assembly so Wolverine discovers its HTTP endpoints,
            // message handlers, and any module-specific middleware or policies.
            foreach (var module in modules)
                opts.Discovery.IncludeAssembly(module.GetType().Assembly);

            // Allow the caller to extend or override Wolverine options without modifying
            // this shared helper — useful for application-specific transports or policies.
            configure?.Invoke(opts);
        });

    }
}
