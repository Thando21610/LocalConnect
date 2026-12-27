using System.Net;
using LocalConnect.Application;
using LocalConnect.Application.Common;
using LocalConnect.Domain;
using Xunit;

namespace LocalConnect.Api.Tests;

public sealed class AdminTests(ApiFactory api)
{
    private static string Unique(string prefix) => $"{prefix} {Guid.NewGuid():N}"[..Math.Min(prefix.Length + 13, 60)];

    private static string Email() => $"{Guid.NewGuid():N}@test.local";

    private static BusinessRequest Profile(string name, int category = 2) =>
        new(category, name, "Automated test listing description.", "Testville", null, null, null, null, null);

    private static Task<UserDto> CreateUser(HttpClient admin, UserRole role) =>
        admin.PostOk<UserDto>("/api/v1/admin/users", new AdminCreateUserRequest(Email(), ApiFactory.Password, "Created " + role, null, role));

    private async Task<HttpClient> SignIn(string email, string password = ApiFactory.Password)
    {
        var client = api.CreateClient();
        client.Authorize(await client.PostOk<AuthResponse>("/api/v1/auth/login", new LoginRequest(email, password)));
        return client;
    }

    [Fact]
    public async Task Users_can_be_created_read_edited_suspended_deleted_and_restored()
    {
        var admin = await api.AdminAsync();
        var created = await CreateUser(admin, UserRole.Customer);
        var client = await SignIn(created.Email);

        var found = await admin.GetOk<Page<UserDto>>($"/api/v1/admin/users?q={created.Email}&role=Customer&state=active");
        Assert.Equal(created.Id, Assert.Single(found.Items).Id);
        Assert.Equal(0, (await admin.GetOk<AdminUserDetailDto>($"/api/v1/admin/users/{created.Id}")).Enquiries);

        var email = Email();
        var edited = await admin.PutOk<UserDto>($"/api/v1/admin/users/{created.Id}",
            new AdminUpdateUserRequest(email, "Renamed Person", "000", UserRole.BusinessOwner, "Reset-horse-77"));
        Assert.Equal((email, UserRole.BusinessOwner), (edited.Email, edited.Role));
        // A role change takes effect on the very next request, not when the token expires.
        Assert.Equal(HttpStatusCode.Unauthorized, await client.Status(HttpMethod.Get, "/api/v1/auth/me"));
        client = await SignIn(email, "Reset-horse-77");

        await admin.PostOk<UserDto>($"/api/v1/admin/users/{created.Id}/suspend", new ModerationRequest("Testing"));
        Assert.Equal(HttpStatusCode.Unauthorized, await client.Status(HttpMethod.Get, "/api/v1/auth/me"));
        await admin.PostOk<UserDto>($"/api/v1/admin/users/{created.Id}/reactivate", new ModerationRequest(null));

        var owner = await SignIn(email, "Reset-horse-77");
        var business = await owner.PostOk<BusinessDto>("/api/v1/business/profile", Profile(Unique("Owned")));
        await admin.PostOk<BusinessDto>($"/api/v1/admin/businesses/{business.Id}/verify", new ModerationRequest(null));
        // Demoting an owner would orphan the listing.
        Assert.Equal(HttpStatusCode.Conflict, await admin.Status(HttpMethod.Put, $"/api/v1/admin/users/{created.Id}",
            new AdminUpdateUserRequest(email, "Renamed Person", null, UserRole.Customer)));

        Assert.Equal(HttpStatusCode.NoContent,
            await admin.Status(HttpMethod.Post, $"/api/v1/admin/users/{created.Id}/delete", new ModerationRequest("Left the platform")));
        Assert.Equal(HttpStatusCode.Unauthorized, await owner.Status(HttpMethod.Get, "/api/v1/auth/me"));
        Assert.Equal(HttpStatusCode.NotFound, await api.CreateClient().Status(HttpMethod.Get, $"/api/v1/businesses/{business.Id}"));
        Assert.Empty((await admin.GetOk<Page<UserDto>>($"/api/v1/admin/users?q={email}")).Items);
        Assert.True(Assert.Single((await admin.GetOk<Page<UserDto>>($"/api/v1/admin/users?q={email}&state=deleted")).Items).IsDeleted);
        Assert.Equal(HttpStatusCode.Conflict,
            await admin.Status(HttpMethod.Post, $"/api/v1/admin/businesses/{business.Id}/restore", new { }));

        var restored = await admin.PostOk<UserDto>($"/api/v1/admin/users/{created.Id}/reactivate", new ModerationRequest(null));
        Assert.False(restored.IsDeleted);
        await admin.PostOk<AdminBusinessDetailDto>($"/api/v1/admin/businesses/{business.Id}/restore", new { });
        Assert.Equal(HttpStatusCode.OK, await api.CreateClient().Status(HttpMethod.Get, $"/api/v1/businesses/{business.Id}"));

        var actions = (await admin.GetOk<List<AuditDto>>("/api/v1/admin/audit")).Where(a => a.TargetId == created.Id.ToString()).Select(a => a.Action).ToList();
        Assert.Equal(["user.restore", "user.delete", "user.reactivate", "user.suspend", "user.update", "user.create"], actions);
    }

