using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints.Requests;

internal sealed class FreeSessionsRequest : DateRangeRequest
{
	[FromQuery(Name = "mentorId")]
	public string? MentorId { get; init; }
}
