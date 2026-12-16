using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;

namespace app.WebAPI.Validation;

internal sealed class RequestValidationFilter(IEnumerable<IValidator> validators) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
                continue;

            foreach (var validator in validators)
            {
                if (!validator.CanValidateInstancesOfType(argument.GetType()))
                    continue;

                var result = await validator.ValidateAsync(new ValidationContext<object>(argument),
                    context.HttpContext.RequestAborted);
                foreach (var failure in result.Errors)
                    context.ModelState.AddModelError(failure.PropertyName, failure.ErrorMessage);
            }
        }

        await next();
    }
}
