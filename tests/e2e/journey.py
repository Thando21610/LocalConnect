# /// script
# dependencies = ["playwright==1.57.0"]
# ///
"""Customer, business and administrator journeys through the real web UI.

Run `tests/e2e/run.sh`, which starts a throwaway database, API and web build. The journey
creates and deletes records, so it refuses to run against anything but this machine.
"""

import os
import re
import secrets
from urllib.parse import urlsplit

from playwright.sync_api import Error as PlaywrightError
from playwright.sync_api import expect, sync_playwright

WEB = os.environ.get("WEB_URL", "http://localhost:8080").rstrip("/")
if urlsplit(WEB).hostname not in {"localhost", "127.0.0.1"}:
    raise SystemExit("Refusing to run: this journey writes data and only runs against localhost.")
ADMIN_EMAIL = os.environ["ADMIN_EMAIL"]
ADMIN_PASSWORD = os.environ["ADMIN_PASSWORD"]
SHOTS = os.environ.get("SHOTS_DIR", "/tmp/e2e-shots")
RUN = secrets.token_hex(3)
PASSWORD = f"E2e-{secrets.token_urlsafe(12)}-7"
BUSINESS = f"E2E Test Plumbing {RUN}"
MANAGED = f"E2E Managed Shop {RUN}"
OWNER_EMAIL = f"e2e-owner-{RUN}@example.com"
SECOND_OWNER_EMAIL = f"e2e-owner2-{RUN}@example.com"
CUSTOMER_EMAIL = f"e2e-customer-{RUN}@example.com"
# Synthetic points in open ocean, only ever given to the test browser.
AT_BUSINESS = {"latitude": 0.02, "longitude": 0.02}
NEARBY = {"latitude": 0.03, "longitude": 0.02}

expect.set_options(timeout=20_000)
PAGES = []


def step(text):
    print(f"PASS {text}", flush=True)


def settle(page, ms=700):
    page.wait_for_timeout(ms)


def reveal(page, target):
    """Flutter only builds what is near the viewport, so scroll until the control exists."""
    size = page.viewport_size
    page.mouse.move(size["width"] / 2, size["height"] / 2)
    for delta in [0] + [-4000] + [350] * 14:
        if delta:
            page.mouse.wheel(0, delta)
            settle(page, 350)
        try:
            target.first.wait_for(state="attached", timeout=2500 if delta == 0 else 400)
            return target.first
        except Exception:
            pass
    expect(target.first).to_be_attached(timeout=1000)
    return target.first


def button(page, name, exact=True):
    return page.get_by_role("button", name=name, exact=exact)


def press(page, name, exact=True):
    reveal(page, button(page, name, exact)).click()
    settle(page)


def chip(page, name):
    reveal(page, page.get_by_role("checkbox", name=name, exact=True).or_(button(page, name))).click()
    settle(page)


def card(page, text):
    """A tappable row."""
    reveal(page, button(page, re.compile(re.escape(text)), False)).click()
    settle(page, 1200)


def fill(page, label, value):
    box = reveal(page, page.get_by_role("textbox", name=label))
    try:
        box.click(timeout=3000)
    except PlaywrightError:
        # Flutter's semantics overlay can lag the canvas after a scroll; focus starts editing too.
        box.focus()
    settle(page, 150)
    box.press("ControlOrMeta+a")
    box.press("Delete")
    box.press_sequentially(value)
    settle(page, 150)


def choose(page, dropdown, option):
    reveal(page, button(page, re.compile(dropdown), False)).click()
    settle(page, 500)
    page.get_by_role("menuitem", name=option).or_(button(page, option)).last.click()
    settle(page, 500)


def see(page, text):
    """Flutter exposes text either as content or as an accessible name."""
    pattern = re.compile(re.escape(text))
    reveal(page, page.get_by_text(pattern).or_(page.get_by_label(pattern)).or_(page.get_by_role("group", name=pattern)))


def toast(page, text):
    """A snackbar is pinned to the screen and short-lived: poll for it without scrolling."""
    pattern = re.compile(re.escape(text))
    expect(page.get_by_text(pattern).or_(page.get_by_label(pattern)).first).to_be_attached()


def go(page, path):
    page.goto(f"{WEB}/#{path}")
    settle(page, 1800)


def shot(page, name, size=None):
    before = page.viewport_size
    if size:
        page.set_viewport_size({"width": size[0], "height": size[1]})
    settle(page, 1500)
    page.screenshot(path=f"{SHOTS}/{name}.png")
    if size:
        page.set_viewport_size(before)
        settle(page)


