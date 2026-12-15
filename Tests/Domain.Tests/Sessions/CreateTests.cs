using Domain.Entities;
using Domain.Results;
using FluentAssertions;

namespace Domain.Tests.Sessions;

public class CreateTests : TestBase
{
	[Fact]
	public void Should_ReturnSuccess_When_AllParametersValid()
	{
		// Arrange
		var mentorId = Guid.NewGuid();
		var currentTime = GetCurrentTime();
		var startTime = currentTime.AddDays(1);
		var duration = TimeSpan.FromHours(1);

		// Act
		var result = Session.Create(currentTime, mentorId, startTime, duration);

		// Assert
		result.IsSuccess.Should().BeTrue();
		var session = result.Value;
		session.Should().NotBeNull();
		session.MentorId.Should().Be(mentorId);
		session.StartTime.Should().Be(startTime);
		session.Duration.Should().Be(duration);
		session.Status.Should().Be(SessionStatus.Free);
		session.StudentId.Should().BeNull();
	}

	[Fact]
	public void Should_NormalizeStartTimeToUtc()
	{
		// Arrange
		var mentorId = Guid.NewGuid();
		var currentTime = new DateTimeOffset(
			2026, 7, 20,
			14, 0, 0,
			TimeSpan.Zero);
		var startTime = new DateTimeOffset(
			2026, 7, 21,
			14, 0, 0,
			TimeSpan.FromHours(4));
		var duration = TimeSpan.FromHours(1);

		// Act
		var result = Session.Create(currentTime, mentorId, startTime, duration);

		// Assert
		result.IsSuccess.Should().BeTrue();
		var session = result.Value;
		session.Should().NotBeNull();
		session.StartTime.Should().Be(startTime.ToUniversalTime());
		session.StartTime.Offset.Should().Be(TimeSpan.Zero);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(0)]
	public void Should_ReturnStartTimeErrorFirst_When_StartTimeAndDurationAreInvalid(int startOffsetHours)
	{
		var currentTime = GetCurrentTime();
		var startTime = currentTime.AddHours(startOffsetHours);

		var result = TryCreateNewSession(currentTime: currentTime, startTime: startTime, duration: TimeSpan.Zero);

		result.IsSuccess.Should().BeFalse();
		result.ErrorInfo!.Type.Should().Be(ErrorType.Validation);
		result.ErrorInfo.ValidationErrors!.Keys.Should().Equal(nameof(Session.StartTime));
	}

	[Fact]
	public void Should_ReturnValidation_When_MentorIsEmpty()
	{
		ShouldBeValidation(() =>
		{
			// Arrange
			var mentorId = Guid.Empty;

			// Act
			return TryCreateNewSession(mentorId: mentorId);
		});
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(0)]
	public void Should_ReturnDurationError_When_DurationIsNotPositive(int durationHours)
	{
		var result = TryCreateNewSession(duration: TimeSpan.FromHours(durationHours));

		result.IsSuccess.Should().BeFalse();
		result.ErrorInfo!.Type.Should().Be(ErrorType.Validation);
		result.ErrorInfo.ValidationErrors!.Keys.Should().Equal(nameof(Session.Duration));
	}
}
