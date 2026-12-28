using System.Net;
using System.Net.Http.Json;
using System.Text;
using LocalConnect.Application;
using LocalConnect.Application.Abstractions;
using LocalConnect.Application.Common;
using LocalConnect.Application.Services;
using LocalConnect.Domain;
using LocalConnect.Infrastructure.Ai;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LocalConnect.Api.Tests;

/// <summary>
/// The billing test moves the shared clock and changes platform-wide settings, so no other test may run beside it:
/// tokens issued while the clock is ahead are not yet valid.
/// </summary>
[CollectionDefinition(nameof(DiscoveryAndBillingTests), DisableParallelization = true)]
[Collection(nameof(DiscoveryAndBillingTests))]
public sealed class DiscoveryAndBillingTests(ApiFactory api)
{
    private async Task<(HttpClient Owner, BusinessDto Business)> ListedAsync(string name, double? lat, double? lng)
    {
        var admin = await api.AdminAsync();
        var (owner, _) = await api.RegisterAsync("business");
        var business = await owner.PostOk<BusinessDto>("/api/v1/business/profile",
            new BusinessRequest(2, name, "Automated test listing description.", "Testville", null, null, null, null, null, lat, lng));
        await admin.PostOk<BusinessDto>($"/api/v1/admin/businesses/{business.Id}/verify", new ModerationRequest(null));
        return (owner, business);
    }

    [Fact]
    public async Task Nearby_returns_located_listings_nearest_first_with_stable_pages()
    {
        // Synthetic points near 0,0 (open ocean) so nothing else in the database is in range.
        var tag = "Near" + Guid.NewGuid().ToString("N")[..10];
        var (_, far) = await ListedAsync(tag + " far", 0, 0.20);
        var (_, near) = await ListedAsync(tag + " near", 0, 0.01);
        var (_, middle) = await ListedAsync(tag + " middle", 0.05, 0);
        await ListedAsync(tag + " outside", 0, 1.5);
        await ListedAsync(tag + " unlocated", null, null);
        var client = api.CreateClient();

        var all = await client.PostOk<Page<BusinessDto>>("/api/v1/businesses/nearby", new NearbyRequest(0, 0, 30, tag, null, null, 1, 10));
        Assert.Equal([near.Id, middle.Id, far.Id], all.Items.Select(b => b.Id));
        Assert.Equal([1.1, 5.6, 22.2], all.Items.Select(b => b.DistanceKm!.Value));
        Assert.Equal("Home services", all.Items[0].Category);

        var second = await client.PostOk<Page<BusinessDto>>("/api/v1/businesses/nearby", new NearbyRequest(0, 0, 30, tag, null, null, 2, 2));
        Assert.Equal((3, far.Id), (second.Total, Assert.Single(second.Items).Id));

        // Text search still works without any position.
        Assert.Equal(5, (await client.GetOk<Page<BusinessDto>>($"/api/v1/businesses?q={tag}")).Total);

        foreach (var bad in new[] { new NearbyRequest(91, 0, 5, null, null, null, null, null), new NearbyRequest(0, 0, 5000, null, null, null, null, null) })
            Assert.Equal(HttpStatusCode.BadRequest, await client.Status(HttpMethod.Post, "/api/v1/businesses/nearby", bad));
    }