def register(page, role, name, email):
    go(page, "/signin")
    press(page, "Create an account")
    if role:
        choose(page, "I am a", role)
    fill(page, "Your name", name)
    fill(page, "Email", email)
    fill(page, "Password", PASSWORD)
    press(page, "Create account")
    settle(page, 2000)


def sign_in(page, email, password):
    go(page, "/signin")
    fill(page, "Email", email)
    fill(page, "Password", password)
    press(page, "Sign in")
    settle(page, 2000)


def discovery_and_conversation(owner, admin, customer):
    register(owner, "Business owner", "E2E Owner", OWNER_EMAIL)
    press(owner, "Create business profile")
    fill(owner, "Business name", BUSINESS)
    choose(owner, "Category", "Home services")
    fill(owner, "Description", "Automated test listing for geyser repairs.")
    fill(owner, "Town or city", "Testville")
    press(owner, "Use my current location as the business location")
    press(owner, "Submit for verification")
    see(owner, "Waiting for verification")
    step("owner registers and submits a profile with a location")

    press(owner, "Products and services")
    press(owner, "Add item")
    fill(owner, "Name", "Geyser replacement")
    fill(owner, "Price in rand (blank for on request)", "4500")
    press(owner, "Save item")
    see(owner, "R 4,500.00")
    card(owner, "Geyser replacement")
    fill(owner, "Price in rand (blank for on request)", "4600")
    press(owner, "Save item")
    see(owner, "R 4,600.00")
    press(owner, "Add item")
    fill(owner, "Name", "Temporary item")
    press(owner, "Save item")
    press(owner, "Archive Temporary item")
    press(owner, "Archive")
    toast(owner, "Item archived")
    step("owner creates, edits and archives catalogue items")

    sign_in(admin, ADMIN_EMAIL, ADMIN_PASSWORD)
    see(admin, BUSINESS)
    shot(admin, "01-admin-pending", (1280, 800))
    press(admin, "Verify")
    toast(admin, "Verify: done")
    step("admin verifies the business")

    register(customer, None, "E2E Customer", CUSTOMER_EMAIL)
    see(customer, "Discover what’s local.")
    fill(customer, "Business or service", BUSINESS)
    customer.keyboard.press("Enter")
    settle(customer, 2000)
    card(customer, BUSINESS)
    see(customer, "Products and services")
    shot(customer, "02-customer-business-phone")
    press(customer, "Save")
    see(customer, "Saved")
    press(customer, "Send enquiry")
    fill(customer, "Subject", "Geyser burst")
    fill(customer, "Message", "Can you replace a geyser this week?")
    press(customer, "Send enquiry")
    see(customer, "Can you replace a geyser this week?")
    thread = customer.url.split("#")[1]
    go(customer, "/saved")
    see(customer, BUSINESS)
    step("customer registers, searches, saves the listing and sends an enquiry")

    go(owner, "/biz/enquiries")
    chip(owner, "New")
    card(owner, "Geyser burst")
    press(owner, "Reply")
    fill(owner, "Message", "Yes, Thursday works.")
    press(owner, "Send reply")
    see(owner, "Yes, Thursday works.")
    shot(owner, "03-owner-conversation", (1280, 800))
    press(owner, "Create quotation")
    fill(owner, "Line 1 description", "150L geyser fitted")
    fill(owner, "Quantity", "1")
    fill(owner, "Unit price (R)", "5000")
    press(owner, "Save draft")
    press(owner, "Edit draft")
    fill(owner, "Unit price (R)", "5200")
    press(owner, "Send to customer")
    see(owner, "Quotation: Geyser burst")
    step("owner filters the inbox, replies, drafts, edits and sends a quotation")

    go(customer, "/quotes")
    see(customer, "R 5,200.00")
    shot(customer, "04-customer-quote-phone")
    press(customer, "Accept")
    press(customer, "Confirm accept")
    see(customer, "Accepted")
    step("customer accepts the quotation")

    go(customer, thread)
    customer.reload()
    settle(customer, 6000)
    see(customer, "Yes, Thursday works.")
    press(customer, "Reply")
    fill(customer, "Message", "Great, see you then.")
    press(customer, "Send reply")
    see(customer, "Great, see you then.")
    step("session persists across a reload and the customer replies")

    go(customer, "/account")
    press(customer, "Edit profile")
    fill(customer, "Your name", "E2E Customer Renamed")
    press(customer, "Save profile")
    see(customer, "E2E Customer Renamed")
    new_password = PASSWORD + "x"
    press(customer, "Change password")
    fill(customer, "Current password", PASSWORD)
    fill(customer, "New password", new_password)
    press(customer, "Update password")
    toast(customer, "Password changed")
    press(customer, "Sign out")
    settle(customer, 1500)
    sign_in(customer, CUSTOMER_EMAIL, new_password)
    go(customer, "/admin")
    see(customer, "Discover what’s local.")
    step("customer edits the profile, changes password, signs out and in, and cannot open admin")

    go(owner, "/biz")
    see(owner, "Accepted quotations")
    see(owner, "R 5,200.00")
    shot(owner, "05-owner-dashboard", (1280, 800))
    step("owner dashboard reflects the accepted quotation")



