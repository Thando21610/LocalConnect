using System.Security.Claims;
using System.Threading.RateLimiting;
using LocalConnect.Application;
using LocalConnect.Application.Services;
using LocalConnect.Domain;
using LocalConnect.Infrastructure.Places;

namespace LocalConnect.Api;

public static class Policies
{
    public const string Customer = nameof(UserRole.Customer);
    public const string Business = nameof(UserRole.BusinessOwner);
    public const string Admin = nameof(UserRole.Admin);
    public const string AuthRateLimit = "auth";
    public const string AssistantRateLimit = "assistant";
}

public static class Endpoints
{
    private static Guid Id(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue("sub")!);

    public static void MapLocalConnectApi(this IEndpointRouteBuilder app, RateLimiter assistantBudget)
    {
        var api = app.MapGroup("/api/v1");
        MapAuth(api);
        MapDirectory(api);
        MapCustomer(api);
        MapConversations(api);
        MapBusiness(api);
        MapAdmin(api);
        MapBilling(api);
        MapAssistant(api, assistantBudget);
    }

    private static void MapAuth(RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth");
        auth.MapPost("/register", async (RegisterRequest r, AuthService s, CancellationToken ct) => Results.Ok(await s.RegisterAsync(r, ct)))
            .RequireRateLimiting(Policies.AuthRateLimit);
        auth.MapPost("/login", async (LoginRequest r, AuthService s, CancellationToken ct) => Results.Ok(await s.LoginAsync(r, ct)))
            .RequireRateLimiting(Policies.AuthRateLimit);
        auth.MapPost("/refresh", async (RefreshRequest r, AuthService s, CancellationToken ct) => Results.Ok(await s.RefreshAsync(r, ct)));
        auth.MapPost("/logout", async (RefreshRequest r, AuthService s, CancellationToken ct) =>
        {
            await s.LogoutAsync(r, ct);
            return Results.NoContent();
        });

        var me = auth.MapGroup("/me").RequireAuthorization();
        me.MapGet("", async (ClaimsPrincipal u, AuthService s, CancellationToken ct) => Results.Ok(await s.GetAsync(u.Id(), ct)));
        me.MapPut("", async (UpdateProfileRequest r, ClaimsPrincipal u, AuthService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateProfileAsync(u.Id(), r, ct)));
        me.MapPost("/password", async (ChangePasswordRequest r, ClaimsPrincipal u, AuthService s, CancellationToken ct) =>
                Results.Ok(await s.ChangePasswordAsync(u.Id(), r, ct)))
            .RequireRateLimiting(Policies.AuthRateLimit);
    }

    private static void MapDirectory(RouteGroupBuilder api)
    {
        api.MapGet("/categories", async (DirectoryService s, CancellationToken ct) => Results.Ok(await s.CategoriesAsync(false, ct)));
        // External Google listings are discovery-only until the owner claims and verifies them in LocalConnect.
        api.MapPost("/businesses/external-search", async (ExternalPlaceSearchRequest request, GooglePlacesService places, CancellationToken ct) =>
            Results.Ok(await places.SearchAsync(request, ct)))
            .RequireRateLimiting(Policies.AssistantRateLimit);
        api.MapGet("/businesses", async (string? q, int? categoryId, string? location, int? page, int? pageSize, DirectoryService s, CancellationToken ct) =>
            Results.Ok(await s.SearchAsync(q, categoryId, location, page, pageSize, ct)));
        // POST so that device coordinates stay out of URLs and access logs.
        api.MapPost("/businesses/nearby", async (NearbyRequest r, DirectoryService s, CancellationToken ct) => Results.Ok(await s.NearbyAsync(r, ct)));
        api.MapGet("/businesses/{id:guid}", async (Guid id, DirectoryService s, CancellationToken ct) => Results.Ok(await s.DetailAsync(id, ct)));
        api.MapPost("/businesses/{id:guid}/reports", async (Guid id, ReportRequest r, ClaimsPrincipal u, DirectoryService s, CancellationToken ct) =>
        {
            await s.ReportAsync(u.Id(), id, r, ct);
            return Results.NoContent();
        }).RequireAuthorization();
    }

