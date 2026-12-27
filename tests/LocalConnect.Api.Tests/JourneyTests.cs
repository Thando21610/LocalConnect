using System.Net;
using LocalConnect.Application;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Xunit;

namespace LocalConnect.Api.Tests;

public sealed class JourneyTests(ApiFactory api)
{
    private static BusinessRequest Profile(string name) =>
        new(2, name, "Plumbing and geyser repairs across the metro.", "Gqeberha", "12 Govan Mbeki Ave", "041 000 0000", null, null, "Mon-Fri 8-17");

    private async Task<(HttpClient Owner, BusinessDto Business, HttpClient Admin)> VerifiedBusinessAsync()
    {
        var (owner, _) = await api.RegisterAsync("business");
        var business = await owner.PostOk<BusinessDto>("/api/v1/business/profile", Profile("Biz " + Guid.NewGuid().ToString("N")));
        var admin = await api.AdminAsync();
        business = await admin.PostOk<BusinessDto>($"/api/v1/admin/businesses/{business.Id}/verify", new ModerationRequest(null));
        return (owner, business, admin);
    }

    [Fact]
    public async Task Customer_business_admin_happy_path()
    {
        var (owner, _) = await api.RegisterAsync("business");
        var anonymous = api.CreateClient();
        var name = "Ubuntu Plumbing " + Guid.NewGuid().ToString("N")[..8];
        var business = await owner.PostOk<BusinessDto>("/api/v1/business/profile", Profile(name));
        Assert.Equal(BusinessStatus.Pending, business.Status);
        Assert.Equal("Home services", business.Category);
        var item = await owner.PostOk<ItemDto>("/api/v1/business/items", new ItemRequest(ItemType.Service, "Geyser replacement", null, 4500m, "job"));

        // Not public until verified.
        var search = $"/api/v1/businesses?q={Uri.EscapeDataString(name)}&categoryId=2&location=gqeb";
        Assert.Empty((await anonymous.GetOk<Page<BusinessDto>>(search)).Items);
        Assert.Equal(HttpStatusCode.NotFound, await anonymous.Status(HttpMethod.Get, $"/api/v1/businesses/{business.Id}"));

        var admin = await api.AdminAsync();
        var pending = await admin.GetOk<Page<BusinessDto>>("/api/v1/admin/businesses?status=Pending&pageSize=100");
        Assert.Contains(pending.Items, b => b.Id == business.Id);
        await admin.PostOk<BusinessDto>($"/api/v1/admin/businesses/{business.Id}/verify", new ModerationRequest(null));

        Assert.Single((await anonymous.GetOk<Page<BusinessDto>>(search)).Items);
        Assert.Single((await anonymous.GetOk<Page<BusinessDto>>("/api/v1/businesses?q=geyser+replacement&location=gqeberha")).Items, b => b.Id == business.Id);
        var detail = await anonymous.GetOk<BusinessDetailDto>($"/api/v1/businesses/{business.Id}");
        Assert.Equal("Geyser replacement", Assert.Single(detail.Items).Name);

        var (customer, _) = await api.RegisterAsync("customer");
        var enquiry = await customer.PostOk<EnquiryDetailDto>("/api/v1/enquiries",
            new CreateEnquiryRequest(business.Id, item.Id, "Geyser burst", "Can you replace a 150L geyser this week?"));
        var id = enquiry.Enquiry.Id;
        Assert.Equal(EnquiryStatus.New, enquiry.Enquiry.Status);
        Assert.Equal("Geyser replacement", enquiry.ItemName);
        Assert.Contains(await owner.GetOk<List<EnquirySummaryDto>>("/api/v1/business/enquiries"), e => e.Id == id);

        var replied = await owner.PostOk<EnquiryDetailDto>($"/api/v1/enquiries/{id}/messages", new MessageRequest("Yes, Thursday works."));
        Assert.Equal(EnquiryStatus.InProgress, replied.Enquiry.Status);

        var draft = await owner.PostOk<QuoteDto>("/api/v1/business/quotes", new QuoteRequest(
            id,
            [new QuoteLineRequest("150L geyser", 1, 4200.50m), new QuoteLineRequest("Labour (hours)", 2.5m, 350m)],
            DateTime.UtcNow.AddDays(14),
            "Includes compliance certificate.",
            false));
        Assert.Equal(5075.50m, draft.Total);
        Assert.Equal(QuoteStatus.Draft, draft.Status);
        // Drafts are invisible to the customer.
        Assert.Empty(await customer.GetOk<List<QuoteDto>>("/api/v1/quotes"));
        Assert.Equal(HttpStatusCode.NotFound, await customer.Status(HttpMethod.Get, $"/api/v1/quotes/{draft.Id}"));
        Assert.Empty((await customer.GetOk<EnquiryDetailDto>($"/api/v1/enquiries/{id}")).Quotes);

        var edited = await owner.PutOk<QuoteDto>($"/api/v1/business/quotes/{draft.Id}", new QuoteRequest(
            id, [new QuoteLineRequest("150L geyser fitted", 1, 5000m)], DateTime.UtcNow.AddDays(14), null, false));
        Assert.Equal(5000m, edited.Total);
        var sent = await owner.PostOk<QuoteDto>($"/api/v1/business/quotes/{draft.Id}/send", new { });
        Assert.Equal(QuoteStatus.Sent, sent.Status);

        var seen = Assert.Single(await customer.GetOk<List<QuoteDto>>("/api/v1/quotes"));
        Assert.Equal(5000m, seen.Total);
        var accepted = await customer.PostOk<QuoteDto>($"/api/v1/quotes/{seen.Id}/respond", new QuoteResponseRequest(true, "Go ahead."));
        Assert.Equal(QuoteStatus.Accepted, accepted.Status);
        Assert.Equal(HttpStatusCode.Conflict,
            await customer.Status(HttpMethod.Post, $"/api/v1/quotes/{seen.Id}/respond", new QuoteResponseRequest(false, null)));

        var thread = await owner.GetOk<EnquiryDetailDto>($"/api/v1/enquiries/{id}");
        Assert.Equal(QuoteStatus.Accepted, Assert.Single(thread.Quotes).Status);
        Assert.Equal(3, thread.Messages.Count);

        var dashboard = await owner.GetOk<DashboardDto>("/api/v1/business/dashboard");
        Assert.Equal(1, dashboard.AcceptedQuotes);
        Assert.Equal(5000m, dashboard.AcceptedValue);

        var audit = await admin.GetOk<List<AuditDto>>("/api/v1/admin/audit");
        Assert.Contains(audit, a => a.Action == "business.verify" && a.TargetId == business.Id.ToString() && a.ActorEmail == ApiFactory.AdminEmail);
    }

