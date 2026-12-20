using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;

namespace IdentityHub.Tests;

public sealed class OpenApiDocumentFixture : IAsyncLifetime
{
    public const string DocumentName = "v1";

    private readonly ApiTestFactory factory = new();

    public string Json { get; private set; } = string.Empty;

    public JsonObject Document { get; private set; } = new();

    public IReadOnlyList<ApiDescription> ApiDescriptions { get; private set; } = [];

    public static string SnapshotPath => Path.Combine(RepositoryRoot(), "docs", "openapi", "identityhub.v1.json");

    public async Task InitializeAsync()
    {
        var provider = factory.Services.GetRequiredService<ISwaggerProvider>();
        var document = provider.GetSwagger(DocumentName);
        var raw = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_0);

        Json = Canonical(raw);
        Document = JsonNode.Parse(Json)!.AsObject();
        ApiDescriptions = factory.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items
            .SelectMany(group => group.Items)
            .ToList();
    }

    public Task DisposeAsync()
    {
        factory.Dispose();
        return Task.CompletedTask;
    }

    public IEnumerable<(string Path, string Method, JsonObject Operation)> Operations()
    {
        foreach (var (path, item) in Document["paths"]!.AsObject())
        {
            foreach (var (method, operation) in item!.AsObject())
            {
                if (operation is JsonObject value && value.ContainsKey("responses"))
                {
                    yield return (path, method.ToUpperInvariant(), value);
                }
            }
        }
    }

    public static string Canonical(string json)
    {
        var sorted = Sort(JsonNode.Parse(json));
        var text = sorted!.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        return text.ReplaceLineEndings("\n") + "\n";
    }

    private static JsonNode? Sort(JsonNode? node) => node switch
    {
        JsonObject value => new JsonObject(value
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => KeyValuePair.Create(pair.Key, Sort(pair.Value?.DeepClone())))),
        JsonArray value => new JsonArray(value.Select(item => Sort(item?.DeepClone())).ToArray()),
        _ => node?.DeepClone()
    };

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null
            && !(Directory.Exists(Path.Combine(directory.FullName, "IdentityHubServer"))
                && Directory.Exists(Path.Combine(directory.FullName, "docs"))))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
