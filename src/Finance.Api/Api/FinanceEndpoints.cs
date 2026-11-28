using Globalcorp.Finance.Domain;

namespace Globalcorp.Finance.Api;

/// <summary>REST endpoints. Paths and JSON shapes follow globalcorp-heritage/docs/api-contracts.md.</summary>
public static class FinanceEndpoints
{
    public static IEndpointRouteBuilder MapFinanceApi(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder users = app.MapGroup("/api/v1/users/{username}")
            .AddEndpointFilter(async (ctx, next) =>
            {
                string? normalized = FinanceService.NormalizeUsername(ctx.HttpContext.GetRouteValue("username") as string);
                if (normalized is null)
                {
                    return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid username",
                        detail: "Usernames are 1-64 characters: letters, numbers and . _ @ -");
                }
                ctx.HttpContext.Items["username"] = normalized;
                return await next(ctx);
            });

        users.MapGet("/accounts", (HttpContext http, FinanceService finance, CancellationToken ct) =>
            finance.GetAccountsAsync(User(http), ct));

        users.MapGet("/transactions", (HttpContext http, FinanceService finance, string? accountId, int? limit, CancellationToken ct) =>
            finance.GetTransactionsAsync(User(http), accountId, limit ?? 25, ct));

        users.MapPost("/transfers", (HttpContext http, FinanceService finance, TransferRequest request, CancellationToken ct) =>
            finance.TransferAsync(User(http), request, ct));

        return app;
    }

    private static string User(HttpContext http) => (string)http.Items["username"]!;
}
