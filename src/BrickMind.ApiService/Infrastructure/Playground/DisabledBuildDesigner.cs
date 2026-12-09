using BrickMind.ApiService.Domain.Playground;
using BrickMind.ApiService.Shared;

namespace BrickMind.ApiService.Infrastructure.Playground;

/// <summary>Provider <c>Disabled</c>: ogni richiesta fallisce con <see cref="DesignerErrors.Disabled"/>.</summary>
public sealed class DisabledBuildDesigner : IBuildDesigner
{
    public Task<Result<DesignerReply>> ReplyAsync(DesignRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<DesignerReply>>(DesignerErrors.Disabled);

    public Task<Result<DraftProposal>> DraftAsync(DesignRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<DraftProposal>>(DesignerErrors.Disabled);

    public Task<Result<DesignedModel>> BuildAsync(DesignRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<DesignedModel>>(DesignerErrors.Disabled);
}
