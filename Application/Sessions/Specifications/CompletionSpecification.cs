using Application.Core.Specifications;
using Domain.Entities;
using System.Linq.Expressions;

namespace Application.Sessions.Specifications;

public class CompletionSpecification(DateTimeOffset now, bool completed) : Specification<Session>
{
	public override Expression<Func<Session, bool>> ToExpression()
	{
		// Compare elapsed time so whole-day durations are independent of the database time zone.
		return completed
			? session => now - session.StartTime >= session.Duration
			: session => now - session.StartTime < session.Duration;
	}
}
