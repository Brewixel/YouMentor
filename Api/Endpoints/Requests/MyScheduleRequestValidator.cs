using Domain.Entities;
using FluentValidation;

namespace Api.Endpoints.Requests;

internal sealed class MyScheduleRequestValidator : AbstractValidator<MyScheduleRequest>
{
	public MyScheduleRequestValidator(DateRangeRequestValidator dateRangeValidator)
	{
		Include(dateRangeValidator);

		RuleFor(x => x.Status)
			.Must(value => value is null || Enum.TryParse<SessionStatus>(value, ignoreCase: true, out _))
			.WithMessage("Enter Free (0), Booked (1), or Canceled (2).");
	}
}
