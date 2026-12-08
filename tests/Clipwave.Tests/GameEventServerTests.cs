using System.Net;
using Xunit;
using System.Net.Sockets;
using System.Text;
using Clipwave.Core.Capture;
using Clipwave.Core.Models;

namespace Clipwave.Tests;

public class GameEventServerTests
{
    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    [Fact]
    public async Task Valid_post_raises_a_game_event()
    {
        using var server = new GameEventServer(FreePort());
        var events = new List<GameEvent>();
        server.GameEventReceived += events.Add;
        server.Start();

        using var http = new HttpClient();
        var response = await http.PostAsync($"http://127.0.0.1:{server.Port}/event", Json("""{"game":"Valorant","type":"ace","detail":"1v5"}"""));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var gameEvent = Assert.Single(events);
        Assert.Equal("ace", gameEvent.Type);
        Assert.Equal("Valorant", gameEvent.Game);
        Assert.Equal("1v5", gameEvent.Detail);
    }

    [Fact]
    public async Task Health_endpoint_answers()
    {
        using var server = new GameEventServer(FreePort());
        server.Start();

        using var http = new HttpClient();
        var response = await http.GetAsync($"http://127.0.0.1:{server.Port}/health");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Clipwave", body);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"game":"no type"}""")]
    [InlineData("""{"type":"   "}""")]
    [InlineData("[]")]
    public async Task Invalid_body_is_rejected_with_400(string body)
    {
        using var server = new GameEventServer(FreePort());
        var events = 0;
        server.GameEventReceived += _ => events++;
        server.Start();

        using var http = new HttpClient();
        var response = await http.PostAsync($"http://127.0.0.1:{server.Port}/event", Json(body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, events);
    }

    [Fact]
    public async Task Token_is_required_when_configured()
    {
        using var server = new GameEventServer(FreePort(), token: "segredo");
        server.Start();

        using var http = new HttpClient();
        var url = $"http://127.0.0.1:{server.Port}/event";
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsync(url, Json("""{"type":"kill"}"""))).StatusCode);

        var wrong = new HttpRequestMessage(HttpMethod.Post, url) { Content = Json("""{"type":"kill"}""") };
        wrong.Headers.Add("Authorization", "Bearer errado");
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(wrong)).StatusCode);

        var right = new HttpRequestMessage(HttpMethod.Post, url) { Content = Json("""{"type":"kill"}""") };
        right.Headers.Add("Authorization", "Bearer segredo");
        Assert.Equal(HttpStatusCode.NoContent, (await http.SendAsync(right)).StatusCode);
    }

    [Fact]
    public async Task Oversized_body_is_rejected_with_413()
    {
        using var server = new GameEventServer(FreePort());
        server.Start();

        using var http = new HttpClient();
        var huge = "{\"type\":\"kill\",\"detail\":\"" + new string('x', GameEventServer.MaxBodyBytes) + "\"}";
        var response = await http.PostAsync($"http://127.0.0.1:{server.Port}/event", Json(huge));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_path_is_404()
    {
        using var server = new GameEventServer(FreePort());
        server.Start();

        using var http = new HttpClient();
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"http://127.0.0.1:{server.Port}/nope")).StatusCode);
    }
}
