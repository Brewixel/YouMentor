using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Extensions;

internal static class ValidationProblemExtensions
{
	internal static ValidationProblem ToValidationProblem(this IEnumerable<KeyValuePair<string, string[]>> errors)
	{
		var apiErrors = errors
			.GroupBy(error => ToApiFieldName(error.Key))
			.ToDictionary(group => group.Key, group => group.SelectMany(error => error.Value).ToArray());

		return TypedResults.ValidationProblem(apiErrors);
	}

	private static string ToApiFieldName(string fieldName) =>
		string.Join('.', fieldName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
