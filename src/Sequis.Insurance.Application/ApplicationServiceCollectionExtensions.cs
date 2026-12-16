using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Application.Auth;
using Sequis.Insurance.Application.Dashboard;
using Sequis.Insurance.Application.Images;
using Sequis.Insurance.Application.Validation;

namespace Sequis.Insurance.Application;

/// <summary>Registers the application layer (use cases + validators) with the container.</summary>
public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationLayer(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IApplicationService, ApplicationService>();
        services.AddScoped<IImageService, ImageService>();
        services.AddScoped<IDashboardService, DashboardService>();

        services.AddValidatorsFromAssemblyContaining<RegisterRequestValidator>(ServiceLifetime.Singleton);

        return services;
    }
}
