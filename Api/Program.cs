using Api.Auth;
using Api.Endpoints;
using Api.Endpoints.Requests;
using Api.ExceptionHandling;
using Api.Middlewares;
using Api.OpenApi;
using Api.Workers;
using Application.Behaviors;
using Application.Core;
using Application.Interfaces;
using Application.Services;
using Application.Sessions;
using FluentValidation;
using Infrastructure.Messaging;
using Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;
using Scalar.AspNetCore;

internal class Program
{
	private static async Task Main(string[] args)
	{
		var migrateOnly = args.Contains("--migrate", StringComparer.Ordinal);
		if (migrateOnly)
			args = args.Where(arg => arg != "--migrate").ToArray();

		var builder = WebApplication.CreateBuilder(args);

		var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
		builder.Services.AddDbContext<AppDbContext>(options =>
			options.UseNpgsql(connectionString)
				.UseSnakeCaseNamingConvention());

		if (migrateOnly)
		{
			await using var migrationApp = builder.Build();
			await using var scope = migrationApp.Services.CreateAsyncScope();
			var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
			await db.Database.MigrateAsync();
			return;
		}

		builder.Services.AddScoped<IAppDbContext>(provider =>
			provider.GetRequiredService<AppDbContext>());

		builder.Services.AddSingleton<SessionMapper>();

		builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

		builder.Services.AddOpenApi(options => YouMentorOpenApi.Configure(options, builder.Configuration));

		builder.Services.AddValidatorsFromAssembly(typeof(Book).Assembly);
		builder.Services.AddValidatorsFromAssemblyContaining<SessionIdRequestValidator>(includeInternalTypes: true);
		builder.Services.AddMediatR(cfg =>
		{
			cfg.RegisterServicesFromAssembly(typeof(IAppDbContext).Assembly);
			cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
		});

		builder.Services.Configure<RouteHandlerOptions>(options =>
		{
			options.ThrowOnBadRequest = false;
		});
		builder.Services.AddProblemDetails();
		builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

		builder.Services
			.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
			.AddJwtBearer(options =>
			{
				options.Authority = builder.Configuration["Auth:Authority"];
				options.MetadataAddress = builder.Configuration["Auth:MetadataAddress"] ?? string.Empty;
				options.Audience = builder.Configuration["Auth:Audience"];

				options.TokenValidationParameters = new TokenValidationParameters
				{
					ValidateIssuer = true,
					ValidateAudience = true,
					ValidateLifetime = true,
					ValidateIssuerSigningKey = true,
					ClockSkew = TimeSpan.FromSeconds(30),
					RoleClaimType = "roles",
				};

				options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
				options.MapInboundClaims = false;
		});

		builder.Services.AddAuthorization(options =>
		{
			options.AddPolicy(Policies.MentorOnly, p => p.RequireRole("mentor"));
			options.AddPolicy(Policies.StudentOnly, p => p.RequireRole("student"));
		});
		builder.Services.AddHttpContextAccessor();
		builder.Services.AddScoped<ICurrentUser, CurrentUser>();

		builder.Services.AddResiliencePipeline(
			Consts.Pipelines.DatabaseConcurrency.Name,
			pipelineBuilder => pipelineBuilder.AddDatabaseConcurrencyRetry(
				Consts.Pipelines.DatabaseConcurrency.DelayMilliseconds)
		);

		builder.Services.AddResiliencePipeline(Consts.Pipelines.OutboxSend.Name, pipeline =>
		{
			pipeline.AddRetry(new RetryStrategyOptions()
			{
				MaxRetryAttempts = Consts.Pipelines.OutboxSend.MaxRetryAttempts,
				Delay = TimeSpan.FromMilliseconds(Consts.Pipelines.OutboxSend.RetryDelayMilliseconds),
				BackoffType = DelayBackoffType.Exponential,
				UseJitter = true,
				ShouldHandle = new PredicateBuilder()
					.Handle<TimeoutRejectedException>(),
			});
			pipeline.AddCircuitBreaker(new CircuitBreakerStrategyOptions()
			{
				MinimumThroughput = Consts.Pipelines.OutboxSend.MinimumThroughput,
				FailureRatio = Consts.Pipelines.OutboxSend.FailureRatio,
				SamplingDuration = TimeSpan.FromSeconds(Consts.Pipelines.OutboxSend.SamplingDuration),
				BreakDuration = TimeSpan.FromSeconds(Consts.Pipelines.OutboxSend.BreakDuration)
			});
			pipeline.AddTimeout(TimeSpan.FromSeconds(Consts.Pipelines.OutboxSend.TimeoutSeconds));
		});

		builder.Services.AddMessaging(builder.Configuration);
		builder.Services.AddHostedService<OutboxWorker>();

		var app = builder.Build();

		if (app.Environment.IsDevelopment())
		{
			app.UseRequestTiming();
		}

		app.UseExceptionHandler();
		app.UseStatusCodePages();

		app.UseAuthentication();
		app.UseAuthorization();

		if (app.Environment.IsDevelopment())
		{
			app.MapOpenApi();
			app.MapScalarApiReference(options => YouMentorOpenApi.ConfigureScalar(options, app.Configuration));
		}

		app.MapSessionsEndpoints();

		await app.RunAsync();
	}
}
