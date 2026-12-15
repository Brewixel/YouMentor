using FluentValidation;

namespace Api.Endpoints.Requests;

internal sealed class CreateSessionRequestValidator : AbstractValidator<CreateSessionRequest>
{
	public CreateSessionRequestValidator()
	{
		RuleFor(x => x.StartTime)
			.RequiredJsonString(value => RequestTimestamp.IsValid(value.GetString()), RequestTimestamp.Description);

		RuleFor(x => x.Duration)
			.RequiredJsonString(value => RequestDuration.IsValid(value.GetString()), RequestDuration.Description);
	}
}
