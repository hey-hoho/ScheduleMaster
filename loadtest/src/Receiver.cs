using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Hos.ScheduleMaster.LoadTest;

/// <summary>
/// The address that the tasks call. It only notes when each call arrives.
/// </summary>
public class Receiver : IAsyncDisposable
{
    private WebApplication _app;

    public record struct Call(int Task, DateTime Time);

    public ConcurrentQueue<Call> Scheduled { get; } = new();

    public ConcurrentQueue<Call> Delayed { get; } = new();

    public int Port { get; }

    private int _running;
    private int _maxRunning;

    /// <summary>
    /// The most calls that were being answered at the same time
    /// </summary>
    public int MaxRunning => _maxRunning;

    public Receiver(int port) => Port = port;

    public async Task Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{Port}");
        _app = builder.Build();
        _app.Run(async context =>
        {
            var now = DateTime.Now;
            //  /s/{task}/{milliseconds} for scheduled tasks, /d/... for delayed ones
            var parts = context.Request.Path.Value.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3)
            {
                context.Response.StatusCode = 404;
                return;
            }
            (parts[0] == "d" ? Delayed : Scheduled).Enqueue(new Call(int.Parse(parts[1]), now));
            int running = Interlocked.Increment(ref _running);
            for (int max; running > (max = _maxRunning) && Interlocked.CompareExchange(ref _maxRunning, running, max) != max;) { }
            try
            {
                int wait = int.Parse(parts[2]);
                if (wait > 0) await Task.Delay(wait);
                context.Response.ContentType = "text/plain";
                await context.Response.WriteAsync("success");
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        });
        await _app.StartAsync();
    }

    public string Url(string kind, int task, int milliseconds) => $"http://127.0.0.1:{Port}/{kind}/{task}/{milliseconds}";

    public async ValueTask DisposeAsync()
    {
        if (_app != null) await _app.DisposeAsync();
    }
}
