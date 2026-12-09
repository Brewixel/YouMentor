namespace Application.Core;

public static class Consts
{
	public static class Pipelines
	{
		public static class DatabaseConcurrency
		{
			public const string Name = "database-concurrency";
			public const int MaxRetryAttempts = 2;
			public const int DelayMilliseconds = 25;
		}
		public static class OutboxSend
		{
			public const string Name = "outbox-send";
			public const int TimeoutSeconds = 5;
			public const int RetryDelayMilliseconds = 500;
			public const int MaxRetryAttempts = 2;
			public const int MinimumThroughput = 2;
			public const double FailureRatio = 0.8;
			public const double SamplingDuration = 20;
			public const double BreakDuration = 30;
		}
	}

	public static class Notifications
	{
		public const string Source = "youmentor";

		public static class Channels
		{
			public const string InApp = "in-app";
			public const string Email = "email";
			public const string Whatsapp = "whatsapp";
		}
	}
}
