using Application.Core.Specifications;
using Application.Interfaces;
using Application.Sessions.Specifications;
using Domain.Entities;
using Domain.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Application.Sessions;

public class List
{
	public record FreeQuery(DateTimeOffset From, DateTimeOffset To, Guid? MentorId = null)
		: IRequest<Result<List<SessionDto>>>;

	public record MyScheduleQuery(DateTimeOffset From, DateTimeOffset To, SessionStatus? Status)
		: IRequest<Result<List<SessionDto>>>;

	public record MyBookingsQuery(DateTimeOffset From, DateTimeOffset To, bool Completed)
		: IRequest<Result<List<SessionDto>>>;

	public class Handler(IAppDbContext context, SessionMapper mapper, ICurrentUser currentUser, TimeProvider timeProvider)
		: IRequestHandler<FreeQuery, Result<List<SessionDto>>>,
			IRequestHandler<MyScheduleQuery, Result<List<SessionDto>>>,
			IRequestHandler<MyBookingsQuery, Result<List<SessionDto>>>
	{
		public Task<Result<List<SessionDto>>> Handle(FreeQuery request, CancellationToken ct)
		{
			var spec = new ByStatusSpecification(SessionStatus.Free)
				.And(new FutureSpecification(timeProvider.GetUtcNow()));
			if (request.MentorId is Guid mentorId)
				spec = spec.And(new ByMentorSpecification(mentorId));

			return ListAsync(request.From, request.To, spec, ct);
		}

		public async Task<Result<List<SessionDto>>> Handle(MyScheduleQuery request, CancellationToken ct)
		{
			if (currentUser.UserId is not Guid mentorId)
				return Result<List<SessionDto>>.Unauthorized();

			Specification<Session> spec = new ByMentorSpecification(mentorId);
			if (request.Status is SessionStatus status)
			{
				if (!Enum.IsDefined(status))
					return Result<List<SessionDto>>.Validation("Invalid session status.");

				spec = spec.And(new ByStatusSpecification(status));
			}

			return await ListAsync(request.From, request.To, spec, ct);
		}

		public async Task<Result<List<SessionDto>>> Handle(MyBookingsQuery request, CancellationToken ct)
		{
			if (currentUser.UserId is not Guid studentId)
				return Result<List<SessionDto>>.Unauthorized();

			var spec = new ByStudentSpecification(studentId)
				.And(new ByStatusSpecification(SessionStatus.Booked, SessionStatus.Canceled))
				.And(new CompletionSpecification(timeProvider.GetUtcNow(), request.Completed));
			return await ListAsync(request.From, request.To, spec, ct);
		}

		private async Task<Result<List<SessionDto>>> ListAsync(
			DateTimeOffset from, DateTimeOffset to, Specification<Session> spec, CancellationToken ct)
		{
			if (from >= to)
				return Result<List<SessionDto>>.Validation("'from' must be earlier than 'to'.");

			var sessions = context.Sessions
				.AsNoTracking()
				.Where(spec.And(new DateRangeSpecification(from, to)))
				.OrderBy(session => session.StartTime);
			var result = await mapper.ProjectToDto(sessions).ToListAsync(ct);

			return Result<List<SessionDto>>.Success(result);
		}
	}
}
