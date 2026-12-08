using Microsoft.AspNetCore.Mvc;
using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddSingleton<Store>();
var app = builder.Build();
app.MapOpenApi();
app.MapGet("/", () => Results.Ok(new { name = "API Sentinel", description = "API monitoring and testing dashboard backend", status = "ready" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy", utc = DateTime.UtcNow }));
app.MapGet("/api/endpointchecks", (bool? isEnabled, Store store) => Results.Ok(store.All(isEnabled)));
app.MapGet("/api/endpointchecks/{id:int}", (int id, Store store) =>
    store.TryGet(id, out var item) ? Results.Ok(item) : Results.NotFound());
app.MapPost("/api/endpointchecks", ([FromBody] EndpointCheck item, Store store) =>
{
    if (!IsValid(item, out var error)) return Results.BadRequest(new { error });
    var created = store.Add(item);
    return Results.Created($"/api/endpointchecks/{created.Id}", created);
});
app.MapPut("/api/endpointchecks/{id:int}", (int id, [FromBody] EndpointCheck item, Store store) =>
{
    if (!IsValid(item, out var error)) return Results.BadRequest(new { error });
    return store.Update(id, item) ? Results.NoContent() : Results.NotFound();
});
app.MapDelete("/api/endpointchecks/{id:int}", (int id, Store store) =>
    store.Delete(id) ? Results.NoContent() : Results.NotFound());
app.Run();

static bool IsValid(EndpointCheck? item, out string error)
{
    if (item is null)
    {
        error = "A request body is required.";
        return false;
    }

    if (!Uri.TryCreate(item.Url, UriKind.Absolute, out var uri) ||
        uri.Scheme is not ("http" or "https"))
    {
        error = "Url must be an absolute HTTP or HTTPS URL.";
        return false;
    }

    if (item.ExpectedStatus is < 100 or > 599)
    {
        error = "ExpectedStatus must be between 100 and 599.";
        return false;
    }

    error = string.Empty;
    return true;
}

public sealed class Store
{
    private readonly ConcurrentDictionary<int, EndpointCheck> _items = new();
    private int _nextId;
    public IEnumerable<EndpointCheck> All(bool? isEnabled = null) =>
        _items.Values
            .Where(item => isEnabled is null || item.IsEnabled == isEnabled)
            .OrderBy(item => item.Id);
    public bool TryGet(int id, out EndpointCheck item) => _items.TryGetValue(id, out item!);
    public EndpointCheck Add(EndpointCheck item)
    {
        var created = item with { Id = Interlocked.Increment(ref _nextId), CreatedAt = DateTime.UtcNow };
        _items[created.Id] = created;
        return created;
    }
    public bool Update(int id, EndpointCheck item)
    {
        while (_items.TryGetValue(id, out var existing))
        {
            var updated = item with { Id = id, CreatedAt = existing.CreatedAt };
            if (_items.TryUpdate(id, updated, existing)) return true;
        }

        return false;
    }
    public bool Delete(int id) => _items.TryRemove(id, out _);
}

public record EndpointCheck(int Id, string Url, int ExpectedStatus, bool IsEnabled, DateTime CreatedAt);