    [Fact]
    public async Task Eft_entitlements_exist_only_after_an_administrator_approves_proof()
    {
        var admin = await api.AdminAsync();
        var (owner, business) = await ListedAsync("Billing " + Guid.NewGuid().ToString("N")[..10], null, null);
        var (rival, _) = await ListedAsync("Rival " + Guid.NewGuid().ToString("N")[..10], null, null);
        var plan = await admin.PostOk<PlanDto>("/api/v1/admin/billing/plans",
            new PlanRequest("Test plan " + Guid.NewGuid().ToString("N")[..8], null, 1.23m, 30, 3, true));

        await admin.PutOk<BillingSettingsDto>("/api/v1/admin/billing/settings", new BillingSettingsRequest(null, null, null, null, null, null));
        Assert.False((await owner.GetOk<BillingOverviewDto>("/api/v1/business/billing")).Settings.Configured);
        Assert.Equal(HttpStatusCode.Conflict,
            await owner.Status(HttpMethod.Post, "/api/v1/business/billing/payments", new StartPaymentRequest(plan.Id)));

        try
        {
            await admin.PutOk<BillingSettingsDto>("/api/v1/admin/billing/settings",
                new BillingSettingsRequest("TEST ONLY", "Test Bank", "0000000000", "000000", null, 1));
            await owner.PostOk<ItemDto>("/api/v1/business/items", new ItemRequest(ItemType.Service, "First", null, null, null));
            Assert.Equal(HttpStatusCode.Forbidden,
                await owner.Status(HttpMethod.Post, "/api/v1/business/items", new ItemRequest(ItemType.Service, "Second", null, null, null)));

            var payment = await owner.PostOk<PaymentDto>("/api/v1/business/billing/payments", new StartPaymentRequest(plan.Id));
            Assert.Matches("^LC-[2-9A-HJ-NP-Z]{8}$", payment.Reference);
            var proofUrl = $"/api/v1/business/billing/payments/{payment.Id}/proof";
            var pdf = Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-1.4 test"));
            Assert.Equal(HttpStatusCode.BadRequest, await owner.Status(HttpMethod.Post, proofUrl,
                new ProofRequest("x.pdf", Convert.ToBase64String(Encoding.ASCII.GetBytes("<html>not a pdf")))));
            Assert.Equal(HttpStatusCode.NotFound, await rival.Status(HttpMethod.Post, proofUrl, new ProofRequest("x.pdf", pdf)));
            var approve = $"/api/v1/admin/billing/payments/{payment.Id}/approve";
            Assert.Equal(HttpStatusCode.Conflict, await admin.Status(HttpMethod.Post, approve, new ReviewPaymentRequest(null)));

            var submitted = await owner.PostOk<PaymentDto>(proofUrl, new ProofRequest("../../proof.pdf", pdf));
            Assert.Equal((PaymentStatus.PendingReview, "proof.pdf"), (submitted.Status, submitted.ProofFileName));
            // Uploading proof grants nothing.
            var waiting = await owner.GetOk<BillingOverviewDto>("/api/v1/business/billing");
            Assert.Empty(waiting.Subscriptions);
            Assert.Equal((1, false), (waiting.Entitlements.MaxCatalogueItems, waiting.Entitlements.Featured));

            var download = await admin.GetAsync($"/api/v1/payments/{payment.Id}/proof");
            Assert.Equal("application/pdf", download.Content.Headers.ContentType!.MediaType);
            Assert.Equal(HttpStatusCode.OK, await owner.Status(HttpMethod.Get, $"/api/v1/payments/{payment.Id}/proof"));
            Assert.Equal(HttpStatusCode.NotFound, await rival.Status(HttpMethod.Get, $"/api/v1/payments/{payment.Id}/proof"));
            Assert.Equal(HttpStatusCode.Forbidden, await owner.Status(HttpMethod.Post, approve, new ReviewPaymentRequest(null)));

            // Concurrent approvals create one subscription.
            var approvals = await Task.WhenAll(
                admin.Status(HttpMethod.Post, approve, new ReviewPaymentRequest(null)),
                admin.Status(HttpMethod.Post, approve, new ReviewPaymentRequest(null)));
            Assert.Single(approvals, s => s == HttpStatusCode.OK);
            var active = await owner.GetOk<BillingOverviewDto>("/api/v1/business/billing");
            var first = Assert.Single(active.Subscriptions);
            Assert.True(first.Active);
            Assert.Equal((3, true), (active.Entitlements.MaxCatalogueItems, active.Entitlements.Featured));
            Assert.True((await api.CreateClient().GetOk<BusinessDetailDto>($"/api/v1/businesses/{business.Id}")).Business.Featured);
            await owner.PostOk<ItemDto>("/api/v1/business/items", new ItemRequest(ItemType.Service, "Second", null, null, null));

            // Renewal of the same plan continues from the current end.
            var renewal = await owner.PostOk<PaymentDto>("/api/v1/business/billing/payments", new StartPaymentRequest(plan.Id));
            await owner.PostOk<PaymentDto>($"/api/v1/business/billing/payments/{renewal.Id}/proof", new ProofRequest("p.pdf", pdf));
            await admin.PostOk<PaymentDto>($"/api/v1/admin/billing/payments/{renewal.Id}/approve", new ReviewPaymentRequest(null));
            var renewed = (await owner.GetOk<BillingOverviewDto>("/api/v1/business/billing")).Subscriptions;
            Assert.Equal(first.EndsAt, renewed.Single(s => !s.Active).StartsAt, TimeSpan.FromMilliseconds(1));

            var third = await owner.PostOk<PaymentDto>("/api/v1/business/billing/payments", new StartPaymentRequest(plan.Id));
            await owner.PostOk<PaymentDto>($"/api/v1/business/billing/payments/{third.Id}/proof", new ProofRequest("p.pdf", pdf));
            var reject = $"/api/v1/admin/billing/payments/{third.Id}/reject";
            Assert.Equal(HttpStatusCode.BadRequest, await admin.Status(HttpMethod.Post, reject, new ReviewPaymentRequest(null)));
            Assert.Equal(PaymentStatus.Rejected, (await admin.PostOk<PaymentDto>(reject, new ReviewPaymentRequest("Amount not received"))).Status);

            var ownerId = (await admin.GetOk<AdminBusinessDetailDto>($"/api/v1/admin/businesses/{business.Id}")).Owner.Id;
            api.Clock.Advance(TimeSpan.FromDays(61));
            try
            {
                // Bearer tokens are validated against real time, so ask the service directly.
                using var scope = api.Services.CreateScope();
                var expired = await scope.ServiceProvider.GetRequiredService<BillingService>().OverviewAsync(ownerId, default);
                Assert.DoesNotContain(expired.Subscriptions, s => s.Active);
                Assert.Equal((1, false), (expired.Entitlements.MaxCatalogueItems, expired.Entitlements.Featured));
            }
            finally
            {
                api.Clock.Advance(TimeSpan.FromDays(-61));
            }

            var audit = await admin.GetOk<List<AuditDto>>("/api/v1/admin/audit");
            Assert.Contains(audit, a => a.Action == "payment.approve" && a.TargetId == payment.Id.ToString());
            Assert.DoesNotContain(audit, a => a.Detail?.Contains("0000000000", StringComparison.Ordinal) == true);
        }
        finally
        {
            // Settings are global: restore unlimited free listings for other tests.
            await admin.PutOk<BillingSettingsDto>("/api/v1/admin/billing/settings", new BillingSettingsRequest(null, null, null, null, null, null));
        }
    }