def guest_recommendations(browser_window):
    guest = browser_window(390, 844)
    go(guest, "/")
    press(guest, "Help me choose")
    fill(guest, "What do you need?", "geyser repairs")
    press(guest, "Suggest businesses")
    see(guest, BUSINESS)
    step("guest can request recommendations and receives a verified directory listing")

    go(guest, "/admin")
    assert "/signin" in guest.url, f"guest was not redirected from admin: {guest.url}"
    step("guest cannot open the administrator workspace")



def location(browser_window):
    near = browser_window(390, 844, geolocation=NEARBY)
    near.goto(WEB)
    press(near, "Near me")
    settle(near, 2000)
    see(near, "1.1 km away")
    see(near, BUSINESS)
    shot(near, "06-nearby-phone", (390, 1100))
    step("location granted: nearby results show the distance")

    denied = browser_window(820, 1180)
    press(denied, "Near me")
    see(denied, "Search by town or area instead")
    shot(denied, "07-location-denied-tablet")
    fill(denied, "Town or area", "Testville")
    denied.keyboard.press("Enter")
    settle(denied, 2000)
    see(denied, BUSINESS)
    step("location denied: a clear message, and town search still works")


def administration(owner, admin):
    person = f"E2E Person {RUN}"
    person_email = f"e2e-person-{RUN}@example.com"
    go(admin, "/admin?section=users")
    press(admin, "Add user")
    fill(admin, "Name", person)
    fill(admin, "Email", person_email)
    fill(admin, "Temporary password", PASSWORD)
    press(admin, "Save user")
    toast(admin, "User saved")
    fill(admin, "Search by name or email, then press Enter", person_email)
    admin.keyboard.press("Enter")
    settle(admin, 1500)
    card(admin, person)
    press(admin, "Edit user")
    fill(admin, "Name", person + " edited")
    choose(admin, "Role", "Business owner")
    press(admin, "Save user")
    see(admin, person + " edited")
    press(admin, "Suspend user")
    fill(admin, "Reason", "E2E suspend")
    press(admin, "Confirm")
    see(admin, "Suspended")
    press(admin, "Reactivate user")
    toast(admin, "Reactivate user: done")
    shot(admin, "08-admin-user-detail", (1280, 800))
    press(admin, "Delete user")
    fill(admin, "Reason", "E2E delete")
    press(admin, "Confirm")
    see(admin, "Deleted")
    press(admin, "Restore user")
    toast(admin, "Restore user: done")
    step("admin creates, edits, changes role, suspends, deletes and restores a user")

    second = owner
    go(second, "/account")
    press(second, "Sign out")
    settle(second, 1500)
    register(second, "Business owner", "E2E Second Owner", SECOND_OWNER_EMAIL)

    go(admin, "/admin")
    press(admin, "Add business")
    fill(admin, "Owner email (an existing business owner)", person_email)
    fill(admin, "Business name", MANAGED)
    choose(admin, "Category", "Home services")
    fill(admin, "Description", "Automated test listing managed by an administrator.")
    fill(admin, "Town or city", "Testville")
    choose(admin, "Publish", "Verify now")
    press(admin, "Create business")
    see(admin, person_email)
    press(admin, "Edit business")
    fill(admin, "Street address or area", "1 Test Road")
    press(admin, "Save business")
    see(admin, "1 Test Road")
    press(admin, "Add item")
    fill(admin, "Name", "Admin item")
    press(admin, "Save item")
    see(admin, "Admin item")
    press(admin, "Change owner")
    fill(admin, "New owner email", SECOND_OWNER_EMAIL)
    fill(admin, "Reason", "E2E reassignment")
    press(admin, "Change owner")
    see(admin, SECOND_OWNER_EMAIL)
    shot(admin, "09-admin-business-detail", (1280, 800))
    press(admin, "Archive")
    fill(admin, "Reason", "E2E archive")
    press(admin, "Confirm")
    see(admin, "Archived")
    press(admin, "Restore")
    toast(admin, "Restore: done")
    step("admin creates, edits, stocks, reassigns, archives and restores a business")

    category = f"E2E Category {RUN}"
    go(admin, "/admin?section=categories")
    press(admin, "Add category")
    fill(admin, "Name", category)
    press(admin, "Save category")
    fill(admin, "Search categories, then press Enter", category)
    admin.keyboard.press("Enter")
    settle(admin)
    card(admin, category)
    fill(admin, "Name", category + " renamed")
    choose(admin, "Visibility", "Hidden")
    press(admin, "Save category")
    see(admin, "Hidden")
    press(admin, f"Delete {category} renamed")
    press(admin, "Delete category")
    toast(admin, "Category deleted")
    step("admin creates, edits, hides and deletes a category")

    go(admin, "/admin?section=enquiries")
    press(admin, "Open conversation")
    fill(admin, "Administrator response", "This is the platform team.")
    press(admin, "Send response")
    toast(admin, "Response sent")
    chip(admin, "Closed")
    toast(admin, "Status updated")
    step("admin replies to an enquiry and changes its status")
    return second


