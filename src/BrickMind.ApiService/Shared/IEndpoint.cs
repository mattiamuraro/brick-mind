namespace BrickMind.ApiService.Shared;

/// <summary>
/// Ogni slice espone il proprio endpoint Minimal API implementando questa interfaccia.
/// Gli endpoint vengono registrati automaticamente tramite assembly scanning.
/// </summary>
public interface IEndpoint
{
    void MapEndpoint(IEndpointRouteBuilder app);
}
