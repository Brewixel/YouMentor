using System.Text.Json;

namespace Api.Endpoints.Requests;

internal sealed class CreateSessionRequest
{
	public JsonElement StartTime { get; init; }
	public JsonElement Duration { get; init; }
}
