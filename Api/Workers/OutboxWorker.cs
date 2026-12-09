using System.Text.Json;
using Application.Core;
using Application.Interfaces;
using Application.Signals;
using Contracts;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Polly;
using Polly.CircuitBreaker;

namespace Api.Workers;

public partial class OutboxWorker(
		OutboxSignal signal,
		IServiceScopeFactory scopeFactory,
		TimeProvider timeProvider,
		ILogger<OutboxWorker> logger,
		[FromKeyedServices(Consts.Pipelines.OutboxSend.Name)] ResiliencePipeline sendPipeline
	) : BackgroundService
{
	private const int MaxWorkers = 8;
	private static readonly JsonSerializerOptions NotificationJsonOptions = new()
	{
		RespectRequiredConstructorParameters = true,
		RespectNullableAnnotations = true
	};

	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		TimeSpan? cooldown = null;

		while (!stoppingToken.IsCancellationRequested)
		{
			cooldown = await ProcessPendingMessagesAsync(stoppingToken);

			if (cooldown is { } delay)
			{
				await Task.Delay(delay, timeProvider, stoppingToken);
				continue;
			}

			using var waitCts =
				CancellationTokenSource.CreateLinkedTokenSource(
					stoppingToken);

			waitCts.CancelAfter(TimeSpan.FromSeconds(30));

			try
			{
				if (!await signal.Reader.WaitToReadAsync(waitCts.Token))
					break;

				while (signal.Reader.TryRead(out _))
				{ }
			}
			catch (OperationCanceledException)
				when (waitCts.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
			{ }
		}
	}

	private async Task<TimeSpan?> ProcessPendingMessagesAsync(
		CancellationToken ct)
	{
		var inProgress = new List<Task<ProcessingOutcome>>();

		try
		{
			FillAvailableSlots(inProgress, ct);

			TimeSpan? cooldown = null;
			while (inProgress.Count > 0)
			{
				var completed = await Task.WhenAny(inProgress);
				inProgress.Remove(completed);
				var outcome = await completed;

				if (outcome.Result == ProcessingResult.DependencyUnavailable)
				{
					var delay = outcome.RetryAfter ?? TimeSpan.FromSeconds(5);
					if (cooldown is null || delay > cooldown.Value)
					{
						cooldown = delay;
					}
				}

				if (outcome.Result is ProcessingResult.Processed
					    or ProcessingResult.MessageFailed
				    && cooldown is null
				    && !ct.IsCancellationRequested)
				{
					FillAvailableSlots(inProgress, ct);
				}
			}

			return cooldown;
		}
		finally
		{
			await Task.WhenAll(inProgress);
		}
	}

	private void FillAvailableSlots(List<Task<ProcessingOutcome>> inProgress, CancellationToken ct)
	{
		inProgress.AddRange(
			Enumerable.Range(0, MaxWorkers - inProgress.Count)
				.Select(_ => ProcessSingleMessageAsync(ct)));
	}

	private async Task<ProcessingOutcome> ProcessSingleMessageAsync(
		CancellationToken ct)
	{
		Guid? messageId = null;
		try
		{
			await using var scope = scopeFactory.CreateAsyncScope();
			var dbContext = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
			await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
			var message = await dbContext.OutboxMessages
				.FromSql($"""
					SELECT * FROM outbox_messages
					WHERE sent_at IS NULL
						AND failed_at IS NULL
					ORDER BY created_at, Id
					LIMIT 1
					FOR UPDATE SKIP LOCKED
				""")
				.FirstOrDefaultAsync(ct);

			if (message is null)
				return new(ProcessingResult.NoMessages);
			messageId = message.Id;

			if (!TryDeserialize(message.Id, message.Payload, out var notification, out var errorMessage))
			{
				MarkFailed(message, errorMessage!);
				await dbContext.SaveChangesAsync(ct);
				await transaction.CommitAsync(ct);
				return new ProcessingOutcome(ProcessingResult.MessageFailed);
			}

			var notificationSender = scope.ServiceProvider.GetRequiredService<INotificationSender>();

			await sendPipeline.ExecuteAsync(
				async sendToken => await notificationSender.SendAsync(notification!, sendToken),
				ct);

			message.SentAt = timeProvider.GetUtcNow();
			await dbContext.SaveChangesAsync(ct);
			await transaction.CommitAsync(ct);
			return new(ProcessingResult.Processed);
		}
		catch (OperationCanceledException)
			when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (BrokenCircuitException ex)
		{
			logger.LogWarning(
				"Circuit is open. Retry after {RetryAfter}",
				ex.RetryAfter);

			return new(ProcessingResult.DependencyUnavailable,
				ex.RetryAfter);
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Outbox processing failed. MessageId: {MessageId}", messageId);
			return new(ProcessingResult.DependencyUnavailable);
		}
	}

	private bool TryDeserialize(Guid messageId, string payload, out SendNotification? notification,
		out string? errorMessage)
	{
		notification = null;
		errorMessage = null;
		try
		{
			notification = JsonSerializer.Deserialize<SendNotification>(payload, NotificationJsonOptions);
			if (notification is null)
			{
				errorMessage = "Payload is null";
				logger.LogError("{ErrorMessage}. MessageId: {MessageId}",
					errorMessage, messageId);
				return false;
			}

			return true;
		}
		catch (JsonException ex)
		{
			errorMessage = "Payload serialization failed";
			logger.LogError(ex,
				"{ErrorMessage}. MessageId: {MessageId}",
				errorMessage, messageId);
			return false;
		}
	}

	private void MarkFailed(OutboxMessage outboxMessage, string errorMessage)
	{
		outboxMessage.Error = errorMessage;
		outboxMessage.FailedAt = timeProvider.GetUtcNow();
	}
}
