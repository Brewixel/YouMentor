using System.Globalization;
using System.Text.Json.Nodes;
using Api.Endpoints.Requests;
using Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Api.OpenApi;

internal static class YouMentorOpenApi
{
	private const string KeycloakScheme = "Keycloak";
	private const string BearerScheme = "Bearer";
	private const string ApplicationJson = "application/json";
	private const string ProblemJson = "application/problem+json";
	private const string DurationExample = "00:30:00";
	private const string SessionIdExample = "8c5838f2-1910-427c-a633-9de7e4b92f18";
	private const string TimestampDescription = "Include seconds and an offset, e.g. `Z` or `+04:00`.";

	internal static void Configure(OpenApiOptions options, IConfiguration configuration)
	{
		var issuer = configuration["Auth:Authority"]?.TrimEnd('/');
		var hasKeycloak = Uri.TryCreate(issuer, UriKind.Absolute, out _);

		options.AddDocumentTransformer((document, _, _) =>
		{
			document.Info.Title = "YouMentor API";
			document.Info.Description = "Manage mentorship sessions. Local demo accounts are `mentor1` and `student1`. Each password matches the username.";
			document.Components ??= new OpenApiComponents();
			var schemes = document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
			schemes[BearerScheme] = new OpenApiSecurityScheme
			{
				Type = SecuritySchemeType.Http,
				Scheme = "bearer",
				BearerFormat = "JWT",
				Description = "Paste a Keycloak access token."
			};

			if (hasKeycloak)
			{
				schemes[KeycloakScheme] = new OpenApiSecurityScheme
				{
					Type = SecuritySchemeType.OAuth2,
					Description = "Sign in as a mentor or student using authorization code with PKCE.",
					Flows = new OpenApiOAuthFlows
					{
						AuthorizationCode = new OpenApiOAuthFlow
						{
							AuthorizationUrl = new Uri($"{issuer}/protocol/openid-connect/auth"),
							TokenUrl = new Uri($"{issuer}/protocol/openid-connect/token"),
							Scopes = new Dictionary<string, string> { ["openid"] = "Sign in with Keycloak" }
						}
					}
				};
			}

			return Task.CompletedTask;
		});

		options.AddOperationTransformer((operation, context, _) =>
		{
			var metadata = context.Description.ActionDescriptor.EndpointMetadata;
			var authorization = metadata.OfType<IAuthorizeData>().ToArray();
			if (authorization.Length > 0 && !metadata.OfType<IAllowAnonymous>().Any())
			{
				operation.Security =
				[
					new OpenApiSecurityRequirement
					{
						[new OpenApiSecuritySchemeReference(BearerScheme, context.Document)] = []
					}
				];
				if (hasKeycloak)
				{
					operation.Security.Insert(0, new OpenApiSecurityRequirement
					{
						[new OpenApiSecuritySchemeReference(KeycloakScheme, context.Document)] = []
					});
				}

				operation.Responses ??= new OpenApiResponses();
				operation.Responses["401"] = new OpenApiResponse
				{
					Description = "A valid Keycloak access token is required."
				};

				if (authorization.Any(rule => !string.IsNullOrEmpty(rule.Policy) || !string.IsNullOrEmpty(rule.Roles)))
				{
					operation.Responses["403"] = new OpenApiResponse
					{
						Description = "The signed-in user lacks the required role or does not own the session."
					};
				}
			}

			if (operation.OperationId == "CreateSession"
				&& operation.RequestBody?.Content?.TryGetValue(ApplicationJson, out var body) == true)
			{
				var clock = context.ApplicationServices.GetRequiredService<TimeProvider>();
				body.Examples = new Dictionary<string, IOpenApiExample>
				{
					["futureSession"] = new OpenApiExample
					{
						Summary = "A 30-minute session tomorrow",
						Value = new JsonObject
						{
							["startTime"] = FormatUtcTimestamp(clock.GetUtcNow().AddDays(1).UtcDateTime),
							["duration"] = DurationExample
						}
					}
				};
			}

			return Task.CompletedTask;
		});

		options.AddSchemaTransformer((schema, context, _) =>
		{
			if (context.JsonTypeInfo.Type == typeof(CreateSessionRequest))
			{
				var clock = context.ApplicationServices.GetRequiredService<TimeProvider>();
				schema.Properties = new Dictionary<string, IOpenApiSchema>
				{
					["startTime"] = new OpenApiSchema
					{
						Type = JsonSchemaType.String,
						Format = "date-time",
						Description = $"Future start time. {TimestampDescription}",
						Example = JsonValue.Create(FormatUtcTimestamp(clock.GetUtcNow().AddDays(1).UtcDateTime))
					},
					["duration"] = new OpenApiSchema
					{
						Type = JsonSchemaType.String,
						Description = "Positive duration in `hh:mm:ss`. Optional days and fractions, e.g. `1.02:00:00.5`.",
						Example = JsonValue.Create(DurationExample)
					}
				};
				schema.Required = schema.Properties.Keys.ToHashSet();
			}
			else if (context.JsonTypeInfo.Type == typeof(SessionIdRequest))
			{
				schema.Properties = new Dictionary<string, IOpenApiSchema>
				{
					["sessionId"] = new OpenApiSchema
					{
						Type = JsonSchemaType.String,
						Format = "uuid",
						Description = "ID from session creation or a session list.",
						Example = JsonValue.Create(SessionIdExample)
					}
				};
				schema.Required = schema.Properties.Keys.ToHashSet();
			}
			else if (context.JsonTypeInfo.Type == typeof(SessionStatus))
			{
				schema.Description = string.Join(", ", Enum.GetValues<SessionStatus>()
					.Select(status => $"{(int)status} = {status}"));
			}

			return Task.CompletedTask;
		});
	}

