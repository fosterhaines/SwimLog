using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;

namespace SwimLog.Web.Features.Health;

public static class HealthCheck
{
    public static IEndpointRouteBuilder MapHealthCheck(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", Handle);
        return app;
    }

    private static async Task<IResult> Handle(IDbContextFactory<AppDbContext> dbFactory, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.Database.CanConnectAsync(ct)
            ? Results.Ok(new { status = "healthy" })
            : Results.Problem("Database unreachable.", statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
