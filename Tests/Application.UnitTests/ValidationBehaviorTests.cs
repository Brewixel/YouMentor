using Application.Behaviors;
using Domain.Results;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Moq;

namespace Application.UnitTests;

public class ValidationBehaviorTests
{
	[Fact]
	public async Task Handle_Should_ReturnSuccessAndCallNext_When_NoValidationErrors()
	{
		// Arrange
		var firstValidator = SetupValidator<Result>();
		var secondValidator = SetupValidator<Result>();
		var behavior = new ValidationBehavior<IRequest<Result>, Result>([firstValidator.Object, secondValidator.Object]);

		var command = new TestCommand<Result>();

		var nextCalled = false;
		RequestHandlerDelegate<Result> next = _ =>
		{
			nextCalled = true;
			return Task.FromResult(Result.Success());
		};

		// Act
		var result = await behavior.Handle(command, next, CancellationToken.None);

		// Assert
		result.IsSuccess.Should().BeTrue(result.ErrorInfo?.Message);
		nextCalled.Should().BeTrue();
	}

	[Fact]
	public async Task Handle_Should_GroupErrorsByFieldAcrossValidators_AndSkipNext()
	{
		var firstValidator = SetupValidator<Result>(new("Email", "Incorrect email."), new("SessionId", "Session ID is required."));
		var secondValidator = SetupValidator<Result>(new ValidationFailure("Email", "Unsupported domain."));
		var behavior = new ValidationBehavior<IRequest<Result>, Result>([firstValidator.Object, secondValidator.Object]);

		var result = await behavior.Handle(new TestCommand<Result>(),
			_ => throw new InvalidOperationException("The handler ran after validation failed."), CancellationToken.None);

		result.IsSuccess.Should().BeFalse();
		result.ErrorInfo!.Type.Should().Be(ErrorType.Validation);
		var errors = result.ErrorInfo.ValidationErrors!;
		errors.Keys.Should().BeEquivalentTo(new[] { "Email", "SessionId" });
		errors["Email"].Should().Equal("Incorrect email.", "Unsupported domain.");
		errors["SessionId"].Should().Equal("Session ID is required.");
	}

	[Fact]
	public async Task Handle_Should_KeepValidationErrorsInGenericResult()
	{
		var validator = SetupValidator<Result<Guid>>(new("To", "Choose a later end date."), new(string.Empty, "Invalid range."));
		var behavior = new ValidationBehavior<IRequest<Result<Guid>>, Result<Guid>>([validator.Object]);

		var result = await behavior.Handle(new TestCommand<Result<Guid>>(),
			_ => throw new InvalidOperationException("The handler ran after validation failed."), CancellationToken.None);

		result.IsSuccess.Should().BeFalse();
		result.ErrorInfo!.Type.Should().Be(ErrorType.Validation);
		var errors = result.ErrorInfo.ValidationErrors!;
		errors["To"].Should().Equal("Choose a later end date.");
		errors[string.Empty].Should().Equal("Invalid range.");
	}

	private static Mock<IValidator<IRequest<TResponse>>> SetupValidator<TResponse>(params ValidationFailure[] errors)
	{
		var validator = new Mock<IValidator<IRequest<TResponse>>>();
		validator
			.Setup(x => x.ValidateAsync(It.IsAny<IRequest<TResponse>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ValidationResult(errors));
		return validator;
	}

	private record TestCommand<TResponse> : IRequest<TResponse>;
}
