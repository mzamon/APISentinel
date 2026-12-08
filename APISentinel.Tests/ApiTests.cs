using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace APISentinel.Tests;

public sealed class ApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;
    public ApiTests(WebApplicationFactory<Program> factory) => _client = factory.CreateClient();

    [Fact]
    public async Task Health_endpoint_is_available()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Resource_can_be_created_and_retrieved()
    {
        var response = await _client.PostAsJsonAsync("/api/endpointchecks", new
        {
            url = "https://example.com/health",
            expectedStatus = 200,
            isEnabled = true
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var location = response.Headers.Location;
        Assert.NotNull(location);
        var read = await _client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
    }

    [Fact]
    public async Task Endpoint_checks_can_be_filtered_by_enabled_state()
    {
        const string enabledUrl = "https://enabled-filter.example/health";
        const string disabledUrl = "https://disabled-filter.example/health";

        var enabledResponse = await _client.PostAsJsonAsync("/api/endpointchecks", new
        {
            url = enabledUrl,
            expectedStatus = 200,
            isEnabled = true
        });
        var disabledResponse = await _client.PostAsJsonAsync("/api/endpointchecks", new
        {
            url = disabledUrl,
            expectedStatus = 200,
            isEnabled = false
        });
        Assert.Equal(HttpStatusCode.Created, enabledResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, disabledResponse.StatusCode);

        var enabledChecks = await _client.GetFromJsonAsync<List<EndpointCheck>>(
            "/api/endpointchecks?isEnabled=true");
        var disabledChecks = await _client.GetFromJsonAsync<List<EndpointCheck>>(
            "/api/endpointchecks?isEnabled=false");

        Assert.Contains(enabledChecks!, item => item.Url == enabledUrl);
        Assert.DoesNotContain(enabledChecks!, item => item.Url == disabledUrl);
        Assert.Contains(disabledChecks!, item => item.Url == disabledUrl);
        Assert.DoesNotContain(disabledChecks!, item => item.Url == enabledUrl);
    }

    [Fact]
    public async Task Resource_can_be_updated_and_deleted()
    {
        var createdResponse = await _client.PostAsJsonAsync("/api/endpointchecks", new
        {
            url = "https://lifecycle.example/health",
            expectedStatus = 200,
            isEnabled = true
        });
        var created = await createdResponse.Content.ReadFromJsonAsync<EndpointCheck>();
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        Assert.NotNull(created);

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/endpointchecks/{created.Id}",
            new
            {
                url = "https://lifecycle.example/status",
                expectedStatus = 204,
                isEnabled = false
            });
        Assert.Equal(HttpStatusCode.NoContent, updateResponse.StatusCode);

        var readResponse = await _client.GetAsync($"/api/endpointchecks/{created.Id}");
        var updated = await readResponse.Content.ReadFromJsonAsync<EndpointCheck>();
        Assert.Equal(HttpStatusCode.OK, readResponse.StatusCode);
        Assert.NotNull(updated);
        Assert.Equal(created.Id, updated.Id);
        Assert.Equal(created.CreatedAt, updated.CreatedAt);
        Assert.Equal("https://lifecycle.example/status", updated.Url);
        Assert.Equal(204, updated.ExpectedStatus);
        Assert.False(updated.IsEnabled);

        var deleteResponse = await _client.DeleteAsync($"/api/endpointchecks/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _client.GetAsync($"/api/endpointchecks/{created.Id}")).StatusCode);
    }

    [Theory]
    [InlineData("example.com", 200)]
    [InlineData("https://example.com/health", 99)]
    [InlineData("https://example.com/health", 600)]
    public async Task Invalid_resource_data_is_rejected(string url, int expectedStatus)
    {
        var response = await _client.PostAsJsonAsync("/api/endpointchecks", new
        {
            url,
            expectedStatus,
            isEnabled = true
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Missing_resource_returns_not_found()
    {
        var response = await _client.GetAsync("/api/endpointchecks/999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
