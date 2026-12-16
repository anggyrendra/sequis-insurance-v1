using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Abstractions.Security;
using Sequis.Insurance.Application.Options;
using Sequis.Insurance.Infrastructure.Persistence;
using Sequis.Insurance.Infrastructure.Persistence.Repositories;
using Sequis.Insurance.Infrastructure.Repositories;
using Sequis.Insurance.Infrastructure.Security;
using Sequis.Insurance.Infrastructure.Time;

namespace Sequis.Insurance.Infrastructure;

/// <summary>Registers persistence, security and time services.</summary>
public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructureLayer(
        this IServiceCollection services,
        string connectionString,
        JwtOptions jwtOptions,
        RefreshTokenOptions refreshTokenOptions,
        SeedOptions seedOptions)
    {
        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.EnableRetryOnFailure(3);
                npgsql.CommandTimeout(30);
            });
        });

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IApplicationRepository, ApplicationRepository>();
        services.AddScoped<IImageRepository, ImageRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        services.AddSingleton(jwtOptions);
        services.AddSingleton(refreshTokenOptions);
        services.AddSingleton(seedOptions);

        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ITokenHasher, SecureTokenGenerator>();
        services.AddSingleton<IImageContentValidator, ImageContentValidator>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();

        services.AddScoped<DatabaseInitializer>();

        return services;
    }
}
