using Application.Core.Specifications;
using Domain.Entities;
using System.Linq.Expressions;

namespace Application.Sessions.Specifications;

public class ByStatusSpecification(params SessionStatus[] statuses) : Specification<Session>
{
	public override Expression<Func<Session, bool>> ToExpression()
	{
		return session => Enumerable.Contains(statuses, session.Status);
	}
}