    [Fact]
    public async Task Assistant_only_returns_directory_records_and_falls_back_to_keywords()
    {
        var word = "zebrafix" + Guid.NewGuid().ToString("N")[..8];
        var (_, business) = await ListedAsync(word + " repairs", null, null);
        var (customer, _) = await api.RegisterAsync("customer");
        Assert.Equal(HttpStatusCode.Unauthorized,
            await api.CreateClient().Status(HttpMethod.Post, "/api/v1/assistant/recommend", new AssistantRequest(word)));

        var fallback = await customer.PostOk<AssistantResponse>("/api/v1/assistant/recommend", new AssistantRequest("I need " + word));
        Assert.False(fallback.UsedAi);
        Assert.Equal(business.Id, Assert.Single(fallback.Businesses).Id);
    }

    [Theory]
    [InlineData(200, "{\"choices\":[{\"message\":{\"content\":\"{\\\"ids\\\":[\\\"11111111-1111-1111-1111-111111111111\\\",\\\"nonsense\\\"]}\"}}]}", 1)]
    [InlineData(200, "{\"choices\":[]}", null)]
    [InlineData(200, "not json", null)]
    [InlineData(500, "{}", null)]
    public async Task Groq_answers_are_parsed_defensively(int status, string body, int? count)
    {
        var handler = new StubHandler((HttpStatusCode)status, body);
        var recommender = new GroqRecommender(
            new HttpClient(handler) { BaseAddress = new Uri("https://groq.invalid/") },
            new GroqOptions { Enabled = true, ApiKey = "test-key", Model = "test-model" },
            NullLogger<GroqRecommender>.Instance);
        var ids = await recommender.RankAsync("help", [new AssistantCandidate(Guid.NewGuid(), "A", "B", "C", "D", [])], default);
        Assert.Equal(count, ids?.Count);
        Assert.Equal("Bearer test-key", handler.Authorization);
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
