using FluentValidation;

namespace Application.Sessions.Validators;

public sealed class CancelCommandValidator : AbstractValidator<Cancel.Command>
{
	public CancelCommandValidator()
	{
		RuleFor(x => x.SessionId).NotEmpty();
	}
}