    private static void MapCustomer(RouteGroupBuilder api)
    {
        var customer = api.MapGroup("").RequireAuthorization(Policies.Customer);
        customer.MapGet("/favourites", async (ClaimsPrincipal u, DirectoryService s, CancellationToken ct) =>
            Results.Ok(await s.FavouritesAsync(u.Id(), ct)));
        customer.MapPut("/favourites/{id:guid}", async (Guid id, ClaimsPrincipal u, DirectoryService s, CancellationToken ct) =>
        {
            await s.SetFavouriteAsync(u.Id(), id, true, ct);
            return Results.NoContent();
        });
        customer.MapDelete("/favourites/{id:guid}", async (Guid id, ClaimsPrincipal u, DirectoryService s, CancellationToken ct) =>
        {
            await s.SetFavouriteAsync(u.Id(), id, false, ct);
            return Results.NoContent();
        });
        customer.MapPost("/enquiries", async (CreateEnquiryRequest r, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
        {
            var created = await s.CreateAsync(u.Id(), r, ct);
            return Results.Created($"/api/v1/enquiries/{created.Enquiry.Id}", created);
        });
        customer.MapGet("/enquiries", async (ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.ForCustomerAsync(u.Id(), ct)));
        customer.MapGet("/quotes", async (ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.QuotesForCustomerAsync(u.Id(), ct)));
        customer.MapPost("/quotes/{id:guid}/respond", async (Guid id, QuoteResponseRequest r, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.RespondAsync(u.Id(), id, r, ct)));
    }

    /// <summary>Shared by both sides of a conversation; the service enforces participation.</summary>
    private static void MapConversations(RouteGroupBuilder api)
    {
        var shared = api.MapGroup("").RequireAuthorization();
        shared.MapGet("/enquiries/{id:guid}", async (Guid id, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.DetailAsync(u.Id(), id, ct)));
        shared.MapPost("/enquiries/{id:guid}/messages", async (Guid id, MessageRequest r, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.ReplyAsync(u.Id(), id, r, ct)));
        shared.MapPut("/enquiries/{id:guid}/status", async (Guid id, EnquiryStatusRequest r, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.SetStatusAsync(u.Id(), id, r.Status, ct)));
        shared.MapGet("/quotes/{id:guid}", async (Guid id, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.QuoteAsync(u.Id(), id, ct)));
    }

    private static void MapBusiness(RouteGroupBuilder api)
    {
        var business = api.MapGroup("/business").RequireAuthorization(Policies.Business);
        business.MapGet("/dashboard", async (ClaimsPrincipal u, BusinessService s, CancellationToken ct) =>
            Results.Ok(await s.DashboardAsync(u.Id(), ct)));
        business.MapGet("/profile", async (ClaimsPrincipal u, BusinessService s, CancellationToken ct) =>
            Results.Ok(await s.ProfileAsync(u.Id(), ct)));
        business.MapPost("/profile", async (BusinessRequest r, ClaimsPrincipal u, BusinessService s, CancellationToken ct) =>
            Results.Created("/api/v1/business/profile", await s.CreateAsync(u.Id(), r, ct)));
        business.MapPut("/profile", async (BusinessRequest r, ClaimsPrincipal u, BusinessService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateAsync(u.Id(), r, ct)));
        business.MapGet("/items", async (ClaimsPrincipal u, BusinessService s, CancellationToken ct) =>
            Results.Ok(await s.ItemsAsync(u.Id(), ct)));
        business.MapPost("/items", async (ItemRequest r, ClaimsPrincipal u, BusinessService s, CancellationToken ct) =>
            Results.Ok(await s.SaveItemAsync(u.Id(), null, r, ct)));
        business.MapPut("/items/{id:guid}", async (Guid id, ItemRequest r, ClaimsPrincipal u, BusinessService s, CancellationToken ct) =>
            Results.Ok(await s.SaveItemAsync(u.Id(), id, r, ct)));
        business.MapDelete("/items/{id:guid}", async (Guid id, ClaimsPrincipal u, BusinessService s, CancellationToken ct) =>
        {
            await s.ArchiveItemAsync(u.Id(), id, ct);
            return Results.NoContent();
        });
        business.MapGet("/enquiries", async (EnquiryStatus? status, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.ForBusinessAsync(u.Id(), status, ct)));
        business.MapGet("/quotes", async (ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.QuotesForBusinessAsync(u.Id(), ct)));
        business.MapPost("/quotes", async (QuoteRequest r, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.CreateQuoteAsync(u.Id(), r, ct)));
        business.MapPut("/quotes/{id:guid}", async (Guid id, QuoteRequest r, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateDraftAsync(u.Id(), id, r, ct)));
        business.MapPost("/quotes/{id:guid}/send", async (Guid id, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.SendAsync(u.Id(), id, ct)));
    }

    private static void MapAdmin(RouteGroupBuilder api)
    {
        var admin = api.MapGroup("/admin").RequireAuthorization(Policies.Admin);
        admin.MapGet("/summary", async (AdminService s, CancellationToken ct) => Results.Ok(await s.SummaryAsync(ct)));
        admin.MapGet("/businesses", async (BusinessStatus? status, string? q, int? categoryId, bool? archived, int? page, int? pageSize, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.BusinessesAsync(status, q, categoryId, archived ?? false, page, pageSize, ct)));
        admin.MapPost("/businesses", async (AdminCreateBusinessRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.CreateBusinessAsync(u.Id(), r, ct)));
        admin.MapGet("/businesses/{id:guid}", async (Guid id, AdminService s, CancellationToken ct) => Results.Ok(await s.BusinessAsync(id, ct)));
        admin.MapPut("/businesses/{id:guid}", async (Guid id, BusinessRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateBusinessAsync(u.Id(), id, r, ct)));
        admin.MapPut("/businesses/{id:guid}/owner", async (Guid id, ReassignOwnerRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.ReassignOwnerAsync(u.Id(), id, r, ct)));
        admin.MapPost("/businesses/{id:guid}/archive", async (Guid id, ModerationRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
        {
            await s.ArchiveBusinessAsync(u.Id(), id, r, ct);
            return Results.NoContent();
        });
        admin.MapPost("/businesses/{id:guid}/restore", async (Guid id, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.RestoreBusinessAsync(u.Id(), id, ct)));
        admin.MapPost("/businesses/{id:guid}/items", async (Guid id, ItemRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.SaveItemAsync(u.Id(), id, null, r, ct)));
        admin.MapPut("/businesses/{id:guid}/items/{itemId:guid}", async (Guid id, Guid itemId, ItemRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.SaveItemAsync(u.Id(), id, itemId, r, ct)));
        admin.MapDelete("/businesses/{id:guid}/items/{itemId:guid}", async (Guid id, Guid itemId, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
        {
            await s.ArchiveItemAsync(u.Id(), id, itemId, ct);
            return Results.NoContent();
        });
        admin.MapGet("/enquiries", async (EnquiryStatus? status, string? q, int? page, int? pageSize, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.EnquiriesAsync(status, q, page, pageSize, ct)));
        admin.MapPut("/enquiries/{id:guid}/status", async (Guid id, EnquiryStatusRequest r, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.AdminSetStatusAsync(u.Id(), id, r.Status, ct)));
        admin.MapGet("/enquiries/{id:guid}", async (Guid id, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.AdminDetailAsync(id, ct)));
        admin.MapPost("/enquiries/{id:guid}/messages", async (Guid id, MessageRequest r, ClaimsPrincipal u, EnquiryService s, CancellationToken ct) =>
            Results.Ok(await s.AdminReplyAsync(u.Id(), id, r, ct)));
        foreach (var action in new[] { "verify", "reject", "suspend", "reactivate" })
        {
            admin.MapPost($"/businesses/{{id:guid}}/{action}", async (Guid id, ModerationRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
                Results.Ok(await s.ModerateAsync(u.Id(), id, action, r, ct)));
        }

        admin.MapGet("/users", async (string? q, UserRole? role, string? state, int? page, int? pageSize, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.UsersAsync(q, role, state, page, pageSize, ct)));
        admin.MapPost("/users", async (AdminCreateUserRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.CreateUserAsync(u.Id(), r, ct)));
        admin.MapGet("/users/{id:guid}", async (Guid id, AdminService s, CancellationToken ct) => Results.Ok(await s.UserAsync(id, ct)));
        admin.MapPut("/users/{id:guid}", async (Guid id, AdminUpdateUserRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.UpdateUserAsync(u.Id(), id, r, ct)));
        admin.MapPost("/users/{id:guid}/delete", async (Guid id, ModerationRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
        {
            await s.DeleteUserAsync(u.Id(), id, r, ct);
            return Results.NoContent();
        });
        admin.MapPost("/users/{id:guid}/suspend", async (Guid id, ModerationRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.SetSuspendedAsync(u.Id(), id, true, r, ct)));
        admin.MapPost("/users/{id:guid}/reactivate", async (Guid id, ModerationRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.SetSuspendedAsync(u.Id(), id, false, r, ct)));
        admin.MapGet("/reports", async (AdminService s, CancellationToken ct) => Results.Ok(await s.ReportsAsync(ct)));
        admin.MapPost("/reports/{id:guid}/resolve", async (Guid id, ResolveReportRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
        {
            await s.ResolveReportAsync(u.Id(), id, r, ct);
            return Results.NoContent();
        });
        admin.MapGet("/categories", async (DirectoryService s, CancellationToken ct) => Results.Ok(await s.CategoriesAsync(true, ct)));
        admin.MapPost("/categories", async (CategoryRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.SaveCategoryAsync(u.Id(), null, r, ct)));
        admin.MapPut("/categories/{id:int}", async (int id, CategoryRequest r, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
            Results.Ok(await s.SaveCategoryAsync(u.Id(), id, r, ct)));
        admin.MapDelete("/categories/{id:int}", async (int id, ClaimsPrincipal u, AdminService s, CancellationToken ct) =>
        {
            await s.DeleteCategoryAsync(u.Id(), id, ct);
            return Results.NoContent();
        });
        admin.MapGet("/audit", async (int? page, AdminService s, CancellationToken ct) => Results.Ok(await s.AuditAsync(page, ct)));
    }

    private static void MapBilling(RouteGroupBuilder api)
    {
        var business = api.MapGroup("/business/billing").RequireAuthorization(Policies.Business);
        business.MapGet("", async (ClaimsPrincipal u, BillingService s, CancellationToken ct) => Results.Ok(await s.OverviewAsync(u.Id(), ct)));
        business.MapPost("/payments", async (StartPaymentRequest r, ClaimsPrincipal u, BillingService s, CancellationToken ct) =>
            Results.Ok(await s.StartAsync(u.Id(), r, ct)));
        business.MapPost("/payments/{id:guid}/proof", async (Guid id, ProofRequest r, ClaimsPrincipal u, BillingService s, CancellationToken ct) =>
            Results.Ok(await s.UploadProofAsync(u.Id(), id, r, ct)));

        // Owners see their own proof, administrators any.
        api.MapGet("/payments/{id:guid}/proof", async (Guid id, ClaimsPrincipal u, BillingService s, HttpContext context, CancellationToken ct) =>
        {
            var proof = await s.ProofAsync(u.Id(), u.IsInRole(nameof(UserRole.Admin)), id, ct);
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers.CacheControl = "no-store";
            return Results.File(proof.Content, proof.ContentType, proof.FileName);
        }).RequireAuthorization();

        var admin = api.MapGroup("/admin/billing").RequireAuthorization(Policies.Admin);
        admin.MapGet("/settings", async (BillingService s, CancellationToken ct) => Results.Ok(await s.SettingsAsync(ct)));
        admin.MapPut("/settings", async (BillingSettingsRequest r, ClaimsPrincipal u, BillingService s, CancellationToken ct) =>
            Results.Ok(await s.SaveSettingsAsync(u.Id(), r, ct)));
        admin.MapGet("/plans", async (BillingService s, CancellationToken ct) => Results.Ok(await s.PlansAsync(ct)));
        admin.MapPost("/plans", async (PlanRequest r, ClaimsPrincipal u, BillingService s, CancellationToken ct) =>
            Results.Ok(await s.SavePlanAsync(u.Id(), null, r, ct)));
        admin.MapPut("/plans/{id:int}", async (int id, PlanRequest r, ClaimsPrincipal u, BillingService s, CancellationToken ct) =>
            Results.Ok(await s.SavePlanAsync(u.Id(), id, r, ct)));
        admin.MapGet("/payments", async (PaymentStatus? status, int? page, int? pageSize, BillingService s, CancellationToken ct) =>
            Results.Ok(await s.AdminPaymentsAsync(status, page, pageSize, ct)));
        admin.MapPost("/payments/{id:guid}/approve", async (Guid id, ReviewPaymentRequest r, ClaimsPrincipal u, BillingService s, CancellationToken ct) =>
            Results.Ok(await s.ReviewAsync(u.Id(), id, true, r, ct)));
        admin.MapPost("/payments/{id:guid}/reject", async (Guid id, ReviewPaymentRequest r, ClaimsPrincipal u, BillingService s, CancellationToken ct) =>
            Results.Ok(await s.ReviewAsync(u.Id(), id, false, r, ct)));
    }

    private static void MapAssistant(RouteGroupBuilder api, RateLimiter budget)
    {
        api.MapPost("/assistant/recommend", async (AssistantRequest r, AssistantService s, CancellationToken ct) =>
        {
            using var lease = budget.AttemptAcquire();
            return lease.IsAcquired
                ? Results.Ok(await s.RecommendAsync(r, ct))
                : Results.Problem("The assistant has reached today's limit. Use search instead.", statusCode: 429);
        }).RequireRateLimiting(Policies.AssistantRateLimit);
    }
}
