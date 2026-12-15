namespace Domain.Results;

public record ErrorInfo(ErrorType Type, string Message)
{
	public IReadOnlyDictionary<string, string[]>? ValidationErrors { get; init; }
}
