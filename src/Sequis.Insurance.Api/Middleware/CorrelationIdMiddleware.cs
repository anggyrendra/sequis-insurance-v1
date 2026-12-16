using Serilog.Context;

namespace Sequis.Insurance.Api.Middleware;

/// <summary>
/// Ensures every request carries an <c>X-Correlation-Id</c> header. The value is echoed
/// back to the client and pushed into the Serilog log context so a single request can be
/// traced across all log lines it produces.
/// </summary>
public sealed class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers.TryGetValue(HeaderName, out var supplied)
                            && !string.IsNullOrWhiteSpace(supplied)
            ? supplied.ToString()
            : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            _logger.LogDebug(
                "HTTP {Method} {Path} started (correlationId: {CorrelationId})",
                context.Request.Method,
                context.Request.Path,
                correlationId);

            await _next(context);
        }
    }
}
