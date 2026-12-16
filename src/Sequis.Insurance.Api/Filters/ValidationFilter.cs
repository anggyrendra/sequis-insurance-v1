using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Api.Filters;

/// <summary>
/// Runs the FluentValidation validators registered for every action argument before the
/// action executes. Failures are converted into a <see cref="ValidationFailedException"/>
/// so the global exception handler renders a single, consistent RFC 7807 payload with a
/// field-keyed <c>errors</c> object.
/// </summary>
public sealed class ValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (context.HttpContext.RequestServices.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var validationContext = new ValidationContext<object>(argument);
            var result = await validator.ValidateAsync(validationContext, context.HttpContext.RequestAborted);

            foreach (var failure in result.Errors)
            {
                var key = string.IsNullOrWhiteSpace(failure.PropertyName)
                    ? "request"
                    : failure.PropertyName;

                // Normalise "Premium" / "premium" to the camelCase name clients see in JSON.
                key = char.ToLowerInvariant(key[0]) + key[1..];

                if (!errors.TryGetValue(key, out var messages))
                {
                    messages = new List<string>();
                    errors[key] = messages;
                }

                if (!messages.Contains(failure.ErrorMessage))
                {
                    messages.Add(failure.ErrorMessage);
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationFailedException(
                errors.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray()));
        }

        await next();
    }
}
