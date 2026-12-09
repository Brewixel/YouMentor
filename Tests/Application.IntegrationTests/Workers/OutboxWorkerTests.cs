using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Text.Json;
using Api.Workers;
using Application.IntegrationTests.Infrastructure;
using Application.Interfaces;
using Application.Signals;
using Contracts;
using Domain.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace Application.IntegrationTests.Workers;

public class OutboxWorkerTests : IntegrationTestBase
{
	private const int MaxWorkers = 8;

	[Fact]
	public async Task Should_SendPendingNotification_And_SkipItOnNextCycle()
	{
		var notification = CreateNotification();
		var first = CreateMessage(notification);
		var nextNotification = CreateNotification();
		var next = CreateMessage(nextNotification);
		var sender = new RecordingSender();
		await SaveMessagesAsync([first]);

		await RunWorkerAsync(sender, async (signal, ct) =>
		{
			await WaitForOutboxAsync(message => message.Id == first.Id && message.SentAt == DefaultTime, 1, ct);
			signal.Notify();
			using var cyclePoll = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
			while (signal.Reader.Count != 0)
				await cyclePoll.WaitForNextTickAsync(ct);

			await SaveMessagesAsync([next], ct);
			signal.Notify();
			await WaitForOutboxAsync(message => message.Id == next.Id && message.SentAt == DefaultTime, 1, ct);
		});

		sender.Attempts.Should().Equal(notification, nextNotification);
	}

	[Fact]
	public async Task Should_KeepMessagePending_And_RetryWithOriginalIdentity_When_SenderRecovers()
	{
		var notification = CreateNotification();
		var message = CreateMessage(notification);
		var recovering = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var attempts = 0;
		var sender = new RecordingSender(async (_, ct) =>
		{
			switch (Interlocked.Increment(ref attempts))
			{
				case 1:
					throw new TimeoutRejectedException("Simulated send timeout");
				case 2:
					throw new InvalidOperationException("Sender is unavailable");
				default:
					recovering.TrySetResult();
					await release.Task.WaitAsync(ct);
					break;
			}
		});
		var pipeline = new ResiliencePipelineBuilder()
			.AddRetry(new RetryStrategyOptions
			{
				ShouldHandle = new PredicateBuilder().Handle<TimeoutRejectedException>(),
				MaxRetryAttempts = 1,
				Delay = TimeSpan.Zero
			})
			.Build();
		await SaveMessagesAsync([message]);

		await RunWorkerAsync(sender, async (_, ct) =>
		{
			await recovering.Task.WaitAsync(ct);
			await using var context = BuildContext();
			var pending = await context.OutboxMessages.AsNoTracking().SingleAsync(ct);
			pending.SentAt.Should().BeNull();
			pending.FailedAt.Should().BeNull();
			pending.Error.Should().BeNull();

			release.SetResult();
			await WaitForOutboxAsync(row => row.Id == message.Id && row.SentAt != null, 1, ct);
		}, pipeline, TimeProvider.System);

		sender.Attempts.Should().Equal(notification, notification, notification);
	}

	[Theory]
	[InlineData("""{"NotificationId":42}""")]
	[InlineData("{}")]
	[InlineData("""
		{
			"NotificationId":"00000000-0000-0000-0000-000000000001",
			"Source":null,
			"RecipientId":"00000000-0000-0000-0000-000000000002",
			"Channel":"in-app",
			"Body":"Session booked",
			"CreatedAt":"2026-07-20T10:00:00Z"
		}
		""")]
	public async Task Should_MarkIncompatiblePayloadFailed_And_SendNextNotification(string payload)
	{
		var invalid = new OutboxMessage
		{
			Id = Guid.NewGuid(),
			CreatedAt = DefaultTime.AddMinutes(-1),
			Payload = payload
		};
		var notification = CreateNotification();
		var valid = CreateMessage(notification);
		var sender = new RecordingSender();
		await SaveMessagesAsync([invalid, valid]);

		await RunWorkerAsync(sender, async (_, ct) =>
		{
			await WaitForOutboxAsync(
				row => row.Id == invalid.Id && (row.FailedAt != null || row.SentAt != null), 1, ct);
			await WaitForOutboxAsync(row => row.Id == valid.Id && row.SentAt == DefaultTime, 1, ct);
		});

		sender.Attempts.Should().Equal(notification);
		await using var context = BuildContext();
		var failed = await context.OutboxMessages.SingleAsync(row => row.Id == invalid.Id);
		failed.SentAt.Should().BeNull();
		failed.FailedAt.Should().Be(DefaultTime);
		failed.Error.Should().NotBeNullOrWhiteSpace();
	}

