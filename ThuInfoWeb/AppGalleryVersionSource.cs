using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using ThuInfoWeb.DBModels;

namespace ThuInfoWeb;

public sealed class AppGalleryVersionSource(HttpClient client, TimeProvider timeProvider)
{
    private const string Origin = "https://appgallery.huawei.com";
    private const string PackageName = "com.unidy2002.thuinfo";
    internal const string StoreUrl = Origin + "/app/detail?id=" + PackageName;

    public async Task<HarmonyStoreVersion> GetVersionAsync(CancellationToken cancellationToken)
    {
        var identity = Guid.NewGuid().ToString("N");
        using var codeRequest = CreateRequest("webedge/getInterfaceCode", new { }, identity);
        using var codeResponse = await client.SendAsync(codeRequest, cancellationToken);
        codeResponse.EnsureSuccessStatusCode();
        var code = await codeResponse.Content.ReadFromJsonAsync<string>(cancellationToken);
        if (string.IsNullOrWhiteSpace(code))
            throw new InvalidDataException("AppGallery returned no interface code.");

        using var detailRequest = CreateRequest("harmony/page-detail", new
        {
            pageNum = 1,
            pageSize = 100,
            pageId = "webAgPackage|" + PackageName,
            clientPackage = "com.huawei.hmsapp.appgallery",
            accountZone = "CN",
            zone = string.Empty,
            locale = "zh_CN"
        }, identity);
        var timestamp = timeProvider.GetUtcNow().ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        detailRequest.Headers.Add("Interface-Code", $"{code}_{timestamp}");
        using var detailResponse = await client.SendAsync(detailRequest, cancellationToken);
        detailResponse.EnsureSuccessStatusCode();
        using var details = await detailResponse.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken)
                            ?? throw new InvalidDataException("AppGallery returned no app details.");
        var root = details.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("rtnCode", out var result) ||
            result.ValueKind != JsonValueKind.Number || !result.TryGetInt32(out var status) || status != 0)
            throw new InvalidDataException("AppGallery rejected the detail request.");

        var versions = ReadAppRecords(root).Select(ReadVersion).Distinct().ToArray();
        if (versions.Length != 1)
            throw new InvalidDataException("AppGallery did not return a single THU Info version.");

        var (versionName, versionCode) = versions[0];
        var checkedAt = DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().ToUnixTimeSeconds());
        return new HarmonyStoreVersion
        {
            VersionName = versionName,
            VersionCode = versionCode,
            CheckedAt = checkedAt.UtcDateTime
        };
    }

    private static HttpRequestMessage CreateRequest(string path, object body, string identity)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Referrer = new Uri(Origin + "/");
        request.Headers.Add("Origin", Origin);
        request.Headers.Add("Accept", "application/json");
        request.Headers.Add("Identity-Id", identity);
        request.Headers.Add("Net-Msg-Id", Guid.NewGuid().ToString("N"));
        return request;
    }

    private static IEnumerable<JsonElement> ReadAppRecords(JsonElement root)
    {
        foreach (var page in ReadArray(root, "pages"))
        {
            if (page.ValueKind != JsonValueKind.Object || !page.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("card", out var card))
                continue;
            var entries = ReadArray(card, "data").SelectMany(group => ReadArray(group, "list"));
            foreach (var entry in entries)
            {
                if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("refs_app", out var app) &&
                    app.ValueKind == JsonValueKind.Object && app.TryGetProperty("packageName", out var package) &&
                    package.ValueKind == JsonValueKind.String && package.GetString() == PackageName)
                    yield return app;
            }
        }
    }

    private static IEnumerable<JsonElement> ReadArray(JsonElement parent, string name)
    {
        if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(name, out var array) ||
            array.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var element in array.EnumerateArray())
            yield return element;
    }

    private static (string Name, long Code) ReadVersion(JsonElement app)
    {
        if (!app.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.String ||
            version.GetString() is not { } name || !name.IsValidVersionNumber() ||
            !app.TryGetProperty("versionCode", out var code) ||
            !long.TryParse(code.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var versionCode) ||
            versionCode <= 0)
            throw new InvalidDataException("AppGallery returned invalid THU Info version fields.");
        return (name, versionCode);
    }
}
