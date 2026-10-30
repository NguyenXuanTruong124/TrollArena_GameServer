using ServerManager.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddSingleton<ServerProcessManager>();
var app = builder.Build();

app.MapGet("/", () =>
{
    return Results.Ok(new
    {
        service = "TrollArena Server Manager",
        status = "running"
    });
});

app.MapGet("/api/health", () =>
{
    return Results.Ok(new
    {
        status = "healthy",
        timestamp = DateTime.UtcNow
    });
});

app.MapPost("/api/rooms", (
    RoomRegistry registry,
    ServerProcessManager processManager) =>
{
    var room = registry.CreateRoom();

    if (room == null)
    {
        return Results.Problem(
            "No available server ports.",
            statusCode: 503
        );
    }

    bool started = processManager.StartServer(
        room.RoomId,
        room.Port
    );

    if (!started)
    {
        registry.RemoveRoom(room.RoomId);

        return Results.Problem(
            "Failed to launch Unity Dedicated Server.",
            statusCode: 500
        );
    }

    room.Status = "Starting";

    return Results.Created(
        $"/api/rooms/{room.RoomId}",
        room
    );
});

app.MapGet("/api/rooms/{roomId}", (
    string roomId,
    RoomRegistry registry) =>
{
    var room = registry.GetRoom(roomId);

    return room == null
        ? Results.NotFound(new { error = "Room not found." })
        : Results.Ok(room);
});

app.MapGet("/api/rooms", (RoomRegistry registry) =>
{
    return Results.Ok(registry.GetAllRooms());
});
app.MapGet("/api/rooms/{roomId}/server-status", (
    string roomId,
    RoomRegistry registry,
    ServerProcessManager processManager) =>
{
    var room = registry.GetRoom(roomId);

    if (room == null)
        return Results.NotFound(new { error = "Room not found." });

    bool running = processManager.IsServerRunning(room.RoomId);

    return Results.Ok(new
    {
        roomId = room.RoomId,
        port = room.Port,
        processRunning = running
    });
});
app.MapPost("/api/internal/rooms/{roomId}/cleanup", (
    string roomId,
    HttpContext context,
    IConfiguration configuration,
    RoomRegistry registry,
    ServerProcessManager processManager) =>
{
    string? expectedToken =
        configuration["GameServer:CleanupToken"];

    string providedToken =
        context.Request.Headers["X-Cleanup-Token"].ToString();

    if (string.IsNullOrEmpty(expectedToken))
        return Results.Problem(
            "Cleanup token not configured.",
            statusCode: 503
        );

    byte[] expectedBytes =
        System.Text.Encoding.UTF8.GetBytes(expectedToken);

    byte[] providedBytes =
        System.Text.Encoding.UTF8.GetBytes(providedToken);

    if (expectedBytes.Length != providedBytes.Length ||
        !System.Security.Cryptography.CryptographicOperations
            .FixedTimeEquals(expectedBytes, providedBytes))
    {
        return Results.Unauthorized();
    }

    var room = registry.GetRoom(roomId);

    if (room == null)
        return Results.NotFound();

    // Trả về ngay để Unity có thời gian xử lý RPC.
    // Cleanup thực hiện sau 3 giây.
    _ = Task.Run(async () =>
    {
        await Task.Delay(3000);

        bool stopped = processManager.StopServer(room.RoomId);

        if (stopped)
        {
            registry.RemoveRoom(room.RoomId);
        }
    });

    return Results.Accepted(
        $"/api/rooms/{room.RoomId}",
        new
        {
            roomId = room.RoomId,
            status = "Cleanup scheduled"
        }
    );
});
app.Run();