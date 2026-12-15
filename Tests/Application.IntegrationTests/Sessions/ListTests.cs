using System.Globalization;
using Application.IntegrationTests.Infrastructure;
using Application.Sessions;
using Domain.Entities;
using Domain.Results;
using FluentAssertions;

namespace Application.IntegrationTests.Sessions;

public class ListTests : IntegrationTestBase
{
	[Theory]
	[InlineData("0001-01-01T00:00:00Z", "0001-01-02T00:00:00Z", "DateTimeOffset.MinValue", nameof(List.FreeQuery.From))]
	[InlineData("0001-01-02T00:00:00Z", "0001-01-01T00:00:00Z", "DateTimeOffset.MinValue", nameof(List.FreeQuery.To))]
	[InlineData("2026-01-01T10:00:00+04:00", "2026-01-01T06:00:00Z", "must be later", nameof(List.FreeQuery.To))]
	[InlineData("2026-01-01T00:00:00Z", "2026-02-01T00:00:01Z", "must not exceed", nameof(List.FreeQuery.To))]
	public async Task Handle_Should_RejectInvalidDateRange(string from, string to, string expectedMessage, string expectedField)
	{
		await using var context = BuildContext();
		var handler = new List.Handler(context, new SessionMapper(), GetFakeUser(), GetTimeProvider());
		var query = new List.FreeQuery(
			DateTimeOffset.Parse(from, CultureInfo.InvariantCulture),
			DateTimeOffset.Parse(to, CultureInfo.InvariantCulture));

		var result = await handler.Handle(query, CancellationToken.None);

		result.IsSuccess.Should().BeFalse();
		result.ErrorInfo!.Type.Should().Be(ErrorType.Validation);
		var errors = result.ErrorInfo.ValidationErrors!;
		errors.Keys.Should().Equal(expectedField);
		errors[expectedField].Should().ContainSingle().Which.Should().Contain(expectedMessage);
	}

	[Fact]
	public async Task Handle_Should_ReturnFreeFutureSessionsWithinDateRange()
	{
		var mentorId = Guid.NewGuid();
		var upperBound = DefaultTime.AddDays(1);
		var available = CreateSession(mentorId, DefaultTime.AddHours(1));
		var earlier = CreateSession(Guid.NewGuid(), DefaultTime.AddMinutes(30));
		await SeedAsync(
			available,
			earlier,
			CreateSession(mentorId, DefaultTime),
			CreateSession(mentorId, DefaultTime.AddHours(-1)),
			CreateSession(mentorId, upperBound),
			CreateSession(mentorId, available.StartTime, Guid.NewGuid()),
			CreateSession(mentorId, available.StartTime, canceled: true));

		await using var context = BuildContext();
		var handler = new List.Handler(context, new SessionMapper(), GetFakeUser(), GetTimeProvider());
		var offset = TimeSpan.FromHours(4);
		var result = await handler.Handle(new List.FreeQuery(
			available.StartTime.ToOffset(offset), upperBound.ToOffset(offset)), CancellationToken.None);
		AssertSessions(result, available);

		var includingPast = await handler.Handle(new List.FreeQuery(DefaultTime.AddDays(-1), upperBound),
			CancellationToken.None);
		AssertSessions(includingPast, earlier, available);
	}

