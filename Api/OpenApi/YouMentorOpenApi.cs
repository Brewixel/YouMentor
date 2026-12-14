using System.Globalization;
using System.Text.Json.Nodes;
using Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Api.OpenApi;

internal static class YouMentorOpenApi
{
	private const string KeycloakScheme = "Keycloak";
	private const string BearerScheme = "Bearer";
	private const string ApplicationJson = "application/json";

	internal static void Configure(OpenApiOptions options, IConfiguration configuration)
	{
		var issuer = configuration["Auth:Authority"]?.TrimEnd('/');
		var hasKeycloak = Uri.TryCreate(issuer, UriKind.Absolute, out _);

		options.AddDocumentTransformer((document, _, _) =>
		{
			document.Info.Title = "YouMentor API";
			document.Info.Description = """
				Create, find, book, and cancel mentorship sessions.

				## Try a booking

				1. Under **Authentication**, select **Authorize** to sign in with Keycloak. In the local Compose stack, use **mentor1** or **student1**. The demo password matches the username.
				2. As a mentor, create a future session and copy the UUID returned in the response.
				3. Open this reference in a private browser window and sign in as a student. Under **List free sessions**, supply a date range that includes the session's start time, then book it with that UUID.
				4. Return to the mentor's window to cancel the session. Choose **Bearer** if you already have a Keycloak access token.
				""";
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
							["startTime"] = clock.GetUtcNow().AddDays(1).ToString("O", CultureInfo.InvariantCulture),
							["duration"] = "00:30:00"
						}
					}
				};
			}

			return Task.CompletedTask;
		});

		options.AddSchemaTransformer((schema, context, _) =>
		{
			if (context.JsonTypeInfo.Type == typeof(SessionStatus))
			{
				schema.Description = string.Join(", ", Enum.GetValues<SessionStatus>()
					.Select(status => $"{(int)status} = {status}"));
			}

			return Task.CompletedTask;
		});
	}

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
