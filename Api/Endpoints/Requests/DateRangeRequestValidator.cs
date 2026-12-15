using FluentValidation;

namespace Api.Endpoints.Requests;

internal sealed class DateRangeRequestValidator : AbstractValidator<DateRangeRequest>
{
	public DateRangeRequestValidator()
	{
		RuleFor(x => x.From)
			.Cascade(CascadeMode.Stop)
			.NotEmpty().WithMessage("'from' is required.")
			.Must(RequestTimestamp.IsValid).WithMessage(RequestTimestamp.Description)
			.OverridePropertyName("from");

		RuleFor(x => x.To)
			.Cascade(CascadeMode.Stop)
			.NotEmpty().WithMessage("'to' is required.")
			.Must(RequestTimestamp.IsValid).WithMessage(RequestTimestamp.Description)
			.OverridePropertyName("to");
	}
}
