using Application.IntegrationTests.Infrastructure;
using Application.IntegrationTests.Interceptors;
using Contracts;
using FluentAssertions;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NotificationService.Consumers;
using NotificationService.Persistence;
using Npgsql;

namespace Application.IntegrationTests.Notifications;

public class SendNotificationConsumerTests : PostgreSqlTestBase
{
	private static readonly DateTimeOffset ReceivedAt = new(2026, 7, 20, 10, 0, 0, TimeSpan.Zero);

	[Fact]
	public async Task Should_SaveInboxAndHistory_When_NotificationIsReceived()
	{
		await using var services = BuildServices();
		var notification = CreateNotification();
		var transportId = Guid.NewGuid();

		await ConsumeAsync(services, notification, transportId);

		await AssertSingleDeliveryAsync(notification, transportId);
	}

	[Fact]
	public async Task Should_SkipDuplicate_When_TransportMessageIdIsDifferent()
	{
		await using var services = BuildServices();
		var notification = CreateNotification();
		var firstTransportId = Guid.NewGuid();

		await ConsumeAsync(services, notification, firstTransportId);
		await ConsumeAsync(services, notification, Guid.NewGuid());

		await AssertSingleDeliveryAsync(notification, firstTransportId);
	}

	[Fact]
	public async Task Should_SaveOneInboxAndHistory_When_DuplicatesArriveConcurrently()
	{
		using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
		var bothSaving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var arrivals = 0;
		await using var services = BuildServices(() => new ConcurrentChangeInterceptor(async ct =>
		{
			if (Interlocked.Increment(ref arrivals) == 2)
				bothSaving.SetResult();

			await bothSaving.Task.WaitAsync(ct);
		}));
		var notification = CreateNotification();
		var firstTransportId = Guid.NewGuid();
		var secondTransportId = Guid.NewGuid();

		await Task.WhenAll(
			ConsumeAsync(services, notification, firstTransportId, timeout.Token),
			ConsumeAsync(services, notification, secondTransportId, timeout.Token));

		await using var context = BuildContext();
		var history = (await context.NotificationHistory.ToListAsync()).Should().ContainSingle().Which;
		history.NotificationId.Should().Be(notification.NotificationId);
		history.Source.Should().Be(notification.Source);
		new Guid?[] { firstTransportId, secondTransportId }.Should().Contain(history.MessageId);
		var inbox = (await context.InboxMessages.ToListAsync()).Should().ContainSingle().Which;
		inbox.NotificationId.Should().Be(notification.NotificationId);
		inbox.Source.Should().Be(notification.Source);
	}

	[Fact]
	public async Task Should_SaveBothNotifications_When_SourcesAreDifferent()
	{
		await using var services = BuildServices();
		var notification = CreateNotification();
		var otherSource = notification with { Source = "another-service" };

		await ConsumeAsync(services, notification, Guid.NewGuid());
		await ConsumeAsync(services, otherSource, Guid.NewGuid());

		await using var context = BuildContext();
		var inbox = await context.InboxMessages.ToListAsync();
		inbox.Should().OnlyContain(message => message.NotificationId == notification.NotificationId);
		inbox.Select(message => message.Source).Should().BeEquivalentTo([notification.Source, otherSource.Source]);
		var history = await context.NotificationHistory.ToListAsync();
		history.Should().OnlyContain(message => message.NotificationId == notification.NotificationId);
		history.Select(message => message.Source).Should().BeEquivalentTo([notification.Source, otherSource.Source]);
	}

	[Fact]
	public async Task Should_RollBackInboxAndHistory_When_HistoryConstraintFailsAtCommit()
	{
		await using var context = BuildContext();
		await context.Database.ExecuteSqlRawAsync("""
			CREATE FUNCTION reject_history() RETURNS trigger LANGUAGE plpgsql AS $$
			BEGIN
				IF EXISTS (
					SELECT 1 FROM "Inbox"
					WHERE "NotificationId" = NEW."NotificationId" AND "Source" = NEW."Source"
				) THEN
					RAISE check_violation USING CONSTRAINT = 'test_history_rejected';
				END IF;
				RETURN NEW;
			END;
			$$;
			CREATE CONSTRAINT TRIGGER reject_history
			AFTER INSERT ON "History" DEFERRABLE INITIALLY DEFERRED
			FOR EACH ROW EXECUTE FUNCTION reject_history();
			""");
		await using var services = BuildServices();

		var consume = () => ConsumeAsync(services, CreateNotification(), Guid.NewGuid());

		var failure = await consume.Should().ThrowAsync<Exception>();
		var postgresError = failure.Which.GetBaseException().Should().BeOfType<PostgresException>().Which;
		postgresError.SqlState.Should().Be(PostgresErrorCodes.CheckViolation);
		postgresError.ConstraintName.Should().Be("test_history_rejected");
		(await context.InboxMessages.AnyAsync()).Should().BeFalse();
		(await context.NotificationHistory.AnyAsync()).Should().BeFalse();
	}

	protected override DbContext CreateMigrationContext() => BuildContext();

	private AppDbContext BuildContext(params IInterceptor[] interceptors)
	{
		var options = new DbContextOptionsBuilder<AppDbContext>()
			.UseNpgsql(ConnectionString)
			.AddInterceptors(interceptors)
			.Options;
		return new AppDbContext(options);
	}

	private ServiceProvider BuildServices(Func<IInterceptor>? createInterceptor = null)
	{
		return new ServiceCollection()
			.AddLogging()
			.AddSingleton<TimeProvider>(new FakeTimeProvider(ReceivedAt))
			.AddScoped(_ => createInterceptor is null ? BuildContext() : BuildContext(createInterceptor()))
			.AddScoped<SendNotificationConsumer>()
			.BuildServiceProvider();
	}

	private static async Task ConsumeAsync(
		ServiceProvider services,
		SendNotification notification,
		Guid transportId,
		CancellationToken cancellationToken = default)
	{
		var messageContext = new Mock<ConsumeContext<SendNotification>>();
		messageContext.SetupGet(context => context.Message).Returns(notification);
		messageContext.SetupGet(context => context.MessageId).Returns(transportId);
		messageContext.SetupGet(context => context.CancellationToken).Returns(cancellationToken);
		await using var scope = services.CreateAsyncScope();
		await scope.ServiceProvider.GetRequiredService<SendNotificationConsumer>().Consume(messageContext.Object);
	}

	private async Task AssertSingleDeliveryAsync(SendNotification notification, Guid transportId)
	{
		await using var context = BuildContext();
		var inbox = (await context.InboxMessages.ToListAsync()).Should().ContainSingle().Which;
		inbox.NotificationId.Should().Be(notification.NotificationId);
		inbox.Source.Should().Be(notification.Source);
		inbox.ReceivedAt.Should().Be(ReceivedAt);

		var history = (await context.NotificationHistory.ToListAsync()).Should().ContainSingle().Which;
		history.Id.Should().NotBeEmpty();
		history.MessageId.Should().Be(transportId);
		history.NotificationId.Should().Be(notification.NotificationId);
		history.Source.Should().Be(notification.Source);
		history.RecipientId.Should().Be(notification.RecipientId);
		history.Channel.Should().Be(notification.Channel);
		history.Body.Should().Be(notification.Body);
		history.CreatedAt.Should().Be(notification.CreatedAt);
		history.ReceivedAt.Should().Be(ReceivedAt);
	}

	private static SendNotification CreateNotification() =>
		new(Guid.NewGuid(), "youmentor", Guid.NewGuid(), "in-app", "Session booked", ReceivedAt.AddMinutes(-1));
}
