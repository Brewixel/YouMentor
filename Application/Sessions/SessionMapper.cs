using Domain.Entities;
using Riok.Mapperly.Abstractions;

namespace Application.Sessions;

[Mapper]
public partial class SessionMapper
{
	public partial IQueryable<SessionDto> ProjectToDto(IQueryable<Session> sessions);
}