    [Fact]
    public async Task Administrators_cannot_lock_themselves_or_the_platform_out()
    {
        var admin = await api.AdminAsync();
        var me = await admin.GetOk<UserDto>("/api/v1/auth/me");
        var url = $"/api/v1/admin/users/{me.Id}";
        Assert.Equal(HttpStatusCode.Forbidden, await admin.Status(HttpMethod.Post, url + "/suspend", new ModerationRequest("x")));
        Assert.Equal(HttpStatusCode.Forbidden, await admin.Status(HttpMethod.Post, url + "/delete", new ModerationRequest("x")));
        Assert.Equal(HttpStatusCode.Forbidden, await admin.Status(HttpMethod.Put, url,
            new AdminUpdateUserRequest(me.Email, me.DisplayName, null, UserRole.Customer)));

        // Two administrators demoting each other at once must leave at least one.
        var first = await CreateUser(admin, UserRole.Admin);
        var second = await CreateUser(admin, UserRole.Admin);
        var a = await SignIn(first.Email);
        var b = await SignIn(second.Email);
        var results = await Task.WhenAll(
            a.Status(HttpMethod.Put, $"/api/v1/admin/users/{second.Id}", new AdminUpdateUserRequest(second.Email, "Second", null, UserRole.Customer)),
            b.Status(HttpMethod.Put, $"/api/v1/admin/users/{first.Id}", new AdminUpdateUserRequest(first.Email, "First", null, UserRole.Customer)));
        Assert.Single(results, s => s == HttpStatusCode.OK);
        foreach (var other in new[] { first, second })
        {
            await admin.Status(HttpMethod.Post, $"/api/v1/admin/users/{other.Id}/delete", new ModerationRequest("cleanup"));
        }
    }

    [Theory]
    [InlineData("customer")]
    [InlineData("business")]
    public async Task Admin_writes_are_refused_to_other_roles(string role)
    {
        var (client, session) = await api.RegisterAsync(role);
        var id = Guid.NewGuid();
        (HttpMethod, string, object?)[] calls =
        [
            (HttpMethod.Post, "/api/v1/admin/users", new AdminCreateUserRequest(Email(), ApiFactory.Password, "Root", null, UserRole.Admin)),
            (HttpMethod.Put, $"/api/v1/admin/users/{session.User.Id}", new AdminUpdateUserRequest(session.User.Email, "Root", null, UserRole.Admin)),
            (HttpMethod.Post, $"/api/v1/admin/users/{id}/delete", new ModerationRequest("x")),
            (HttpMethod.Post, "/api/v1/admin/businesses", new AdminCreateBusinessRequest(session.User.Id, Profile("Nope"), true)),
            (HttpMethod.Put, $"/api/v1/admin/businesses/{id}/owner", new ReassignOwnerRequest(session.User.Id, "mine")),
            (HttpMethod.Post, $"/api/v1/admin/businesses/{id}/archive", new ModerationRequest("x")),
            (HttpMethod.Delete, "/api/v1/admin/categories/1", null),
            (HttpMethod.Put, "/api/v1/admin/billing/settings", new BillingSettingsRequest("a", "b", "c", "d", null, null)),
            (HttpMethod.Post, "/api/v1/admin/billing/plans", new PlanRequest("Mine", null, 1, 30, null, true)),
            (HttpMethod.Post, $"/api/v1/admin/billing/payments/{id}/approve", new ReviewPaymentRequest(null)),
        ];
        foreach (var (method, url, body) in calls)
        {
            Assert.Equal(HttpStatusCode.Forbidden, await client.Status(method, url, body));
            Assert.Equal(HttpStatusCode.Unauthorized, await api.CreateClient().Status(method, url, body));
        }
    }

