using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Application.IntegrationTests.Infrastructure;

public abstract class PostgreSqlTestBase : IAsyncLifetime
{
	private PostgreSqlContainer? _container;

	protected string ConnectionString => _container!.GetConnectionString();

	public async Task InitializeAsync()
	{
		_container = new PostgreSqlBuilder("postgres:18-alpine").Build();
		await _container.StartAsync();

		await using var context = CreateMigrationContext();
		await context.Database.MigrateAsync();
	}

	public async Task DisposeAsync()
	{
		if (_container is not null)
			await _container.DisposeAsync();
	}

	protected abstract DbContext CreateMigrationContext();
}
