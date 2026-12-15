using FluentValidation;

namespace Api.Endpoints.Requests;

internal sealed class SessionIdRequestValidator : AbstractValidator<SessionIdRequest>
{
	public SessionIdRequestValidator()
	{
		RuleFor(x => x.SessionId)
			.RequiredJsonString(value => value.TryGetGuid(out _), "Enter a UUID.");
	}
}
