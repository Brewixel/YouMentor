using FluentValidation;

namespace Api.Endpoints.Requests;

internal sealed class FreeSessionsRequestValidator : AbstractValidator<FreeSessionsRequest>
{
	public FreeSessionsRequestValidator(DateRangeRequestValidator dateRangeValidator)
	{
		Include(dateRangeValidator);

		RuleFor(x => x.MentorId)
			.Must(value => value is null || Guid.TryParse(value, out _))
			.WithMessage("Enter a UUID.");
	}
}
