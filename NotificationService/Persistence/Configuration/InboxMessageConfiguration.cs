using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NotificationService.Persistence.Entities;

namespace NotificationService.Persistence.Configuration;

public class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
	public void Configure(EntityTypeBuilder<InboxMessage> builder)
	{
		builder.ToTable("Inbox");
		builder.HasKey(i => new { i.NotificationId, i.Source });
		builder.Property(i => i.Source).HasMaxLength(50);
	}
}
