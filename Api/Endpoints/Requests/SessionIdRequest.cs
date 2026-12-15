using System.Text.Json;

namespace Api.Endpoints.Requests;

internal sealed class SessionIdRequest
{
	public JsonElement SessionId { get; init; }
}
