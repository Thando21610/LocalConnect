# /// script
# dependencies = ["playwright==1.57.0"]
# ///
"""Customer -> business -> admin journey through the real web UI.

    WEB_URL=... ADMIN_EMAIL=... ADMIN_PASSWORD=... uv run tests/e2e/journey.py

Creates throwaway accounts, then suspends the test business and users so nothing stays public.
Run `uv run --with playwright==1.57.0 playwright install --with-deps chromium` once first.
"""

import os
import re
import secrets

from playwright.sync_api import expect, sync_playwright

WEB = os.environ.get("WEB_URL", "http://localhost:8080").rstrip("/")
ADMIN_EMAIL = os.environ["ADMIN_EMAIL"]
ADMIN_PASSWORD = os.environ["ADMIN_PASSWORD"]
SHOTS = os.environ.get("SHOTS_DIR", "/tmp/e2e-shots")
RUN = secrets.token_hex(3)
PASSWORD = f"E2e-{secrets.token_urlsafe(12)}-7"
BUSINESS = f"E2E Test Plumbing {RUN}"
OWNER_EMAIL = f"e2e-owner-{RUN}@example.com"
CUSTOMER_EMAIL = f"e2e-customer-{RUN}@example.com"

expect.set_options(timeout=20_000)


def step(text):
    print(f"PASS {text}", flush=True)


def fill(page, label, value):
    box = page.get_by_role("textbox", name=label)
    box.click()
    page.wait_for_timeout(150)
    box.press("ControlOrMeta+a")
    box.press_sequentially(value)
    page.wait_for_timeout(100)


def press(page, name, exact=True):
    page.get_by_role("button", name=name, exact=exact).click()


def choose(page, dropdown, option):
    page.get_by_role("button", name=re.compile(dropdown)).click()
    page.wait_for_timeout(500)
    page.get_by_role("menuitem", name=option).or_(page.get_by_role("button", name=option, exact=True)).last.click()
    page.wait_for_timeout(500)


def see(page, text):
    """Flutter exposes text either as content or as an accessible name."""
    pattern = re.compile(re.escape(text))
    target = page.get_by_text(pattern).or_(page.get_by_label(pattern)).or_(page.get_by_role("group", name=pattern))
    expect(target.first).to_be_attached()


def go(page, path):
    page.goto(f"{WEB}/#{path}")
    page.wait_for_timeout(1500)


def shot(page, name):
    page.wait_for_timeout(1200)
    page.screenshot(path=f"{SHOTS}/{name}.png")


def register(page, role, name, email):
    go(page, "/signin")
    page.get_by_role("button", name="Create an account").click()
    if role:
        choose(page, "I am a", role)
    fill(page, "Your name", name)
    fill(page, "Email", email)
    fill(page, "Password", PASSWORD)
    press(page, "Create account")


def sign_in(page, email, password):
    go(page, "/signin")
    fill(page, "Email", email)
    fill(page, "Password", password)
    press(page, "Sign in")


