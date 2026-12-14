using Application.Core.Specifications;
using Domain.Entities;
using System.Linq.Expressions;

namespace Application.Sessions.Specifications;

public class DateRangeSpecification(DateTimeOffset from, DateTimeOffset to) : Specification<Session>
{
	public override Expression<Func<Session, bool>> ToExpression()
	{
		var fromUtc = from.ToUniversalTime();
		var toUtc = to.ToUniversalTime();
		return session => session.StartTime >= fromUtc && session.StartTime < toUtc;
	}
}
