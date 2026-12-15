using System.Globalization;
using System.Text.RegularExpressions;

namespace Api.Endpoints.Requests;

internal static partial class RequestDuration
{
	internal const string Pattern = @"^-?([0-9]+\.)?[0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?$";
	internal const string Description = "Use hours, minutes, and seconds, e.g. 00:30:00.";

	public static bool IsValid(string? value) => value is not null
		&& DurationPattern().IsMatch(value)
		&& TimeSpan.TryParseExact(value, "c", CultureInfo.InvariantCulture, out _);

	public static TimeSpan Parse(string value) => TimeSpan.ParseExact(value, "c", CultureInfo.InvariantCulture);

	[GeneratedRegex(Pattern + @"\z")]
	private static partial Regex DurationPattern();
}
