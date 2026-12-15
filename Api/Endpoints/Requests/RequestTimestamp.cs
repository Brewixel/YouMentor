using System.Globalization;
using System.Text.RegularExpressions;

namespace Api.Endpoints.Requests;

internal static partial class RequestTimestamp
{
	internal const string Pattern = @"^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?(Z|[+-][0-9]{2}:[0-9]{2})$";
	internal const string Description = "Use a date and time with seconds and an offset, e.g. 2026-12-15T09:00:00Z.";

	private static readonly string[] Formats =
	[
		"yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
		"yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"
	];

	public static bool IsValid(string? value) => value is not null
		&& TimestampPattern().IsMatch(value)
		&& DateTimeOffset.TryParseExact(value, Formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _);

	public static DateTimeOffset Parse(string value) =>
		DateTimeOffset.ParseExact(value, Formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

	[GeneratedRegex(Pattern + @"\z")]
	private static partial Regex TimestampPattern();
}
