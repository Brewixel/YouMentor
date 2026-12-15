using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints.Requests;

internal class DateRangeRequest
{
	[FromQuery(Name = "from")]
	public string? From { get; init; }

	[FromQuery(Name = "to")]
	public string? To { get; init; }

	public (DateTimeOffset From, DateTimeOffset To) Parse() =>
		(RequestTimestamp.Parse(From!), RequestTimestamp.Parse(To!));
}
