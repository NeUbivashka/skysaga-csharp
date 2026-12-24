using System.Net.WebSockets;
using System.Text;

namespace SkySaga.Auth.Api;

public static class PresenceApi
{
    private const int MessageLimit = 4096;

    public static void MapPresenceApi(this WebApplication app)
        => app.Map("/api/online-presence/onlineCharacterHandler", HandleAsync);

    private static async Task HandleAsync(HttpContext context, ILoggerFactory loggers)
    {
        var log = loggers.CreateLogger("SkySaga.Auth.Presence");

        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var buffer = new byte[MessageLimit];

        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var message = await socket.ReceiveAsync(buffer, context.RequestAborted);

                if (message.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, context.RequestAborted);
                    break;
                }

                log.LogInformation("Presence: {Message}", Encoding.UTF8.GetString(buffer, 0, message.Count));
            }
        }
        catch (Exception exception) when (exception is WebSocketException or OperationCanceledException)
        {
            log.LogInformation("Presence connection lost: {Reason}", exception.Message);
        }
    }
}
