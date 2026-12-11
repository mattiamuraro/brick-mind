using BrickMind.ApiService.Features.Auth;
using BrickMind.ApiService.Features.Catalog;
using BrickMind.ApiService.Features.Dashboard;
using BrickMind.ApiService.Features.Parts;
using BrickMind.ApiService.Features.Playground;
using BrickMind.ApiService.Features.Recognition;
using BrickMind.ApiService.Features.Sets;
using BrickMind.ApiService.Shared;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace BrickMind.ApiService.Tests.Shared;

public class FeatureRegistrationTests
{
    private IServiceCollection _services = null!;

    [SetUp]
    public void SetUp()
    {
        _services = new ServiceCollection().AddFeatures(typeof(Program).Assembly);
    }

    [Test]
    public void AddFeatures_RegistersEveryEndpointOnce()
    {
        var endpoints = _services
            .Where(d => d.ServiceType == typeof(IEndpoint))
            .Select(d => d.ImplementationType)
            .ToArray();

        Assert.That(endpoints, Is.EquivalentTo(new[]
        {
            typeof(Register.Endpoint),
            typeof(Login.Endpoint),
            typeof(Logout.Endpoint),
            typeof(GetCurrentUser.Endpoint),
            typeof(GetDashboard.Endpoint),
            typeof(LookupCatalogSet.Endpoint),
            typeof(GetSetPriceComparison.Endpoint),
            typeof(ListUserSets.Endpoint),
            typeof(GetUserSet.Endpoint),
            typeof(CreateUserSet.Endpoint),
            typeof(UpdateUserSet.Endpoint),
            typeof(DeleteUserSet.Endpoint),
            typeof(RecognizeSet.Endpoint),
            typeof(RecognizePart.Endpoint),
            typeof(ListPlaygroundProjects.Endpoint),
            typeof(GetPlaygroundProject.Endpoint),
            typeof(CreatePlaygroundProject.Endpoint),
            typeof(SendPlaygroundMessage.Endpoint),
            typeof(GeneratePlaygroundDraft.Endpoint),
            typeof(GeneratePlaygroundBuild.Endpoint),
            typeof(GetPlaygroundBuildImage.Endpoint),
            typeof(GetPlaygroundPreviewImage.Endpoint),
            typeof(CancelPlaygroundJob.Endpoint),
            typeof(RetryPlaygroundJob.Endpoint),
            typeof(ListPlaygroundJobs.Endpoint),
            typeof(DownloadPlaygroundModel.Endpoint),
            typeof(UpdatePlaygroundProject.Endpoint),
            typeof(DeletePlaygroundProject.Endpoint),
            typeof(ListParts.Endpoint),
            typeof(ListPartCategories.Endpoint),
            typeof(GetPart.Endpoint),
            typeof(GetPartMarket.Endpoint),
            typeof(SetLoosePartQuantity.Endpoint)
        }));
    }

    [Test]
    public void AddFeatures_RegistersHandlersAsScoped()
    {
        Type[] handlers =
        [
            typeof(Register.Handler),
            typeof(Login.Handler),
            typeof(Logout.Handler),
            typeof(GetCurrentUser.Handler),
            typeof(GetDashboard.Handler),
            typeof(LookupCatalogSet.Handler),
            typeof(ListUserSets.Handler),
            typeof(GetUserSet.Handler),
            typeof(CreateUserSet.Handler),
            typeof(UpdateUserSet.Handler),
            typeof(DeleteUserSet.Handler),
            typeof(RecognizeSet.Handler),
            typeof(RecognizePart.Handler),
            typeof(ListPlaygroundProjects.Handler),
            typeof(GetPlaygroundProject.Handler),
            typeof(CreatePlaygroundProject.Handler),
            typeof(SendPlaygroundMessage.Handler),
            typeof(GeneratePlaygroundDraft.Handler),
            typeof(GeneratePlaygroundBuild.Handler),
            typeof(GetPlaygroundBuildImage.Handler),
            typeof(GetPlaygroundPreviewImage.Handler),
            typeof(RunPlaygroundJob.Handler),
            typeof(CancelPlaygroundJob.Handler),
            typeof(RetryPlaygroundJob.Handler),
            typeof(ListPlaygroundJobs.Handler),
            typeof(DownloadPlaygroundModel.Handler),
            typeof(UpdatePlaygroundProject.Handler),
            typeof(DeletePlaygroundProject.Handler)
        ];

        foreach (var handler in handlers)
        {
            var descriptor = _services.SingleOrDefault(d => d.ServiceType == handler);
            Assert.That(descriptor?.Lifetime, Is.EqualTo(ServiceLifetime.Scoped), handler.FullName);
        }
    }

    [Test]
    public void AddFeatures_RegistersValidators()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<Register.Command>)), Is.True);
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<Login.Command>)), Is.True);
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<ListUserSets.Filter>)), Is.True);
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<CreateUserSet.Command>)), Is.True);
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<UpdateUserSet.Command>)), Is.True);
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<ListPlaygroundProjects.Filter>)), Is.True);
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<CreatePlaygroundProject.Command>)), Is.True);
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<SendPlaygroundMessage.Command>)), Is.True);
            Assert.That(_services.Any(d => d.ServiceType == typeof(IValidator<UpdatePlaygroundProject.Command>)), Is.True);
        });
    }

    [Test]
    public void AddFeatures_CalledTwice_DoesNotDuplicateEndpoints()
    {
        _services.AddFeatures(typeof(Program).Assembly);

        Assert.That(_services.Count(d => d.ServiceType == typeof(IEndpoint)), Is.EqualTo(33));
    }
}