def main():
    os.makedirs(SHOTS, exist_ok=True)
    errors = []
    with sync_playwright() as p:
        browser = p.chromium.launch()

        def window(width=1280, height=800):
            page = browser.new_context(viewport={"width": width, "height": height}).new_page()
            page.on("pageerror", lambda e: errors.append(str(e)))
            page.goto(WEB)
            page.wait_for_timeout(5000)
            return page

        owner, admin, customer = window(), window(), window(390, 844)

        register(owner, "Business owner", "E2E Owner", OWNER_EMAIL)
        press(owner, "Create business profile")
        fill(owner, "Business name", BUSINESS)
        choose(owner, "Category", "Home services")
        fill(owner, "Description", "Automated test listing for geyser repairs.")
        fill(owner, "Town or city", "Gqeberha")
        press(owner, "Submit for verification")
        see(owner, "Waiting for verification")
        step("business owner registers and submits a profile")

        press(owner, "Products and services")
        press(owner, "Add item")
        fill(owner, "Name", "Geyser replacement")
        fill(owner, "Price in rand (blank for on request)", "4500")
        press(owner, "Save item")
        see(owner, "R 4,500.00")
        step("business owner adds a priced service")

        sign_in(admin, ADMIN_EMAIL, ADMIN_PASSWORD)
        see(admin, BUSINESS)
        shot(admin, "1-admin-pending")
        press(admin, "Verify")
        see(admin, "Verify: done")
        step("admin verifies the business")

        register(customer, None, "E2E Customer", CUSTOMER_EMAIL)
        see(customer, "Discover what’s local.")
        fill(customer, "Business or service", BUSINESS)
        customer.keyboard.press("Enter")
        customer.wait_for_timeout(2000)
        customer.mouse.move(195, 500)
        customer.mouse.wheel(0, 600)
        customer.wait_for_timeout(800)
        shot(customer, "2-customer-search-mobile")
        customer.get_by_role("button", name=re.compile(re.escape(BUSINESS))).click()
        see(customer, "Products and services")
        press(customer, "Send enquiry")
        fill(customer, "Subject", "Geyser burst")
        fill(customer, "Message", "Can you replace a geyser this week?")
        press(customer, "Send enquiry")
        see(customer, "Can you replace a geyser this week?")
        thread = customer.url.split("#")[1]
        step("customer registers, searches, opens the listing and sends an enquiry")

        go(owner, "/biz/enquiries")
        owner.get_by_role("button", name=re.compile("Geyser burst")).click()
        press(owner, "Reply")
        fill(owner, "Message", "Yes, Thursday works.")
        press(owner, "Send reply")
        see(owner, "Yes, Thursday works.")
        press(owner, "Create quotation")
        fill(owner, "Line 1 description", "150L geyser fitted")
        fill(owner, "Quantity", "1")
        fill(owner, "Unit price (R)", "5000")
        press(owner, "Send to customer")
        see(owner, "Quotation: Geyser burst")
        step("business replies and sends a quotation")

        go(customer, "/quotes")
        see(customer, "R 5,000.00")
        shot(customer, "3-customer-quote-mobile")
        press(customer, "Accept")
        press(customer, "Confirm accept")
        see(customer, "Accepted")
        step("customer accepts the quotation")

        go(customer, "/")
        go(customer, thread)
        customer.reload()
        customer.wait_for_timeout(6000)
        see(customer, "Yes, Thursday works.")
        see(customer, "Accepted the quotation.")
        step("session and conversation persist across a full reload")

        go(owner, "/biz")
        owner.reload()
        owner.wait_for_timeout(6000)
        see(owner, "Accepted quotations")
        see(owner, "R 5,000.00")
        shot(owner, "4-business-dashboard")

        go(customer, "/admin")
        see(customer, "Discover what’s local.")
        step("customer cannot open the admin area")

        # Clean up: hide the test listing and disable the test accounts.
        go(admin, "/")
        go(admin, "/admin")
        press(admin, "Refresh")
        admin.get_by_role("checkbox", name="Verified").or_(admin.get_by_role("button", name="Verified", exact=True)).first.click()
        see(admin, BUSINESS)
        # Only this run's listing may be touched.
        card = admin.get_by_role("group").filter(has_text=BUSINESS)
        target = card.get_by_role("button", name="Suspend", exact=True)
        if target.count() != 1:
            target = admin.get_by_role("button", name="Suspend", exact=True)
            assert target.count() == 1, "refusing to guess which listing to suspend"
        target.click()
        fill(admin, "Reason", "Automated end-to-end test listing")
        press(admin, "Confirm")
        see(admin, "Suspend: done")
        step("admin suspends the test listing")

        go(customer, "/")
        fill(customer, "Business or service", BUSINESS)
        customer.keyboard.press("Enter")
        customer.wait_for_timeout(2000)
        customer.mouse.move(195, 500)
        customer.mouse.wheel(0, 600)
        see(customer, "No businesses match your search")
        step("suspended listing is gone from public search")

        for email in (OWNER_EMAIL, CUSTOMER_EMAIL):
            go(admin, "/")
            go(admin, "/admin")
            press(admin, "Refresh")
            admin.get_by_role("checkbox", name="Users").or_(admin.get_by_role("button", name="Users", exact=True)).last.click()
            fill(admin, "Search by name or email, then press Enter", email)
            admin.keyboard.press("Enter")
            see(admin, email)
            expect(admin.get_by_role("button", name="Suspend user")).to_have_count(1)
            press(admin, "Suspend user")
            fill(admin, "Reason", "Automated end-to-end test account")
            press(admin, "Confirm")
            see(admin, "Suspend user: done")
        step("admin suspends the test accounts")

        admin.get_by_role("checkbox", name="Audit history").or_(admin.get_by_role("button", name="Audit history")).first.click()
        see(admin, "business.verify")
        see(admin, "user.suspend")
        shot(admin, "5-admin-audit")
        step("moderation is recorded in the audit history")

        assert not errors, f"page errors: {errors}"
        browser.close()
    print("JOURNEY PASSED")


if __name__ == "__main__":
    main()
