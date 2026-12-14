using Api.Auth;
using Api.Extensions;
using Application.Sessions;
using Domain.Entities;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints;

public static class SessionsEndpoints
{
	private const string DateRangeDescription = " Supply from and to as ISO 8601 timestamps with offsets. The range includes from and excludes to, based on session start time.";

	public static void MapSessionsEndpoints(this IEndpointRouteBuilder app)
	{
		var group = app.MapGroup("api/sessions")
			.WithTags("Sessions")
			.RequireAuthorization();

		group.MapPost("/", CreateSession)
			.WithName("CreateSession")
			.WithSummary("Create a session")
			.WithDescription("Mentors only. Supply a future start time with an offset and a positive duration in HH:mm:ss format. Copy the UUID in the response to book or cancel this session.")
			.RequireAuthorization(Policies.MentorOnly)
			.Produces<Guid>()
			.Produces<string>(StatusCodes.Status400BadRequest);

		group.MapGet("/free", GetFreeSessions)
			.WithName("ListFreeSessions")
			.WithSummary("List free sessions")
			.WithDescription("Students only. Returns free sessions starting in the future. Supply mentorId to filter by mentor." + DateRangeDescription)
			.RequireAuthorization(Policies.StudentOnly)
			.Produces<List<SessionDto>>()
			.Produces<string>(StatusCodes.Status400BadRequest);

		group.MapGet("/my-schedule", GetMySchedule)
			.WithName("ListMySchedule")
			.WithSummary("List my schedule")
			.WithDescription("Mentors only. Returns the signed-in mentor's sessions. The status filter is optional." + DateRangeDescription)
			.RequireAuthorization(Policies.MentorOnly)
			.Produces<List<SessionDto>>()
			.Produces<string>(StatusCodes.Status400BadRequest);

		group.MapGet("/my-bookings", GetMyBookings)
			.WithName("ListMyBookings")
			.WithSummary("List my bookings")
			.WithDescription("Students only. Returns the signed-in student's booked or canceled sessions whose scheduled end time is still in the future." + DateRangeDescription)
			.RequireAuthorization(Policies.StudentOnly)
			.Produces<List<SessionDto>>()
			.Produces<string>(StatusCodes.Status400BadRequest);

		group.MapGet("/history", GetMyHistory)
			.WithName("ListMySessionHistory")
			.WithSummary("List my consultation history")
			.WithDescription("Students only. Returns the signed-in student's booked or canceled sessions whose scheduled end time has been reached." + DateRangeDescription)
			.RequireAuthorization(Policies.StudentOnly)
			.Produces<List<SessionDto>>()
			.Produces<string>(StatusCodes.Status400BadRequest);

		group.MapPost("/book", BookSession)
			.WithName("BookSession")
			.WithSummary("Book a session")
			.WithDescription("Students only. Send the sessionId of a free future session. A competing booking or a session that has started returns 409.")
			.RequireAuthorization(Policies.StudentOnly)
			.Produces(StatusCodes.Status204NoContent)
			.Produces<string>(StatusCodes.Status400BadRequest)
			.Produces<string>(StatusCodes.Status404NotFound)
			.Produces<string>(StatusCodes.Status409Conflict);

		group.MapPost("/cancel", CancelSession)
			.WithName("CancelSession")
			.WithSummary("Cancel a session")
			.WithDescription("Only the mentor who created the session can cancel it. Send its sessionId before the start time. A free or booked session can be cancelled.")
			.RequireAuthorization(Policies.MentorOnly)
			.Produces(StatusCodes.Status204NoContent)
			.Produces(StatusCodes.Status400BadRequest)
			.Produces<string>(StatusCodes.Status404NotFound)
			.Produces<string>(StatusCodes.Status409Conflict);
	}

	private static async Task<IResult> CreateSession(
		ISender mediator,
		CancellationToken ct,
		[FromBody] CreateSessionDto session)
	{
		var result = await mediator.Send(
			new Create.Command { Session = session },
			ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetFreeSessions(
		ISender mediator,
		CancellationToken ct,
		[FromQuery] DateTimeOffset from,
		[FromQuery] DateTimeOffset to,
		[FromQuery] Guid? mentorId)
	{
		var result = await mediator.Send(new List.FreeQuery(from, to, mentorId), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetMySchedule(
		ISender mediator,
		CancellationToken ct,
		[FromQuery] DateTimeOffset from,
		[FromQuery] DateTimeOffset to,
		[FromQuery] SessionStatus? status)
	{
		var result = await mediator.Send(new List.MyScheduleQuery(from, to, status), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetMyBookings(
		ISender mediator,
		CancellationToken ct,
		[FromQuery] DateTimeOffset from,
		[FromQuery] DateTimeOffset to)
	{
		var result = await mediator.Send(new List.MyBookingsQuery(from, to, Completed: false), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetMyHistory(
		ISender mediator,
		CancellationToken ct,
		[FromQuery] DateTimeOffset from,
		[FromQuery] DateTimeOffset to)
	{
		var result = await mediator.Send(new List.MyBookingsQuery(from, to, Completed: true), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> BookSession(
		ISender mediator,
		CancellationToken ct,
		[FromBody] Book.Command command)
	{
		var result = await mediator.Send(command, ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> CancelSession(
		ISender mediator,
		CancellationToken ct,
		[FromBody] Cancel.Command command)
	{
		var result = await mediator.Send(command, ct);
		return result.ToHttpResult();
	}
}
