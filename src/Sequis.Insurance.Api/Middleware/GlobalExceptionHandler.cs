using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Api.Middleware;

/// <summary>
/// Converts every unhandled exception into an RFC 7807 <c>application/problem+json</c>
/// response. Controllers therefore contain no try/catch blocks: they simply let the
/// domain exceptions bubble up and this handler decides the status code.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    /// <summary>PostgreSQL SQLSTATE for <c>unique_violation</c>.</summary>
    private const string UniqueViolationSqlState = "23505";

    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IProblemDetailsService _problemDetailsService;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger,
        IProblemDetailsService problemDetailsService)
    {
        _logger = logger;
        _problemDetailsService = problemDetailsService;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        var problem = Map(exception, httpContext, traceId);

        if (problem.Status >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(
                exception,
                "Unhandled exception for {Method} {Path} (traceId: {TraceId})",
                httpContext.Request.Method,
                httpContext.Request.Path,
                traceId);
        }
        else
        {
            _logger.LogWarning(
                "Handled {ExceptionType} for {Method} {Path} -> {StatusCode}: {Message}",
                exception.GetType().Name,
                httpContext.Request.Method,
                httpContext.Request.Path,
                problem.Status,
                exception.Message);
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        });
    }

    private static ProblemDetails Map(Exception exception, HttpContext httpContext, string traceId)
    {
        var instance = httpContext.Request.Path.Value;

        ProblemDetails Build(int status, string title, string detail) => new()
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = instance,
            Type = $"https://httpstatuses.io/{status}",
            Extensions = { ["traceId"] = traceId }
        };

        return exception switch
        {
            ValidationFailedException validation => BuildValidationProblem(validation, instance, traceId),

            NotFoundException notFound =>
                Build(StatusCodes.Status404NotFound, "Not Found", notFound.Message),

            ConflictException conflict =>
                Build(StatusCodes.Status409Conflict, "Conflict", conflict.Message),

            BusinessRuleException businessRule =>
                Build(StatusCodes.Status400BadRequest, "Business rule violated", businessRule.Message),

            UnauthorizedException unauthorized =>
                Build(StatusCodes.Status401Unauthorized, "Unauthorized", unauthorized.Message),

            PayloadTooLargeException payloadTooLarge =>
                Build(StatusCodes.Status413PayloadTooLarge, "Payload too large", payloadTooLarge.Message),

            DomainException domain =>
                Build(StatusCodes.Status400BadRequest, "Bad Request", domain.Message),

            // Last-resort safety net: a unique index caught a race the service layer missed.
            DbUpdateException dbUpdate when IsUniqueViolation(dbUpdate) =>
                Build(
                    StatusCodes.Status409Conflict,
                    "Conflict",
                    "The request conflicts with an existing record."),

            BadHttpRequestException badRequest =>
                Build(badRequest.StatusCode, "Bad Request", badRequest.Message),

            OperationCanceledException =>
                Build(499, "Client closed request", "The request was cancelled by the client."),

            _ => Build(
                StatusCodes.Status500InternalServerError,
                "Internal Server Error",
                "An unexpected error occurred. Please contact support with the trace identifier.")
        };
    }

    private static ValidationProblemDetails BuildValidationProblem(
        ValidationFailedException exception,
        string? instance,
        string traceId)
    {
        var problem = new ValidationProblemDetails(
            exception.Errors.ToDictionary(pair => pair.Key, pair => pair.Value))
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more validation errors occurred.",
            Detail = exception.Message,
            Instance = instance,
            Type = "https://httpstatuses.io/400"
        };

        problem.Extensions["traceId"] = traceId;
        return problem;
    }

    private static bool IsUniqueViolation(DbUpdateException exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: UniqueViolationSqlState })
            {
                return true;
            }
        }

        return false;
    }
}
