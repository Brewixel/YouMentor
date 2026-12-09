namespace Api.Workers;

public partial class OutboxWorker
{
	public enum ProcessingResult
	{
		Processed,
		NoMessages,
		MessageFailed,
		DependencyUnavailable
	}

	public readonly record struct ProcessingOutcome(
		ProcessingResult Result,
		TimeSpan? RetryAfter = null);
}
