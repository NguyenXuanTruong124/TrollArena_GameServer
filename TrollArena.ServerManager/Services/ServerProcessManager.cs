using System.Diagnostics;

namespace ServerManager.Services
{
    public class ServerProcessManager
    {
        private readonly IConfiguration configuration;
        private readonly ILogger<ServerProcessManager> logger;

        private readonly Dictionary<string, Process> processes = new();
        private readonly object processLock = new();

        public ServerProcessManager(
            IConfiguration configuration,
            ILogger<ServerProcessManager> logger)
        {
            this.configuration = configuration;
            this.logger = logger;
        }

        public bool StartServer(string roomId, int port)
        {
            lock (processLock)
            {
                if (processes.ContainsKey(roomId))
                {
                    logger.LogWarning(
                        "Server already exists for Room {RoomId}",
                        roomId
                    );

                    return false;
                }

                string? configuredPath = OperatingSystem.IsWindows()
                    ? configuration["GameServer:WindowsExecutable"]
                    : configuration["GameServer:LinuxExecutable"];

                if (string.IsNullOrWhiteSpace(configuredPath))
                {
                    logger.LogError("Game server executable path is missing.");
                    return false;
                }

                string executablePath = Path.GetFullPath(
                    configuredPath,
                    Directory.GetCurrentDirectory()
                );

                if (!File.Exists(executablePath))
                {
                    logger.LogError(
                        "Game server executable not found: {Path}",
                        executablePath
                    );

                    return false;
                }

                var startInfo = new ProcessStartInfo
                {
                    FileName = executablePath,
                    WorkingDirectory = Path.GetDirectoryName(executablePath)!,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                string? cleanupToken = configuration["GameServer:CleanupToken"];

                if (string.IsNullOrWhiteSpace(cleanupToken))
                {
                    logger.LogError("Cleanup token is missing.");
                    return false;
                }

                startInfo.Environment["TROLLARENA_CLEANUP_TOKEN"] = cleanupToken;
                startInfo.Environment["TROLLARENA_MANAGER_URL"] =
                    "http://127.0.0.1:5000";
                startInfo.ArgumentList.Add("-batchmode");
                startInfo.ArgumentList.Add("-nographics");
                startInfo.ArgumentList.Add("-port");
                startInfo.ArgumentList.Add(port.ToString());

                // Dành cho bước đồng bộ Room ID với Unity Server.
                startInfo.ArgumentList.Add("-roomId");
                startInfo.ArgumentList.Add(roomId);
                string logDirectory = Path.Combine(
    AppContext.BaseDirectory,
    "ServerLogs"
);

                Directory.CreateDirectory(logDirectory);

                string logPath = Path.Combine(
                    logDirectory,
                    $"server_{roomId}.log"
                );

                startInfo.ArgumentList.Add("-logFile");
                startInfo.ArgumentList.Add(logPath);

                try
                {
                    Process? process = Process.Start(startInfo);

                    if (process == null)
                    {
                        logger.LogError(
                            "Failed to start Unity Server for Room {RoomId}",
                            roomId
                        );

                        return false;
                    }

                    if (process.WaitForExit(1000))
                    {
                        logger.LogError(
                            "Unity Server exited immediately. Room={RoomId}, ExitCode={ExitCode}",
                            roomId,
                            process.ExitCode
                        );

                        process.Dispose();
                        return false;
                    }

                    processes.Add(roomId, process);

                    logger.LogInformation(
                        "Unity Server launched. Room={RoomId}, Port={Port}, PID={Pid}",
                        roomId,
                        port,
                        process.Id
                    );

                    return true;
                }
                catch (Exception ex)
                {
                    logger.LogError(
                        ex,
                        "Cannot launch Unity Server for Room {RoomId}",
                        roomId
                    );

                    return false;
                }
            }
        }

        public bool IsServerRunning(string roomId)
        {
            lock (processLock)
            {
                if (!processes.TryGetValue(roomId, out Process? process))
                    return false;

                try
                {
                    return !process.HasExited;
                }
                catch
                {
                    return false;
                }
            }
        }

        public bool StopServer(string roomId)
        {
            lock (processLock)
            {
                if (!processes.TryGetValue(roomId, out Process process))
                    return false;

                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);

                        if (!process.WaitForExit(5000))
                        {
                            logger.LogError(
                                "Timeout stopping server Room={RoomId}",
                                roomId
                            );
                            return false;
                        }
                    }

                    processes.Remove(roomId);

                    logger.LogInformation(
                        "Unity Server stopped. Room={RoomId}, PID={Pid}",
                        roomId,
                        process.Id
                    );

                    process.Dispose();
                    return true;
                }
                catch (Exception ex)
                {
                    logger.LogError(
                        ex,
                        "Failed to stop server Room={RoomId}",
                        roomId
                    );

                    return false;
                }
            }
        }
    }
}