using System.Reflection;
using Domain.Results;
using FluentValidation;
using MediatR;

namespace Application.Behaviors;

public class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
	: IPipelineBehavior<TRequest, TResponse>
	where TRequest : IRequest<TResponse>
	where TResponse : Result
{
	public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
	{
		if (!validators.Any())
			return await next();

		var results = await Task.WhenAll(validators
			.Select(x => x.ValidateAsync(request, cancellationToken)));

		var validationErrors = results.SelectMany(result => result.Errors)
			.GroupBy(error => error.PropertyName ?? string.Empty)
			.ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());

		if (validationErrors.Count == 0)
			return await next();

		var validationFactory = typeof(TResponse).GetMethod(
			nameof(Result.Validation),
			BindingFlags.Public | BindingFlags.Static,
			[typeof(Dictionary<string, string[]>)]
		);

		if (validationFactory == null)
			throw new InvalidOperationException("Method Validation not found");

		return (TResponse)validationFactory.Invoke(null, [validationErrors])!;
	}
}
