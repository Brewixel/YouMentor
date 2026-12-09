using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configuration;

public class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
	public void Configure(EntityTypeBuilder<OutboxMessage> builder)
	{
		builder.Property(x => x.Payload)
			.HasColumnType("jsonb")
			.IsRequired();
		builder.HasIndex(x => new { x.CreatedAt, x.Id })
			.HasFilter("sent_at IS NULL AND failed_at IS NULL");
	}
}
