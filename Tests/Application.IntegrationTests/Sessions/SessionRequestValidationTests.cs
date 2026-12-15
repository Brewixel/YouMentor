using System.Text;
using System.Text.Json;
using Api.Endpoints;
using FluentAssertions;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Application.IntegrationTests.Sessions;

public class SessionRequestValidationTests
{
	[Theory]
	[InlineData("POST", "/api/sessions/book", "{}", "sessionId")]
	[InlineData("POST", "/api/sessions/book", "{\"sessionId\":\"00000000-0000-0000-0000-00000000000\"}", "sessionId")]
	[InlineData("POST", "/api/sessions/book", "{\"sessionId\":\"\"}", "sessionId")]
	[InlineData("POST", "/api/sessions/cancel", "{\"sessionId\":null}", "sessionId")]
	[InlineData("POST", "/api/sessions/cancel", "{\"sessionId\":123}", "sessionId")]
	[InlineData("POST", "/api/sessions/", "{\"duration\":123}", "startTime,duration")]
	[InlineData("GET", "/api/sessions/free?mentorId=invalid", null, "from,to,mentorId")]
	[InlineData("GET", "/api/sessions/my-schedule?status=invalid", null, "from,to,status")]
	[InlineData("GET", "/api/sessions/my-bookings?from=invalid", null, "from,to")]
	[InlineData("GET", "/api/sessions/history?to=invalid", null, "from,to")]
	public async Task InvalidInput_Should_ReturnFieldErrors(string method, string target, string? json, string expectedFields)
	{
		var builder = WebApplication.CreateSlimBuilder();
		builder.Services.AddProblemDetails();
		builder.Services.AddValidatorsFromAssembly(typeof(SessionsEndpoints).Assembly, includeInternalTypes: true);
		builder.Services.AddSingleton(new Mock<ISender>(MockBehavior.Strict).Object);
		await using var app = builder.Build();
		app.MapSessionsEndpoints();

		var url = target.Split('?', 2);
		var endpoint = ((IEndpointRouteBuilder)app).DataSources
			.SelectMany(source => source.Endpoints)
			.OfType<RouteEndpoint>()
			.Single(route => route.RoutePattern.RawText?.Trim('/') == url[0].Trim('/'));

		await using var scope = app.Services.CreateAsyncScope();
		await using var responseBody = new MemoryStream();
		await using var requestBody = new MemoryStream(Encoding.UTF8.GetBytes(json ?? string.Empty));
		var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
		context.SetEndpoint(endpoint);
		context.Response.Body = responseBody;
		context.Request.Method = method;
		context.Request.Path = url[0];
		if (url.Length == 2)
			context.Request.QueryString = new QueryString($"?{url[1]}");
		if (json is not null)
		{
			context.Request.Body = requestBody;
			context.Request.ContentLength = requestBody.Length;
			context.Request.ContentType = "application/json";
			context.Features.Set(Mock.Of<IHttpRequestBodyDetectionFeature>(feature => feature.CanHaveBody));
		}

		await endpoint.RequestDelegate!(context);

		context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
		context.Response.ContentType.Should().Be("application/problem+json");
		responseBody.Position = 0;
		using var payload = await JsonDocument.ParseAsync(responseBody);
		var errors = payload.RootElement.GetProperty("errors").EnumerateObject();
		errors.Select(error => error.Name).Should().BeEquivalentTo(expectedFields.Split(','));
	}
}