    [Fact]
    public async Task Administrator_can_read_and_reply_to_any_enquiry_and_reply_is_audited()
    {
        var (owner, business, admin) = await VerifiedBusinessAsync();
        var (customer, _) = await api.RegisterAsync("customer");
        var enquiry = await customer.PostOk<EnquiryDetailDto>("/api/v1/enquiries",
            new CreateEnquiryRequest(business.Id, null, "Need a quote", "Can you help with this repair?"));
        var id = enquiry.Enquiry.Id;

        var inbox = await admin.GetOk<Page<EnquirySummaryDto>>("/api/v1/admin/enquiries?page=1&pageSize=10");
        Assert.Contains(inbox.Items, item => item.Id == id && item.CustomerName == enquiry.Enquiry.CustomerName);

        var detail = await admin.GetOk<EnquiryDetailDto>($"/api/v1/admin/enquiries/{id}");
        Assert.Single(detail.Messages);
        Assert.Equal("Can you help with this repair?", detail.Messages[0].Body);

        var replied = await admin.PostOk<EnquiryDetailDto>($"/api/v1/admin/enquiries/{id}/messages",
            new MessageRequest("Our support team has received your enquiry."));
        Assert.Equal(2, replied.Messages.Count);
        Assert.Equal(ApiFactory.AdminEmail == replied.Messages[^1].SenderName ? ApiFactory.AdminEmail : "LocalConnect Administrator",
            replied.Messages[^1].SenderName);

        var customerThread = await customer.GetOk<EnquiryDetailDto>($"/api/v1/enquiries/{id}");
        Assert.Equal("Our support team has received your enquiry.", customerThread.Messages[^1].Body);

        var audit = await admin.GetOk<List<AuditDto>>("/api/v1/admin/audit");
        Assert.Contains(audit, item => item.Action == "enquiry.admin_reply" && item.TargetId == id.ToString());

        Assert.Equal(HttpStatusCode.Forbidden, await owner.Status(HttpMethod.Get, $"/api/v1/admin/enquiries/{id}"));
        Assert.Equal(HttpStatusCode.Unauthorized, await api.CreateClient().Status(HttpMethod.Get, $"/api/v1/admin/enquiries/{id}"));
    }

