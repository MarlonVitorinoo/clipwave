using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Clipwave.Core.Logging;
using Clipwave.Core.Models;

namespace Clipwave.Core.Capture;

public interface IGameEventServer : IDisposable
{
    event Action<GameEvent>? GameEventReceived;

    int Port { get; }
    bool IsRunning { get; }

    void Start();
    void Stop();
}

/// <summary>
/// Loopback-only HTTP endpoint for game integrations:
/// <c>POST /event</c> with <c>{ "game"?, "type", "detail"? }</c> and <c>GET /health</c>.
/// Every request is validated and size-capped; the bearer token is never logged.
/// </summary>
public sealed class GameEventServer : IGameEventServer
{
    public const int MaxBodyBytes = 64 * 1024;

    private readonly HttpListener _listener = new();
    private readonly string? _token;
    private readonly AppLogger? _logger;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public GameEventServer(int port = 47100, string? token = null, AppLogger? logger = null)
    {
        Port = port;
        _token = string.IsNullOrWhiteSpace(token) ? null : token;
        _logger = logger;
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }

    public event Action<GameEvent>? GameEventReceived;

    public int Port { get; }

    public bool IsRunning => _listener.IsListening;

    public void Start()
    {
        if (_listener.IsListening)
        {
            return;
        }

        _listener.Start();
        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => LoopAsync(_cts.Token));
        _logger?.Info($"event API listening on 127.0.0.1:{Port}");
    }

    public void Stop()
    {
        _cts?.Cancel();
        if (_listener.IsListening)
        {
            _listener.Stop();
        }

        _loop = null;
        _cts?.Dispose();
        _cts = null;
    }

    public void Dispose()
    {
        Stop();
        _listener.Close();
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception) when (ct.IsCancellationRequested || !_listener.IsListening)
            {
                return;
            }
            catch (Exception error)
            {
                _logger?.Error("event API accept failed", error);
                continue;
            }

            try
            {
                await HandleAsync(context, ct).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                _logger?.Error("event API request failed", error);
                TryClose(context, 500);
            }
        }
    }

    private async Task HandleAsync(HttpListenerContext context, CancellationToken ct)
    {
        var request = context.Request;
        var path = request.Url?.AbsolutePath ?? "/";

        if (path.Equals("/health", StringComparison.OrdinalIgnoreCase))
        {
            if (request.HttpMethod != "GET")
            {
                TryClose(context, 405);
                return;
            }

            await WriteJsonAsync(context, 200, """{"ok":true,"app":"Clipwave"}""").ConfigureAwait(false);
            return;
        }

        if (!path.Equals("/event", StringComparison.OrdinalIgnoreCase))
        {
            TryClose(context, 404);
            return;
        }

        if (request.HttpMethod != "POST")
        {
            TryClose(context, 405);
            return;
        }

        if (_token is not null && !TokenMatches(request.Headers["Authorization"]))
        {
            TryClose(context, 401);
            return;
        }

        if (request.ContentLength64 > MaxBodyBytes)
        {
            TryClose(context, 413);
            return;
        }

        var body = await ReadCappedAsync(request.InputStream, MaxBodyBytes, ct).ConfigureAwait(false);
        if (body is null)
        {
            TryClose(context, 413);
            return;
        }

        GameEvent? gameEvent;
        try
        {
            gameEvent = ParseEvent(body);
        }
        catch (JsonException)
        {
            gameEvent = null;
        }

        if (gameEvent is null)
        {
            TryClose(context, 400);
            return;
        }

        _logger?.Info($"game event: {gameEvent.Type}{(gameEvent.Game is null ? "" : $" ({gameEvent.Game})")}");
        GameEventReceived?.Invoke(gameEvent);
        TryClose(context, 204);
    }

    private static GameEvent? ParseEvent(byte[] body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var type = ReadString(root, "type", 64);
        if (string.IsNullOrWhiteSpace(type))
        {
            return null;
        }

        return new GameEvent
        {
            Type = type!,
            Game = ReadString(root, "game", 256),
            Detail = ReadString(root, "detail", 1024)
        };
    }

    private static string? ReadString(JsonElement root, string name, int maxLength)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString()?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return text.Length > maxLength ? text[..maxLength] : text;
    }

    /// <summary>Reads at most <paramref name="cap"/> bytes; null means the body exceeded the cap.</summary>
    private static async Task<byte[]?> ReadCappedAsync(Stream input, int cap, CancellationToken ct)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            var read = await input.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read == 0)
            {
                return memory.ToArray();
            }

            if (memory.Length + read > cap)
            {
                return null;
            }

            memory.Write(buffer, 0, read);
        }
    }

    private bool TokenMatches(string? header)
    {
        if (string.IsNullOrEmpty(header) || !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var provided = Encoding.UTF8.GetBytes(header["Bearer ".Length..].Trim());
        var expected = Encoding.UTF8.GetBytes(_token!);
        return provided.Length == expected.Length && CryptographicOperations.FixedTimeEquals(provided, expected);
    }

    private static async Task WriteJsonAsync(HttpListenerContext context, int status, string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        context.Response.Close();
    }

    private static void TryClose(HttpListenerContext context, int status)
    {
        try
        {
            context.Response.StatusCode = status;
            context.Response.Close();
        }
        catch
        {
            // the client may already be gone
        }
    }
}
