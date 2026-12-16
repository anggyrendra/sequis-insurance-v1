using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Events;
using Sequis.Insurance.Api.Configuration;
using Sequis.Insurance.Api.Filters;
using Sequis.Insurance.Api.Middleware;
using Sequis.Insurance.Application;
using Sequis.Insurance.Application.Options;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Exceptions;
using Sequis.Insurance.Infrastructure;
using Sequis.Insurance.Infrastructure.Persistence;
using Sequis.Insurance.Infrastructure.Security;

// ---------------------------------------------------------------------------------------------
// Bootstrap logging so failures during startup are still visible.
// ---------------------------------------------------------------------------------------------
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "Sequis.Insurance.Api")
        .WriteTo.Console(outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] [{CorrelationId}] {Message:lj}{NewLine}{Exception}"));

    var configuration = builder.Configuration;

    // -----------------------------------------------------------------------------------------
    // Options. The JWT signing key is mandatory: the API refuses to start without a strong key
    // (Section 1.3) instead of silently generating one.
    // -----------------------------------------------------------------------------------------
    var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
    var refreshTokenOptions = configuration.GetSection(RefreshTokenOptions.SectionName).Get<RefreshTokenOptions>()
                              ?? new RefreshTokenOptions();
    var seedOptions = configuration.GetSection(SeedOptions.SectionName).Get<SeedOptions>() ?? new SeedOptions();
    var rateLimitingOptions = configuration.GetSection(RateLimitingOptions.SectionName).Get<RateLimitingOptions>()
                              ?? new RateLimitingOptions();
    var corsOptions = configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>() ?? new CorsOptions();

    if (!jwtOptions.IsSigningKeyValid)
    {
        throw new InvalidOperationException(
            $"Jwt:SigningKey is missing or shorter than {JwtOptions.MinimumSigningKeyLength} characters. " +
            "Set it via configuration, user-secrets or the JWT__SIGNINGKEY environment variable. " +
            "The API will not start with a weak or absent signing key.");
    }

    var connectionString = configuration.GetConnectionString("Default")
                           ?? throw new InvalidOperationException(
                               "ConnectionStrings:Default is not configured. Set " +
                               "ConnectionStrings__Default or the .env file used by docker-compose.");

    // -----------------------------------------------------------------------------------------
    // Layers
    // -----------------------------------------------------------------------------------------
    builder.Services.AddApplicationLayer();
    builder.Services.AddInfrastructureLayer(connectionString, jwtOptions, refreshTokenOptions, seedOptions);

    builder.Services.AddScoped<ValidationFilter>();


    // -----------------------------------------------------------------------------------------
    // JSON conventions (Section 2): camelCase, enums as strings, UTC ISO 8601 timestamps.
    // -----------------------------------------------------------------------------------------
    builder.Services
        .AddControllers(options =>
        {
            options.SuppressAsyncSuffixInActionNames = false;
        })
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.JsonSerializerOptions.DictionaryKeyPolicy = JsonNamingPolicy.CamelCase;
            options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            options.JsonSerializerOptions.Converters.Add(new UtcDateTimeConverter());
        });

    // Model-binding failures are rendered as RFC 7807 with a field-keyed errors object.
    builder.Services.Configure<ApiBehaviorOptions>(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(entry => entry.Value?.Errors.Count > 0)
                .ToDictionary(
                    entry => ToCamelCase(entry.Key),
                    entry => entry.Value!.Errors
                        .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                            ? "The value is invalid."
                            : error.ErrorMessage)
                        .ToArray());

            var problem = new ValidationProblemDetails(errors)
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred.",
                Instance = context.HttpContext.Request.Path,
                Type = "https://httpstatuses.io/400"
            };

            problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

            return new BadRequestObjectResult(problem)
            {
                ContentTypes = { "application/problem+json" }
            };
        };
    });

    // -----------------------------------------------------------------------------------------
    // ProblemDetails plumbing + global exception handler
    // -----------------------------------------------------------------------------------------
    builder.Services.AddProblemDetails(options =>
    {
        options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Instance ??= context.HttpContext.Request.Path;
            context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        };
    });
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    // -----------------------------------------------------------------------------------------
    // Authentication: JWT bearer with issuer, audience, signature and lifetime validation.
    // A refresh token presented as a bearer token is rejected through the token_type claim.
    // -----------------------------------------------------------------------------------------
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata = false;
            options.SaveToken = true;
            options.MapInboundClaims = false;

            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Issuer,
                ValidateAudience = true,
                ValidAudience = jwtOptions.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(jwtOptions.ClockSkewSeconds),
                NameClaimType = "name",
                RoleClaimType = "roles",
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 }
            };

            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    // Only access tokens may be used as bearer credentials.
                    var tokenType = context.Principal?.FindFirst(JwtTokenService.TokenTypeClaim)?.Value;
                    if (!string.Equals(tokenType, JwtTokenService.AccessTokenType, StringComparison.Ordinal))
                    {
                        context.Fail("The supplied token is not an access token.");
                    }

                    return Task.CompletedTask;
                },
                OnChallenge = async context =>
                {
                    // Replace the empty 401 body with an RFC 7807 problem document.
                    context.HandleResponse();

                    if (context.Response.HasStarted)
                    {
                        return;
                    }

                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    context.Response.ContentType = "application/problem+json";

                    var problem = new ProblemDetails
                    {
                        Status = StatusCodes.Status401Unauthorized,
                        Title = "Unauthorized",
                        Detail = string.IsNullOrEmpty(context.ErrorDescription)
                            ? "A valid access token is required to access this resource."
                            : context.ErrorDescription,
                        Instance = context.Request.Path,
                        Type = "https://httpstatuses.io/401"
                    };

                    problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

                    await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
                },
                OnForbidden = async context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    context.Response.ContentType = "application/problem+json";

                    var problem = new ProblemDetails
                    {
                        Status = StatusCodes.Status403Forbidden,
                        Title = "Forbidden",
                        Detail = "The authenticated user is not permitted to access this resource.",
                        Instance = context.Request.Path,
                        Type = "https://httpstatuses.io/403"
                    };

                    problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

                    await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
                }
            };
        });

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy(Policies.DashboardAccess, policy => policy
            .RequireAuthenticatedUser()
            .RequireRole(User.DashboardViewerRole));
    });

    // -----------------------------------------------------------------------------------------
    // Rate limiting (Section 1.1 / 1.2): fixed windows per client IP, 429 on rejection.
    // -----------------------------------------------------------------------------------------
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        options.AddPolicy(RateLimitPolicies.Register, httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                PartitionKey(httpContext),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = rateLimitingOptions.RegisterPermitLimit,
                    Window = TimeSpan.FromSeconds(rateLimitingOptions.WindowSeconds),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                }));

        options.AddPolicy(RateLimitPolicies.Login, httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                PartitionKey(httpContext),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = rateLimitingOptions.LoginPermitLimit,
                    Window = TimeSpan.FromSeconds(rateLimitingOptions.WindowSeconds),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                }));

        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                PartitionKey(httpContext),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = rateLimitingOptions.GlobalPermitLimit,
                    Window = TimeSpan.FromSeconds(rateLimitingOptions.WindowSeconds),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                }));

        options.OnRejected = async (context, cancellationToken) =>
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.HttpContext.Response.ContentType = "application/problem+json";

            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                context.HttpContext.Response.Headers.RetryAfter =
                    ((int)retryAfter.TotalSeconds).ToString();
            }

            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests",
                Detail = "The rate limit for this endpoint has been exceeded. Please retry later.",
                Instance = context.HttpContext.Request.Path,
                Type = "https://httpstatuses.io/429"
            };

            problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

            await context.HttpContext.Response.WriteAsync(
                JsonSerializer.Serialize(problem),
                cancellationToken);
        };
    });

    // -----------------------------------------------------------------------------------------
    // CORS for the dashboard when it is hosted on a different origin.
    // -----------------------------------------------------------------------------------------
    builder.Services.AddCors(options =>
    {
        options.AddPolicy(CorsOptions.PolicyName, policy =>
        {
            if (corsOptions.AllowedOrigins.Length == 0)
            {
                policy.AllowAnyOrigin();
            }
            else
            {
                policy.WithOrigins(corsOptions.AllowedOrigins);
            }

            policy.AllowAnyHeader().AllowAnyMethod().WithExposedHeaders(CorrelationIdMiddleware.HeaderName);
        });
    });

    // -----------------------------------------------------------------------------------------
    // Swagger / OpenAPI with a Bearer security scheme (Section 6).
    // -----------------------------------------------------------------------------------------
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Sequis Insurance Application API",
            Version = "v1",
            Description =
                "Insurance Application Management System built with ASP.NET Core 8, EF Core and PostgreSQL.\n\n" +
                "**Authentication** — call `POST /api/auth/login` with the seeded reviewer account, then " +
                "click **Authorize** and paste the `accessToken` value. Access tokens live for 15 minutes; " +
                "use `POST /api/auth/refresh` to rotate them.\n\n" +
                "**Conventions** — JSON everywhere except the multipart image upload and image content; " +
                "UUID identifiers; ISO 8601 UTC timestamps; list responses wrapped in `{ \"data\": [...] }`; " +
                "errors returned as RFC 7807 `application/problem+json` with a field-keyed `errors` object.",
            Contact = new OpenApiContact
            {
                Name = "Sequis .NET Web Developer Test"
            }
        });

        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Paste the access token returned by POST /api/auth/login. Do not prefix it with 'Bearer '."
        });

        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference
                    {
                        Type = ReferenceType.SecurityScheme,
                        Id = "Bearer"
                    }
                },
                Array.Empty<string>()
            }
        });

        options.EnableAnnotations();

        var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
        var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
        if (File.Exists(xmlPath))
        {
            options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
        }
    });

    // -----------------------------------------------------------------------------------------
    // Health checks
    // -----------------------------------------------------------------------------------------
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<AppDbContext>("postgresql");

    var app = builder.Build();

    // -----------------------------------------------------------------------------------------
    // Migrate + seed on startup so a fresh clone runs with a single command.
    // -----------------------------------------------------------------------------------------
    using (var scope = app.Services.CreateScope())
    {
        var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
        await initializer.InitializeAsync();
    }

    // -----------------------------------------------------------------------------------------
    // Pipeline
    // -----------------------------------------------------------------------------------------
    app.UseExceptionHandler();
    app.UseMiddleware<CorrelationIdMiddleware>();

    app.UseSerilogRequestLogging(options =>
    {
        options.MessageTemplate =
            "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";
        options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
        {
            diagnosticContext.Set("CorrelationId", httpContext.TraceIdentifier);
            diagnosticContext.Set("ClientIp", httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
        };
    });

    app.UseStatusCodePages(async statusCodeContext =>
    {
        var response = statusCodeContext.HttpContext.Response;

        if (response.HasStarted || response.ContentLength > 0)
        {
            return;
        }

        // Only 401/403/405/415 etc. reach this point without a body.
        if (response.StatusCode is < 400 or 401 or 403)
        {
            return;
        }

        response.ContentType = "application/problem+json";

        var problem = new ProblemDetails
        {
            Status = response.StatusCode,
            Title = ReasonPhrases.GetReasonPhrase(response.StatusCode),
            Instance = statusCodeContext.HttpContext.Request.Path,
            Type = $"https://httpstatuses.io/{response.StatusCode}"
        };

        problem.Extensions["traceId"] = statusCodeContext.HttpContext.TraceIdentifier;

        await response.WriteAsync(JsonSerializer.Serialize(problem));
    });

    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Sequis Insurance API v1");
        options.DocumentTitle = "Sequis Insurance API";
        options.DisplayRequestDuration();
    });

    app.UseDefaultFiles();
    app.UseStaticFiles();

    app.UseCors(CorsOptions.PolicyName);
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapHealthChecks("/health").AllowAnonymous();

    // Convenience redirect so the root URL lands on the dashboard.
    app.MapGet("/api", () => Results.Ok(new
    {
        name = "Sequis Insurance Application API",
        version = "v1",
        documentation = "/swagger",
        dashboard = "/index.html",
        health = "/health"
    })).AllowAnonymous();

    Log.Information("Sequis Insurance API starting on {Environment}", app.Environment.EnvironmentName);

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "The API terminated unexpectedly during startup");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

static string PartitionKey(HttpContext httpContext) =>
    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

static string ToCamelCase(string value)
{
    if (string.IsNullOrEmpty(value))
    {
        return "request";
    }

    // Model-state keys look like "Username" or "$.premium"; keep the leaf segment only.
    var leaf = value.Split('.').Last();
    if (leaf.StartsWith('$'))
    {
        leaf = leaf.TrimStart('$', '.');
    }

    if (string.IsNullOrEmpty(leaf))
    {
        return "request";
    }

    return char.ToLowerInvariant(leaf[0]) + leaf[1..];
}

/// <summary>
/// Serialises every <see cref="DateTime"/> as UTC ISO 8601 with a trailing <c>Z</c>, so clients
/// never have to guess the time zone (Section 2).
/// </summary>
internal sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetString();
        return string.IsNullOrEmpty(value)
            ? default
            : DateTime.Parse(value, null, System.Globalization.DateTimeStyles.AdjustToUniversal |
                                             System.Globalization.DateTimeStyles.AssumeUniversal);
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        writer.WriteStringValue(utc.ToString(Format, System.Globalization.CultureInfo.InvariantCulture));
    }
}
