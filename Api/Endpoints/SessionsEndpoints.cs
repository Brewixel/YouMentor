using Api.Auth;
using Api.Endpoints.Requests;
using Api.Extensions;
using Api.Filters;
using Api.OpenApi;
using Application.Sessions;
using Domain.Entities;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints;

public static class SessionsEndpoints
{
	private static readonly string DateRangeDescription = $" Max range {List.MaxDateRangeDays} days. Include seconds and an offset. Encode `+` as `%2B` in URLs.";

	public static void MapSessionsEndpoints(this IEndpointRouteBuilder app)
	{
		var group = app.MapGroup("api/sessions")
			.WithTags("Sessions")
			.RequireAuthorization()
			.AddOpenApiOperationTransformer(YouMentorOpenApi.DescribeValidationErrors);

		group.MapPost("/", CreateSession)
			.WithName("CreateSession")
			.WithSummary("Create a session")
			.WithDescription("Mentors only. Returns the new session ID.")
			.RequireAuthorization(Policies.MentorOnly)
			.AddEndpointFilter<ValidationFilter<CreateSessionRequest>>()
			.Produces<Guid>()
			.ProducesValidationProblem();

		group.MapGet("/free", GetFreeSessions)
			.WithName("ListFreeSessions")
			.WithSummary("List free sessions")
			.WithDescription("Students only. Lists available future sessions." + DateRangeDescription)
			.RequireAuthorization(Policies.StudentOnly)
			.WithDateRange<FreeSessionsRequest>()
			.Produces<List<SessionDto>>()
			.ProducesValidationProblem();

		group.MapGet("/my-schedule", GetMySchedule)
			.WithName("ListMySchedule")
			.WithSummary("List my schedule")
			.WithDescription("Mentors only. Lists your sessions." + DateRangeDescription)
			.RequireAuthorization(Policies.MentorOnly)
			.WithDateRange<MyScheduleRequest>()
			.Produces<List<SessionDto>>()
			.ProducesValidationProblem();

		group.MapGet("/my-bookings", GetMyBookings)
			.WithName("ListMyBookings")
			.WithSummary("List my bookings")
			.WithDescription("Students only. Lists your booked or canceled sessions that have yet to end." + DateRangeDescription)
			.RequireAuthorization(Policies.StudentOnly)
			.WithDateRange<DateRangeRequest>()
			.Produces<List<SessionDto>>()
			.ProducesValidationProblem();

		group.MapGet("/history", GetMyHistory)
			.WithName("ListMySessionHistory")
			.WithSummary("List my consultation history")
			.WithDescription("Students only. Lists your booked or canceled sessions that have ended." + DateRangeDescription)
			.RequireAuthorization(Policies.StudentOnly)
			.WithDateRange<DateRangeRequest>()
			.Produces<List<SessionDto>>()
			.ProducesValidationProblem();

		group.MapPost("/book", BookSession)
			.WithName("BookSession")
			.WithSummary("Book a session")
			.WithDescription("Students only. Book a free future session.")
			.RequireAuthorization(Policies.StudentOnly)
			.AddEndpointFilter<ValidationFilter<SessionIdRequest>>()
			.Produces(StatusCodes.Status204NoContent)
			.ProducesValidationProblem()
			.Produces<string>(StatusCodes.Status404NotFound)
			.Produces<string>(StatusCodes.Status409Conflict);

		group.MapPost("/cancel", CancelSession)
			.WithName("CancelSession")
			.WithSummary("Cancel a session")
			.WithDescription("Mentors only. Cancel your free or booked session before it starts.")
			.RequireAuthorization(Policies.MentorOnly)
			.AddEndpointFilter<ValidationFilter<SessionIdRequest>>()
			.Produces(StatusCodes.Status204NoContent)
			.ProducesValidationProblem()
			.Produces<string>(StatusCodes.Status404NotFound)
			.Produces<string>(StatusCodes.Status409Conflict);
	}

	private static RouteHandlerBuilder WithDateRange<TRequest>(this RouteHandlerBuilder builder)
		where TRequest : DateRangeRequest => builder
		.AddEndpointFilter<ValidationFilter<TRequest>>()
		.AddOpenApiOperationTransformer(YouMentorOpenApi.DescribeDateRange);

	private static async Task<IResult> CreateSession(
		ISender mediator,
		CancellationToken ct,
		[FromBody] CreateSessionRequest request)
	{
		var result = await mediator.Send(new Create.Command
		{
			StartTime = RequestTimestamp.Parse(request.StartTime.GetString()!),
			Duration = RequestDuration.Parse(request.Duration.GetString()!)
		}, ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetFreeSessions(
		ISender mediator,
		CancellationToken ct,
		[AsParameters] FreeSessionsRequest request)
	{
		var (from, to) = request.Parse();
		Guid? mentorId = request.MentorId is null ? null : Guid.Parse(request.MentorId);
		var result = await mediator.Send(new List.FreeQuery(from, to, mentorId), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetMySchedule(
		ISender mediator,
		CancellationToken ct,
		[AsParameters] MyScheduleRequest request)
	{
		var (from, to) = request.Parse();
		SessionStatus? status = request.Status is null ? null : Enum.Parse<SessionStatus>(request.Status, ignoreCase: true);
		var result = await mediator.Send(new List.MyScheduleQuery(from, to, status), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetMyBookings(
		ISender mediator,
		CancellationToken ct,
		[AsParameters] DateRangeRequest range)
	{
		var (from, to) = range.Parse();
		var result = await mediator.Send(new List.MyBookingsQuery(from, to, Completed: false), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> GetMyHistory(
		ISender mediator,
		CancellationToken ct,
		[AsParameters] DateRangeRequest range)
	{
		var (from, to) = range.Parse();
		var result = await mediator.Send(new List.MyBookingsQuery(from, to, Completed: true), ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> BookSession(
		ISender mediator,
		CancellationToken ct,
		[FromBody] SessionIdRequest request)
	{
		var result = await mediator.Send(new Book.Command { SessionId = request.SessionId.GetGuid() }, ct);
		return result.ToHttpResult();
	}

	private static async Task<IResult> CancelSession(
		ISender mediator,
		CancellationToken ct,
		[FromBody] SessionIdRequest request)
	{
		var result = await mediator.Send(new Cancel.Command { SessionId = request.SessionId.GetGuid() }, ct);
		return result.ToHttpResult();
	}
}
