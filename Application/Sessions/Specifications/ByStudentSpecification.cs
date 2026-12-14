using Application.Core.Specifications;
using Domain.Entities;
using System.Linq.Expressions;

namespace Application.Sessions.Specifications;

public class ByStudentSpecification(Guid studentId) : Specification<Session>
{
	public override Expression<Func<Session, bool>> ToExpression()
	{
		return session => session.StudentId == studentId;
	}
}
