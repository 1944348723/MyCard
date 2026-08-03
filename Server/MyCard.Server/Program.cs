using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace MyCard.Server
{
    /// <summary>
    /// Kestrel host entry point. Scaffolding only: exposes a liveness endpoint so the
    /// host is verifiably runnable. The WebSocket endpoint and per-Match actor
    /// scheduling are implemented in later tasks.
    /// </summary>
    public static class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var app = builder.Build();

            // Unauthenticated on purpose: liveness probe only, carries no game state.
            // Player-facing endpoints added later must authenticate via session credentials.
            app.MapGet("/health", () => Results.Ok("ok"));

            app.Run();
        }
    }
}
