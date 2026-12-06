using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrickMind.ApiService.Shared;

public static class FeatureRegistration
{
    private const string HandlerTypeName = "Handler";

    /// <summary>
    /// Registra endpoint, handler e validator di tutte le slice presenti nell'assembly.
    /// </summary>
    public static IServiceCollection AddFeatures(this IServiceCollection services, Assembly assembly)
    {
        var types = assembly.DefinedTypes
            .Where(t => t is { IsClass: true, IsAbstract: false })
            .ToArray();

        var endpoints = types
            .Where(t => t.IsAssignableTo(typeof(IEndpoint)))
            .Select(t => ServiceDescriptor.Transient(typeof(IEndpoint), t));
        services.TryAddEnumerable(endpoints);

        foreach (var handler in types.Where(t => t.Name == HandlerTypeName && t.IsNested))
        {
            services.TryAddScoped(handler);
        }

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        return services;
    }

    /// <summary>
    /// Mappa tutti gli endpoint registrati sotto il gruppo indicato.
    /// </summary>
    public static IEndpointRouteBuilder MapFeatureEndpoints(this IEndpointRouteBuilder app, string prefix = "/api")
    {
        var group = app.MapGroup(prefix);

        foreach (var endpoint in app.ServiceProvider.GetRequiredService<IEnumerable<IEndpoint>>())
        {
            endpoint.MapEndpoint(group);
        }

        return app;
    }
}
