using Api.Extensions;
using FluentValidation;

namespace Api.Filters;

internal sealed class ValidationFilter<T> : IEndpointFilter where T : class
{
	public async ValueTask<object?> InvokeAsync(
		EndpointFilterInvocationContext context,
		EndpointFilterDelegate next)
	{
		var request = context.Arguments.OfType<T>().Single();
		var validator = context.HttpContext.RequestServices.GetRequiredService<IValidator<T>>();
		var result = await validator.ValidateAsync(request, context.HttpContext.RequestAborted);

		if (!result.IsValid)
			return result.ToDictionary().ToValidationProblem();

		return await next(context);
	}
}