def billing(owner, admin):
    go(admin, "/admin?section=billing")
    press(admin, "Edit banking details")
    fill(admin, "Account name", "TEST ONLY")
    fill(admin, "Bank", "Test Bank")
    fill(admin, "Account number", "0000000000")
    fill(admin, "Branch code", "000000")
    press(admin, "Save details")
    toast(admin, "Banking details saved")
    press(admin, "Add plan")
    fill(admin, "Plan name", f"Test plan {RUN}")
    fill(admin, "Price in rand", "1")
    fill(admin, "Lasts how many days", "30")
    press(admin, "Save plan")
    toast(admin, "Plan saved")

    go(owner, "/biz/billing")
    press(owner, f"Choose Test plan {RUN}")
    see(owner, "Reference: LC-")
    with owner.expect_file_chooser() as chooser:
        press(owner, "Upload proof of payment")
    chooser.value.set_files(files=[{"name": "proof.pdf", "mimeType": "application/pdf", "buffer": b"%PDF-1.4 test proof"}])
    see(owner, "Waiting for review")
    see(owner, "No paid plan is active")
    shot(owner, "10-owner-billing-pending", (1280, 800))

    go(admin, "/admin")
    go(admin, "/admin?section=billing")
    press(admin, "Refresh")
    press(admin, "Approve")
    press(admin, "Confirm payment received")
    toast(admin, "Payment approved")
    shot(admin, "11-admin-payments", (1280, 800))
    go(owner, "/biz")
    go(owner, "/biz/billing")
    press(owner, "Refresh")
    see(owner, f"Active: Test plan {RUN}")
    step("EFT: reference, proof upload, review, approval, then the plan is active")

    go(admin, "/admin?section=audit")
    see(admin, "payment.approve")
    shot(admin, "12-admin-audit", (1280, 800))
    step("admin actions are recorded in the audit history")

    go(owner, "/assistant")
    fill(owner, "What do you need?", "geyser repairs")
    press(owner, "Suggest businesses")
    see(owner, BUSINESS)
    step("assistant suggests only directory listings (keyword fallback)")


def main():
    os.makedirs(SHOTS, exist_ok=True)
    errors = []
    with sync_playwright() as p:
        browser = p.chromium.launch()

        def window(width=1280, height=1400, geolocation=None):
            context = browser.new_context(
                viewport={"width": width, "height": height},
                geolocation=geolocation,
                permissions=["geolocation"] if geolocation else [],
            )
            page = context.new_page()
            page.on("pageerror", lambda e: errors.append(str(e)))
            page.goto(WEB)
            page.wait_for_timeout(4000)
            PAGES.append(page)
            return page

        try:
            owner = window(geolocation=AT_BUSINESS)
            admin = window()
            customer = window(390, 844)
            discovery_and_conversation(owner, admin, customer)
            guest_recommendations(window)
            location(window)
            second = administration(owner, admin)
            # The first owner signs back in for billing.
            go(second, "/account")
            press(second, "Sign out")
            settle(second, 1500)
            sign_in(owner, OWNER_EMAIL, PASSWORD)
            billing(owner, admin)
        except Exception:
            for index, page in enumerate(PAGES):
                page.screenshot(path=f"{SHOTS}/failure-{index}.png")
            raise

        assert not errors, f"page errors: {errors}"
        browser.close()
    print("JOURNEY PASSED")


if __name__ == "__main__":
    main()
