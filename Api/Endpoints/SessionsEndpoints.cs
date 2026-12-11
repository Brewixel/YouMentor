using Api.Auth;
using Api.Extensions;
using Application.Sessions;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints;

public static class SessionsEndpoints
{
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

		group.MapGet("/", GetAllSessions)
			.WithName("ListSessions")
			.WithSummary("List all sessions")
			.WithDescription("Available to any signed-in user. The response includes session and mentor UUIDs, plus the current status of each session.")
			.Produces<List<SessionDto>>();

		group.MapGet("/free", GetFreeSessions)
			.WithName("ListFreeSessions")
			.WithSummary("List free sessions")
			.WithDescription("Returns sessions marked as free. To book one, choose a session whose start time is still in the future.")
			.Produces<List<SessionDto>>();

		group.MapGet("/by-mentor/{mentorId:guid}", GetMentorSessions)
			.WithName("ListMentorSessions")
			.WithSummary("List sessions by mentor")
			.WithDescription("Paste the mentorId from a session in the list response. An unknown mentor returns an empty list.")
			.Produces<List<SessionDto>>();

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

	private static async Task<IResult> GetAllSessions(
		ISender mediator,
		CancellationToken ct)
	{
		var result = await mediator.Send(new List.Query(), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetFreeSessions(
		ISender mediator,
		CancellationToken ct)
	{
		var result = await mediator.Send(
			new List.Query { OnlyFree = true },
			ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetMentorSessions(
		ISender mediator,
		CancellationToken ct,
		Guid mentorId)
	{
		var result = await mediator.Send(
			new List.Query { MentorId = mentorId },
			ct);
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
