using System.Text.Json;
using FluentValidation;

namespace Api.Endpoints.Requests;

internal static class JsonRequestRules
{
	internal static IRuleBuilderOptions<T, JsonElement> RequiredJsonString<T>(
		this IRuleBuilderInitial<T, JsonElement> rule,
		Func<JsonElement, bool> isValidFormat,
		string formatMessage) => rule
		.Cascade(CascadeMode.Stop)
		.Must(value => value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
		.WithMessage("This field is required.")
		.Must(value => value.ValueKind == JsonValueKind.String)
		.WithMessage("Enter a JSON string.")
		.Must(value => !string.IsNullOrWhiteSpace(value.GetString()))
		.WithMessage("This field is required.")
		.Must(isValidFormat)
		.WithMessage(formatMessage);
}