    [Fact]
    public async Task Businesses_catalogue_and_categories_are_managed_without_breaking_history()
    {
        var admin = await api.AdminAsync();
        var category = await admin.PostOk<CategoryDto>("/api/v1/admin/categories", new CategoryRequest(Unique("Cat")));
        var spare = await admin.PostOk<CategoryDto>("/api/v1/admin/categories", new CategoryRequest(Unique("Spare")));
        var first = await CreateUser(admin, UserRole.BusinessOwner);
        var second = await CreateUser(admin, UserRole.BusinessOwner);

        var name = Unique("Managed");
        var detail = await admin.PostOk<AdminBusinessDetailDto>("/api/v1/admin/businesses",
            new AdminCreateBusinessRequest(first.Id, Profile(name, category.Id), true));
        var id = detail.Business.Id;
        var url = $"/api/v1/admin/businesses/{id}";
        Assert.Equal(BusinessStatus.Verified, detail.Business.Status);
        Assert.Equal(HttpStatusCode.Conflict, await admin.Status(HttpMethod.Delete, $"/api/v1/admin/categories/{category.Id}"));
        Assert.Equal(HttpStatusCode.NoContent, await admin.Status(HttpMethod.Delete, $"/api/v1/admin/categories/{spare.Id}"));
        var listed = await admin.GetOk<List<CategoryDto>>("/api/v1/admin/categories");
        Assert.Equal(1, listed.Single(c => c.Id == category.Id).BusinessCount);

        // A deactivated category can stay on listings that already have it.
        await admin.PutOk<CategoryDto>($"/api/v1/admin/categories/{category.Id}", new CategoryRequest(category.Name, false));
        var edited = await admin.PutOk<AdminBusinessDetailDto>(url, Profile(name + " edited", category.Id));
        Assert.Equal(name + " edited", edited.Business.Name);

        var item = await admin.PostOk<ItemDto>(url + "/items", new ItemRequest(ItemType.Product, "Widget", null, 10, null));
        await admin.PutOk<ItemDto>($"{url}/items/{item.Id}", new ItemRequest(ItemType.Product, "Widget 2", null, 12, null));
        Assert.Equal("Widget 2", Assert.Single((await admin.GetOk<AdminBusinessDetailDto>(url)).Items).Name);
        Assert.Equal(HttpStatusCode.NoContent, await admin.Status(HttpMethod.Delete, $"{url}/items/{item.Id}"));

        var (customer, _) = await api.RegisterAsync("customer");
        var enquiry = await customer.PostOk<EnquiryDetailDto>("/api/v1/enquiries", new CreateEnquiryRequest(id, null, "History", "Please keep this."));

        await admin.PutOk<AdminBusinessDetailDto>(url + "/owner", new ReassignOwnerRequest(second.Id, "Sold the business"));
        var newOwner = await SignIn(second.Email);
        var oldOwner = await SignIn(first.Email);
        Assert.Equal(HttpStatusCode.OK, await newOwner.Status(HttpMethod.Get, $"/api/v1/enquiries/{enquiry.Enquiry.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await oldOwner.Status(HttpMethod.Get, $"/api/v1/enquiries/{enquiry.Enquiry.Id}"));

        Assert.Equal(HttpStatusCode.NoContent, await admin.Status(HttpMethod.Post, url + "/archive", new ModerationRequest("Closed down")));
        Assert.Equal(HttpStatusCode.NotFound, await customer.Status(HttpMethod.Get, $"/api/v1/businesses/{id}"));
        Assert.Equal(HttpStatusCode.Forbidden, await newOwner.Status(HttpMethod.Put, "/api/v1/business/profile", Profile("Back again", category.Id)));
        Assert.Equal(HttpStatusCode.OK, await customer.Status(HttpMethod.Get, $"/api/v1/enquiries/{enquiry.Enquiry.Id}"));
        Assert.Contains((await admin.GetOk<Page<BusinessDto>>($"/api/v1/admin/businesses?archived=true&q={Uri.EscapeDataString(name)}")).Items, b => b.Id == id);

        var status = await admin.PutOk<EnquiryDetailDto>($"/api/v1/admin/enquiries/{enquiry.Enquiry.Id}/status", new EnquiryStatusRequest(EnquiryStatus.Closed));
        Assert.Equal(EnquiryStatus.Closed, status.Enquiry.Status);

        var actions = (await admin.GetOk<List<AuditDto>>("/api/v1/admin/audit")).Where(x => x.TargetId == id.ToString()).Select(x => x.Action).ToList();
        Assert.Equal(["business.archive", "business.reassign", "business.update", "business.create"], actions);
    }
}