	internal static Task DescribeDateRange(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
	{
		var clock = context.ApplicationServices.GetRequiredService<TimeProvider>();
		var today = clock.GetUtcNow().UtcDateTime.Date;

		foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
		{
			if (parameter.In != ParameterLocation.Query)
				continue;

			if (parameter.Name is "from" or "to")
			{
				var isStart = parameter.Name == "from";
				var example = FormatUtcTimestamp(isStart ? today : today.AddDays(7));
				parameter.Description = isStart
					? $"Inclusive start, e.g. `{example}`."
					: $"Exclusive end after `from`, e.g. `{example}`.";
				parameter.Required = true;
				parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "date-time" };
				parameter.Example = JsonValue.Create(example);
			}
			else if (parameter.Name == "mentorId")
			{
				parameter.Description = "Mentor UUID, e.g. `271878b5-d674-48c8-b9f2-32de2ede35ab`.";
				parameter.Required = false;
				parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" };
			}
			else if (parameter.Name == "status")
			{
				parameter.Description = "`Free` (`0`), `Booked` (`1`), or `Canceled` (`2`). Example `status=Booked`.";
				parameter.Required = false;
				parameter.Schema = new OpenApiSchema { Type = JsonSchemaType.String };
			}
		}

		return Task.CompletedTask;
	}

	internal static async Task DescribeValidationErrors(
		OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
	{
		if (operation.Responses?.TryGetValue("400", out var response) != true || response is not OpenApiResponse badRequest)
			return;

		var fieldErrors = await context.GetOrCreateSchemaAsync(typeof(HttpValidationProblemDetails), null, ct);
		var bindingError = await context.GetOrCreateSchemaAsync(typeof(ProblemDetails), null, ct);

		badRequest.Description = "Unreadable request or invalid fields. Field messages appear in `errors`.";
		badRequest.Content ??= new Dictionary<string, OpenApiMediaType>();
		badRequest.Content[ProblemJson] = new OpenApiMediaType
		{
			Schema = new OpenApiSchema { AnyOf = [fieldErrors, bindingError] }
		};
	}

	private static string FormatUtcTimestamp(DateTime utcTime) =>
		utcTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

	internal static void ConfigureScalar(ScalarOptions options, IConfiguration configuration)
	{
		options.WithTitle("YouMentor API")
			.ExpandAllTags()
			.WithDefaultHttpClient(ScalarTarget.Shell, ScalarClient.Curl);

		if (Uri.TryCreate(configuration["Auth:Authority"], UriKind.Absolute, out _))
		{
			options.AddPreferredSecuritySchemes([KeycloakScheme])
				.AddAuthorizationCodeFlow(KeycloakScheme, flow =>
				{
					flow.ClientId = configuration["Auth:ClientId"] ?? "youmentor-api";
					flow.Pkce = Pkce.Sha256;
					flow.SelectedScopes = ["openid"];
					flow.AddQueryParameter("prompt", "login");
				});
		}
	}
}
