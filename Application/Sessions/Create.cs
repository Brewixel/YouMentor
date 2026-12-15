using Application.Interfaces;
using Domain.Entities;
using Domain.Results;
using MediatR;

namespace Application.Sessions;

public class Create
{
	public class Command : IRequest<Result<Guid>>
	{
		public required DateTimeOffset StartTime { get; init; }
		public required TimeSpan Duration { get; init; }
	}

	public class Handler(
		IAppDbContext context,
		ICurrentUser currentUser,
		TimeProvider timeProvider) : IRequestHandler<Command, Result<Guid>>
	{
		public async Task<Result<Guid>> Handle(Command request, CancellationToken ct)
		{
			var mentorId = currentUser.UserId;
			if (mentorId == null)
				return Result<Guid>.Unauthorized();

			var currentTime = timeProvider.GetUtcNow();
			var result = Session.Create(
				currentTime,
				mentorId.Value,
				request.StartTime,
				request.Duration
			);

			if (!result.IsSuccess)
				return result.Map(_ => Guid.Empty);

			Session session = result.Value!;

			context.Sessions.Add(session);
			await context.SaveChangesAsync(ct);

			return Result<Guid>.Success(session.Id);
		}
	}
}