    [Fact]
    public async Task Other_tenants_cannot_read_or_change_anything()
    {
        var (owner, business, _) = await VerifiedBusinessAsync();
        var item = await owner.PostOk<ItemDto>("/api/v1/business/items", new ItemRequest(ItemType.Product, "Valve", null, 90m, null));
        var (customer, _) = await api.RegisterAsync("customer");
        var enquiry = await customer.PostOk<EnquiryDetailDto>("/api/v1/enquiries",
            new CreateEnquiryRequest(business.Id, null, "Question", "Do you work weekends?"));
        var quote = await owner.PostOk<QuoteDto>("/api/v1/business/quotes",
            new QuoteRequest(enquiry.Enquiry.Id, [new QuoteLineRequest("Call out", 1, 300m)], DateTime.UtcNow.AddDays(2), null, true));

        var (rival, _, _) = await VerifiedBusinessAsync();
        var (stranger, _) = await api.RegisterAsync("customer");
        var id = enquiry.Enquiry.Id;
        foreach (var outsider in new[] { rival, stranger })
        {
            Assert.Equal(HttpStatusCode.NotFound, await outsider.Status(HttpMethod.Get, $"/api/v1/enquiries/{id}"));
            Assert.Equal(HttpStatusCode.NotFound, await outsider.Status(HttpMethod.Get, $"/api/v1/quotes/{quote.Id}"));
            Assert.Equal(HttpStatusCode.NotFound, await outsider.Status(HttpMethod.Post, $"/api/v1/enquiries/{id}/messages", new MessageRequest("hi")));
            Assert.Equal(HttpStatusCode.NotFound, await outsider.Status(HttpMethod.Put, $"/api/v1/enquiries/{id}/status", new EnquiryStatusRequest(EnquiryStatus.Closed)));
        }

        Assert.Equal(HttpStatusCode.NotFound, await rival.Status(HttpMethod.Delete, $"/api/v1/business/items/{item.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await rival.Status(HttpMethod.Put, $"/api/v1/business/items/{item.Id}", new ItemRequest(ItemType.Product, "Mine", null, 1m, null)));
        Assert.Equal(HttpStatusCode.NotFound, await rival.Status(HttpMethod.Post, $"/api/v1/business/quotes/{quote.Id}/send"));
        Assert.Equal(HttpStatusCode.NotFound, await stranger.Status(HttpMethod.Post, $"/api/v1/quotes/{quote.Id}/respond", new QuoteResponseRequest(true, null)));
        Assert.Empty(await rival.GetOk<List<EnquirySummaryDto>>("/api/v1/business/enquiries"));
        Assert.Empty(await stranger.GetOk<List<EnquirySummaryDto>>("/api/v1/enquiries"));
        // A customer cannot drive business-only status changes on their own enquiry.
        Assert.Equal(HttpStatusCode.Forbidden, await customer.Status(HttpMethod.Put, $"/api/v1/enquiries/{id}/status", new EnquiryStatusRequest(EnquiryStatus.Quoted)));
    }

    [Theory]
    [InlineData("customer", "/api/v1/admin/summary")]
    [InlineData("customer", "/api/v1/business/dashboard")]
    [InlineData("business", "/api/v1/admin/users")]
    [InlineData("business", "/api/v1/enquiries")]
    public async Task Roles_are_enforced(string role, string url)
    {
        var (client, _) = await api.RegisterAsync(role);
        Assert.Equal(HttpStatusCode.Forbidden, await client.Status(HttpMethod.Get, url));
        Assert.Equal(HttpStatusCode.Unauthorized, await api.CreateClient().Status(HttpMethod.Get, url));
    }

    [Fact]
    public async Task Suspension_and_rejection_hide_listings_and_are_audited()
    {
        var (owner, business, admin) = await VerifiedBusinessAsync();
        var url = $"/api/v1/businesses/{business.Id}";
        var (customer, _) = await api.RegisterAsync("customer");
        Assert.Equal(HttpStatusCode.NoContent, await customer.Status(HttpMethod.Put, $"/api/v1/favourites/{business.Id}"));
        Assert.Single(await customer.GetOk<List<BusinessDto>>("/api/v1/favourites"));
        Assert.Equal(HttpStatusCode.NoContent, await customer.Status(HttpMethod.Post, url + "/reports", new ReportRequest("Wrong address listed")));
        var report = (await admin.GetOk<List<ReportDto>>("/api/v1/admin/reports")).Single(r => r.BusinessId == business.Id);

        Assert.Equal(HttpStatusCode.BadRequest, await admin.Status(HttpMethod.Post, $"/api/v1/admin/businesses/{business.Id}/suspend", new ModerationRequest(null)));
        await admin.PostOk<BusinessDto>($"/api/v1/admin/businesses/{business.Id}/suspend", new ModerationRequest("Reported address"));
        Assert.Equal(HttpStatusCode.NotFound, await customer.Status(HttpMethod.Get, url));
        Assert.Empty(await customer.GetOk<List<BusinessDto>>("/api/v1/favourites"));
        // Editing cannot lift a suspension.
        var edited = await owner.PutOk<BusinessDto>("/api/v1/business/profile", Profile("Renamed " + Guid.NewGuid().ToString("N")));
        Assert.Equal(BusinessStatus.Suspended, edited.Status);
        Assert.Equal("Reported address", edited.StatusReason);

        await admin.PostOk<BusinessDto>($"/api/v1/admin/businesses/{business.Id}/reactivate", new ModerationRequest(null));
        Assert.Equal(HttpStatusCode.OK, await customer.Status(HttpMethod.Get, url));
        Assert.Equal(HttpStatusCode.NoContent,
            await admin.Status(HttpMethod.Post, $"/api/v1/admin/reports/{report.Id}/resolve", new ResolveReportRequest(false, "Address corrected")));
        // Renaming a verified listing sends it back for review.
        var renamed = await owner.PutOk<BusinessDto>("/api/v1/business/profile", Profile("Again " + Guid.NewGuid().ToString("N")));
        Assert.Equal(BusinessStatus.Pending, renamed.Status);
        await admin.PostOk<BusinessDto>($"/api/v1/admin/businesses/{business.Id}/reject", new ModerationRequest("Name does not match documents"));
        Assert.Equal(HttpStatusCode.NotFound, await customer.Status(HttpMethod.Get, url));

        var actions = (await admin.GetOk<List<AuditDto>>("/api/v1/admin/audit")).Where(a => a.TargetId == business.Id.ToString()).Select(a => a.Action).ToList();
        Assert.Equal(["business.reject", "business.reactivate", "business.suspend", "business.verify"], actions);
    }

    [Fact]
    public async Task Refresh_tokens_rotate_and_reuse_revokes_the_family()
    {
        var (client, first) = await api.RegisterAsync("customer");
        var second = await client.PostOk<AuthResponse>("/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken));
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, await client.Status(HttpMethod.Post, "/api/v1/auth/refresh", new RefreshRequest(first.RefreshToken)));
        Assert.Equal(HttpStatusCode.Unauthorized, await client.Status(HttpMethod.Post, "/api/v1/auth/refresh", new RefreshRequest(second.RefreshToken)));

        var third = await client.PostOk<AuthResponse>("/api/v1/auth/login", new LoginRequest(first.User.Email.ToUpperInvariant(), ApiFactory.Password));
        Assert.Equal(HttpStatusCode.NoContent, await client.Status(HttpMethod.Post, "/api/v1/auth/logout", new RefreshRequest(third.RefreshToken)));
        Assert.Equal(HttpStatusCode.Unauthorized, await client.Status(HttpMethod.Post, "/api/v1/auth/refresh", new RefreshRequest(third.RefreshToken)));
    }

    [Fact]
    public async Task Password_change_ends_other_sessions_and_profile_persists()
    {
        var (client, session) = await api.RegisterAsync("customer");
        var updated = await client.PutOk<UserDto>("/api/v1/auth/me", new UpdateProfileRequest("New Name", "082 000 0000"));
        Assert.Equal("New Name", (await client.GetOk<UserDto>("/api/v1/auth/me")).DisplayName);
        Assert.Equal("082 000 0000", updated.Phone);

        var changed = await client.PostOk<AuthResponse>("/api/v1/auth/me/password", new ChangePasswordRequest(ApiFactory.Password, "Another-horse-2"));
        Assert.Equal(HttpStatusCode.Unauthorized, await client.Status(HttpMethod.Post, "/api/v1/auth/refresh", new RefreshRequest(session.RefreshToken)));
        await client.PostOk<AuthResponse>("/api/v1/auth/refresh", new RefreshRequest(changed.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized,
            await client.Status(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(session.User.Email, ApiFactory.Password)));
    }

    [Fact]
    public async Task Suspended_users_lose_access_immediately()
    {
        var (client, session) = await api.RegisterAsync("customer");
        var admin = await api.AdminAsync();
        await admin.PostOk<UserDto>($"/api/v1/admin/users/{session.User.Id}/suspend", new ModerationRequest("Abuse"));
        Assert.Equal(HttpStatusCode.Unauthorized, await client.Status(HttpMethod.Get, "/api/v1/auth/me"));
        Assert.Equal(HttpStatusCode.Unauthorized, await client.Status(HttpMethod.Post, "/api/v1/auth/refresh", new RefreshRequest(session.RefreshToken)));
        Assert.Equal(HttpStatusCode.Forbidden,
            await client.Status(HttpMethod.Post, "/api/v1/auth/login", new LoginRequest(session.User.Email, ApiFactory.Password)));
    }

    [Theory]
    [InlineData("not-an-email", ApiFactory.Password, "customer")]
    [InlineData("weak@test.local", "short1", "customer")]
    [InlineData("root@test.local", ApiFactory.Password, "admin")]
    public async Task Registration_is_validated(string email, string password, string role)
    {
        var status = await api.CreateClient().Status(HttpMethod.Post, "/api/v1/auth/register",
            new RegisterRequest(email, password, "Someone", null, role));
        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    [Fact]
    public async Task Duplicate_email_and_invalid_quotes_are_refused()
    {
        var (client, session) = await api.RegisterAsync("customer");
        Assert.Equal(HttpStatusCode.Conflict, await client.Status(HttpMethod.Post, "/api/v1/auth/register",
            new RegisterRequest(session.User.Email, ApiFactory.Password, "Again", null, "customer")));

        var (owner, business, _) = await VerifiedBusinessAsync();
        var enquiry = await client.PostOk<EnquiryDetailDto>("/api/v1/enquiries",
            new CreateEnquiryRequest(business.Id, null, "Question", "How much is a call out?"));
        Assert.Equal(HttpStatusCode.BadRequest, await owner.Status(HttpMethod.Post, "/api/v1/business/quotes",
            new QuoteRequest(enquiry.Enquiry.Id, [], DateTime.UtcNow.AddDays(1), null, true)));
        Assert.Equal(HttpStatusCode.BadRequest, await owner.Status(HttpMethod.Post, "/api/v1/business/quotes",
            new QuoteRequest(enquiry.Enquiry.Id, [new QuoteLineRequest("x", 0, 1)], DateTime.UtcNow.AddDays(-1), null, true)));
    }

    [Fact]
    public void Sent_quotes_expire()
    {
        var quote = new Quote { Status = QuoteStatus.Sent, ValidUntil = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        Assert.Equal(QuoteStatus.Expired, quote.EffectiveStatus(quote.ValidUntil.AddSeconds(1)));
        Assert.Equal(QuoteStatus.Sent, quote.EffectiveStatus(quote.ValidUntil.AddSeconds(-1)));
    }

    [Fact]
    public async Task Health_and_cors()
    {
        var client = api.CreateClient();
        Assert.Equal(HttpStatusCode.OK, await client.Status(HttpMethod.Get, "/health/live"));
        Assert.Equal(HttpStatusCode.OK, await client.Status(HttpMethod.Get, "/health/ready"));
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/login");
        preflight.Headers.Add("Origin", "https://web.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        using var response = await client.SendAsync(preflight);
        Assert.Equal("https://web.example", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
    }
}
