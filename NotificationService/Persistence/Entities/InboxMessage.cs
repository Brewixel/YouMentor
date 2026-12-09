using Contracts;

namespace NotificationService.Persistence.Entities;

public class InboxMessage
{
	public Guid NotificationId { get; init; }
	public string Source { get; init; } = null!;
	public DateTimeOffset ReceivedAt { get; init; }

	private InboxMessage() { }

	public InboxMessage(DateTimeOffset receivedAt, SendNotification notification)
	{
		ReceivedAt = receivedAt;
		NotificationId = notification.NotificationId;
		Source = notification.Source;
	}
}
