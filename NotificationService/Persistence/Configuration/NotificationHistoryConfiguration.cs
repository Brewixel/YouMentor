using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NotificationService.Persistence.Entities;

namespace NotificationService.Persistence.Configuration;

public class NotificationHistoryConfiguration : IEntityTypeConfiguration<NotificationHistory>
{
	public void Configure(EntityTypeBuilder<NotificationHistory> builder)
	{
		builder.ToTable("History");
		builder.Property(h => h.Source).HasMaxLength(50);
		builder.Property(h => h.Channel).HasMaxLength(50);
	}
}