	[Fact]
	public async Task Should_ProcessMessagesConcurrently_WithoutDuplicateClaimsOrExceedingWorkerLimit()
	{
		var notifications = Enumerable.Range(0, MaxWorkers * 2).Select(_ => CreateNotification()).ToArray();
		var messages = notifications.Select(CreateMessage).ToArray();
		var fullCapacity = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var exceededCapacity = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var activeSends = 0;
		var sender = new RecordingSender(async (_, ct) =>
		{
			var active = Interlocked.Increment(ref activeSends);
			if (active == MaxWorkers)
				fullCapacity.TrySetResult();
			if (active > MaxWorkers)
				exceededCapacity.TrySetResult();

			try
			{
				await release.Task.WaitAsync(ct);
			}
			finally
			{
				Interlocked.Decrement(ref activeSends);
			}
		});
		await SaveMessagesAsync(messages);

		await RunWorkerAsync(sender, async (_, ct) =>
		{
			await fullCapacity.Task.WaitAsync(ct);
			sender.Attempts.Select(message => message.NotificationId).Should().OnlyHaveUniqueItems();
			release.SetResult();
			await WaitForOutboxAsync(row => row.SentAt == DefaultTime, messages.Length, ct);
		});

		exceededCapacity.Task.IsCompleted.Should().BeFalse();
		sender.Attempts.Should().BeEquivalentTo(notifications);
	}

	private async Task RunWorkerAsync(
		RecordingSender sender,
		Func<OutboxSignal, CancellationToken, Task> verify,
		ResiliencePipeline? pipeline = null,
		TimeProvider? timeProvider = null)
	{
		await using var services = new ServiceCollection()
			.AddScoped<IAppDbContext>(_ => BuildContext())
			.AddSingleton<INotificationSender>(sender)
			.BuildServiceProvider();
		var signal = new OutboxSignal();
		using var worker = new OutboxWorker(
			signal,
			services.GetRequiredService<IServiceScopeFactory>(),
			timeProvider ?? GetTimeProvider(),
			NullLogger<OutboxWorker>.Instance,
			pipeline ?? ResiliencePipeline.Empty);
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
		await worker.StartAsync(timeout.Token);
		try
		{
			await verify(signal, timeout.Token);
		}
		finally
		{
			using var stopTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
			await worker.StopAsync(stopTimeout.Token);
		}
	}

	private async Task SaveMessagesAsync(OutboxMessage[] messages, CancellationToken cancellationToken = default)
	{
		await using var context = BuildContext();
		context.OutboxMessages.AddRange(messages);
		await context.SaveChangesAsync(cancellationToken);
	}

	private async Task WaitForOutboxAsync(
		Expression<Func<OutboxMessage, bool>> predicate,
		int expectedCount,
		CancellationToken cancellationToken)
	{
		await using var context = BuildContext();
		using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(25));
		while (await context.OutboxMessages.CountAsync(predicate, cancellationToken) != expectedCount)
			await timer.WaitForNextTickAsync(cancellationToken);
	}

	private static SendNotification CreateNotification() =>
		new(Guid.NewGuid(), "youmentor", Guid.NewGuid(), "in-app", "Session booked", DefaultTime);

	private static OutboxMessage CreateMessage(SendNotification notification) =>
		new()
		{
			Id = Guid.NewGuid(),
			CreatedAt = notification.CreatedAt,
			Payload = JsonSerializer.Serialize(notification)
		};

	private sealed class RecordingSender(Func<SendNotification, CancellationToken, Task>? send = null)
		: INotificationSender
	{
		public ConcurrentQueue<SendNotification> Attempts { get; } = new();

		public Task SendAsync(SendNotification notification, CancellationToken cancellationToken)
		{
			Attempts.Enqueue(notification);
			return send?.Invoke(notification, cancellationToken) ?? Task.CompletedTask;
		}
	}
}