	[Fact]
	public async Task Handle_Should_ReturnOnlyFreeFutureSessionsForSelectedMentor()
	{
		var mentorId = Guid.NewGuid();
		var future = CreateSession(mentorId, DefaultTime.AddHours(1));
		await SeedAsync(
			future,
			CreateSession(mentorId, DefaultTime.AddHours(-2)),
			CreateSession(mentorId, DefaultTime),
			CreateSession(mentorId, future.StartTime, Guid.NewGuid()),
			CreateSession(mentorId, future.StartTime, canceled: true),
			CreateSession(Guid.NewGuid(), future.StartTime),
			CreateSession(mentorId, DefaultTime.AddDays(3)));

		await using var context = BuildContext();
		var handler = new List.Handler(context, new SessionMapper(), GetFakeUser(), GetTimeProvider());
		var result = await handler.Handle(new List.FreeQuery(DefaultTime.AddDays(-1),
			DefaultTime.AddDays(1), mentorId), CancellationToken.None);

		AssertSessions(result, future);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(SessionStatus.Canceled)]
	public async Task Handle_Should_ReturnOwnMentorSessionsWithOptionalStatus(SessionStatus? status)
	{
		var mentor = GetFakeUser();
		var mentorId = mentor.UserId!.Value;
		var free = CreateSession(mentorId, DefaultTime.AddHours(-1));
		var canceled = CreateSession(mentorId, DefaultTime.AddHours(1), canceled: true);
		await SeedAsync(
			free,
			canceled,
			CreateSession(Guid.NewGuid(), canceled.StartTime, canceled: true),
			CreateSession(mentorId, DefaultTime.AddDays(2), canceled: true));

		await using var context = BuildContext();
		var handler = new List.Handler(context, new SessionMapper(), mentor, GetTimeProvider());
		var result = await handler.Handle(new List.MyScheduleQuery(DefaultTime.AddDays(-1),
			DefaultTime.AddDays(1), status), CancellationToken.None);

		AssertSessions(result, status is null ? [free, canceled] : [canceled]);
	}

	[Fact]
	public async Task Handle_Should_SplitOwnBookingsAndHistoryAtScheduledEnd()
	{
		var mentorId = Guid.NewGuid();
		var student = GetFakeUser();
		var studentId = student.UserId!.Value;
		var inProgress = CreateSession(mentorId, DefaultTime.AddMinutes(-30), studentId);
		var upcomingCanceled = CreateSession(mentorId, DefaultTime.AddHours(1), studentId, canceled: true);
		var endedNow = CreateSession(mentorId, DefaultTime.AddHours(-1), studentId);
		var pastCanceled = CreateSession(mentorId, DefaultTime.AddHours(-2), studentId, canceled: true);
		await SeedAsync(
			inProgress,
			upcomingCanceled,
			endedNow,
			pastCanceled,
			CreateSession(mentorId, DefaultTime.AddHours(2), Guid.NewGuid()),
			CreateSession(mentorId, DefaultTime.AddHours(2), canceled: true),
			CreateSession(mentorId, DefaultTime.AddDays(2), studentId),
			CreateSession(mentorId, DefaultTime.AddDays(-2), studentId));

		await using var context = BuildContext();
		var handler = new List.Handler(context, new SessionMapper(), student, GetTimeProvider());
		var from = DefaultTime.AddDays(-1);
		var to = DefaultTime.AddDays(1);
		var bookings = await handler.Handle(new List.MyBookingsQuery(from, to, Completed: false), CancellationToken.None);
		var history = await handler.Handle(new List.MyBookingsQuery(from, to, Completed: true), CancellationToken.None);

		AssertSessions(bookings, inProgress, upcomingCanceled);
		AssertSessions(history, pastCanceled, endedNow);
	}

	private async Task SeedAsync(params Session[] sessions)
	{
		await using var context = BuildContext();
		context.Sessions.AddRange(sessions);
		await context.SaveChangesAsync();
	}

	private static Session CreateSession(Guid mentorId, DateTimeOffset startTime, Guid? studentId = null, bool canceled = false)
	{
		var creationTime = startTime.AddDays(-1);
		var session = Session.Create(creationTime, mentorId, startTime, TimeSpan.FromHours(1)).Value!;
		if (studentId is Guid id)
			session.Book(creationTime, id).IsSuccess.Should().BeTrue();
		if (canceled)
			session.Cancel(creationTime).IsSuccess.Should().BeTrue();
		return session;
	}

	private static void AssertSessions(Result<List<SessionDto>> result, params Session[] expected)
	{
		result.IsSuccess.Should().BeTrue(result.ErrorInfo?.Message);
		result.Value.Should().BeEquivalentTo(expected, options => options.Excluding(session => session.Version));
	}
}
