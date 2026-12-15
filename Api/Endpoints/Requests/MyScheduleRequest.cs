using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints.Requests;

internal sealed class MyScheduleRequest : DateRangeRequest
{
	[FromQuery(Name = "status")]
	public string? Status { get; init; }
}
