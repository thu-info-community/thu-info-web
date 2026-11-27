using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace ThuInfoWeb.Tests;

public class AppGalleryVersionSourceTests
{
    private const string AppRecord =
        """{"refs_app":{"packageName":"com.unidy2002.thuinfo","version":"3.21.0","versionCode":"128"}}""";

    [Fact]
    public async Task RequestsAnAnonymousCodeThenReadsTheMatchingPackageVersion()
    {
        var response = AppDetails(AppRecord,
            """{"refs_app":{"packageName":"com.example.other","version":"9.0.0","versionCode":"123"}}""",
            AppRecord);
        using var handler = new AppGalleryHandler(response);
        using var client = CreateClient(handler);
        var source = new AppGalleryVersionSource(client, TimeProvider.System);

        var version = await source.GetVersionAsync(TestContext.Current.CancellationToken);

        Assert.Equal("3.21.0", version.VersionName);
        Assert.Equal(128L, version.VersionCode);
        Assert.Equal(2, handler.RequestCount);
    }

    [Theory]
    [InlineData("""{"rtnCode":100}""")]
    [InlineData("""{"rtnCode":0,"pages":[]}""")]
    public async Task RejectsFailedResponsesAndMissingAppDetails(string response)
    {
        using var handler = new AppGalleryHandler(response);
        using var client = CreateClient(handler);
        var source = new AppGalleryVersionSource(client, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidDataException>(
            () => source.GetVersionAsync(TestContext.Current.CancellationToken));
    }

    private static string AppDetails(params string[] records) =>
        """{"rtnCode":0,"pages":[{"data":{"card":{"data":[{"list":[""" +
        string.Join(',', records) + """]}]}}}]}""";

    private static HttpClient CreateClient(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("https://appgallery.example/edge/") };

    private sealed class AppGalleryHandler(string details) : HttpMessageHandler
    {
        private string? _identity;
        private string? _messageId;
        public int RequestCount { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            var identity = Assert.Single(request.Headers.GetValues("Identity-Id"));
            var messageId = Assert.Single(request.Headers.GetValues("Net-Msg-Id"));
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            RequestCount++;
            if (request.RequestUri!.AbsolutePath == "/edge/webedge/getInterfaceCode")
            {
                _identity = identity;
                _messageId = messageId;
                Assert.Equal("{}", body);
                return JsonResponse("\"anonymous-test-code\"");
            }

            Assert.Equal("/edge/harmony/page-detail", request.RequestUri.AbsolutePath);
            Assert.Equal(_identity, identity);
            Assert.NotEqual(_messageId, messageId);
            Assert.StartsWith("anonymous-test-code_", Assert.Single(request.Headers.GetValues("Interface-Code")));
            using var payload = JsonDocument.Parse(body);
            Assert.Equal("webAgPackage|com.unidy2002.thuinfo", payload.RootElement.GetProperty("pageId").GetString());
            Assert.Equal("CN", payload.RootElement.GetProperty("accountZone").GetString());
            return JsonResponse(details);
        }

        private static HttpResponseMessage JsonResponse(string content) =>
            new(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
    }
}
