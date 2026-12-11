using MassTransit;
using Microsoft.EntityFrameworkCore;
using NotificationService.Consumers;
using NotificationService.Persistence;

var migrateOnly = args.Contains("--migrate", StringComparer.Ordinal);
if (migrateOnly)
	args = args.Where(arg => arg != "--migrate").ToArray();

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<AppDbContext>(options =>
	options.UseNpgsql(connectionString));

if (migrateOnly)
{
	using var migrationHost = builder.Build();
	await using var scope = migrationHost.Services.CreateAsyncScope();
	var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
	await db.Database.MigrateAsync();
	return;
}

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<SendNotificationConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(
	        builder.Configuration["RabbitMq:Host"],
	        builder.Configuration["RabbitMq:VirtualHost"],
	        h =>
	        {
	            h.Username(builder.Configuration["RabbitMq:Username"]!);
	            h.Password(builder.Configuration["RabbitMq:Password"]!);
	        });

        cfg.ReceiveEndpoint("notification-service", e =>
        {
            e.ConfigureConsumer<SendNotificationConsumer>(context);
        });
    });
});

builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

await builder.Build().RunAsync();
