# StockPilot

**Retail inventory and point of sale.** StockPilot helps a small shop manage its product catalog, stock levels, customer orders, and walk-in checkout in one place.

---

[Docker Compose learning lab](docs/docker-lab.md) · [CI/CD and Azure staging guide](docs/ci-and-azure.md) · [GitHub Actions workflow](.github/workflows/stockpilot-ci-cd.yml)

## Portfolio demo

StockPilot tracks a retail transaction from checkout to a partial refund. The API
uses the prices captured at checkout to generate an invoice, then issues a separate
credit note for the items actually returned. A catalog price change leaves both
documents intact.

| Sample document | What to look for |
| --- | --- |
| [Customer invoice](docs/samples/invoice.pdf) | Three product lines totaling $71.00 |
| [Partial credit note](docs/samples/credit-note.pdf) | A $12.50 credit linked to the original invoice, leaving $58.50 net |
| [Walk-in receipt](docs/samples/receipt.pdf) | A separate $21.25 sale laid out for an 80 mm printer |

These samples use fictional data from an isolated PostgreSQL database.

### Product photos and categories

In **Admin → Inventory → Categories**, create or rename categories. Deletion is available only when no products, including inactive products, reference the category. Choose **Add product** or **Edit** to assign one category and preview a photo. Save the form to upload, replace or remove the photo. Existing products start uncategorized.

**Customer → Shop** combines search, category, inclusive price bounds and sorting before pagination. Customers see active products only. Shop and recently purchased cards fall back to a package illustration when no photo is available.

StockPilot accepts JPEG, PNG and WebP up to 5 MiB, 20 megapixels and 10,000 pixels per side. SkiaSharp applies orientation, flattens transparency onto white and stores a JPEG up to 960 pixels on the longest side in the inventory schema. Keep original files separately. Product listings carry a version identifier so a replacement gets a new image URL.

### Two-factor authentication

All roles can opt in under **Two-factor login**. Choose **Set up 2FA**, confirm the account password, and scan the QR code with an authenticator app. For manual entry use the time-based setup key. Enter the password again with the current six-digit code. Save the ten single-use recovery codes somewhere private before leaving the screen. Never share the QR image, setup key, passwords or verification codes.

On subsequent sign-ins the password step returns HTTP 202 for enrolled accounts. StockPilot grants workspace access after Identity accepts the app code or a recovery code. **Back to sign in** cancels the pending step. Resetting a password does not turn off 2FA. Changing 2FA settings invalidates older sessions.

Use **Replace recovery codes** with your password and authenticator to invalidate the previous set. If you lose your phone, use a recovery code to sign in and a different unused recovery code with your password to disable 2FA. Set it up again on your replacement phone. Keep spare codes available because there is no administrator bypass. The admin security log records successful setup, replacement, disablement and sign-in outcomes without storing secrets in the log.

### Staff access

Start the API to seed the four Identity roles. Sign in as an administrator and open **Staff** to invite a new work email, resend a pending invitation, change a role, or disable and re-enable an account. Invitations use the existing email outbox. In Development with SMTP disabled, find the setup link in the API console and open it in a private browser window. The recipient sets a password and signs in. Treat setup links as confidential. Resending replaces the previous link.

| Access | Admin | Manager | Warehouse Staff | Customer |
|---|---|---|---|---|
| Staff accounts, security log and shipping rates | Yes | — | — | — |
| Manual unit cost corrections and expense changes | Yes | — | — | — |
| Sales, analytics, coupons, customers, audit and refunds | Yes | Yes | — | — |
| Inventory, suppliers and purchase orders | Yes | Yes | Yes | — |
| Process, ship and deliver orders | Yes | Yes | Yes | — |
| Cancel orders | Yes | Yes | — | — |
| Shop and manage personal orders | — | — | — | Yes |

Warehouse Staff use a stock and fulfillment dashboard. Managers share the business overview with administrators and have read-only profit reports. Purchase receipts continue to update default costs from actual received stock. Product deactivation remains reversible.

**Admin → Security log** lists new sign-ins, failed sign-ins, sign-outs, staff invitations, role changes and account suspensions or reactivations. Filter by date or search by email, role or event. Failed sign-ins show the submitted account as unverified. The log starts after the migration and lives in the auth schema, separate from operational audit history. Management has access to all order documents. Public registration creates customers only. Staff invitations require unused email addresses. The staff API cannot assign Admin or change customer or administrator accounts. Changing staff access invalidates the previous session on its next authenticated request.

### Shipping and delivery

**Admin → Shipping rates** sets USD flat rates. Standard starts free, express starts at $12 and the optional free standard threshold starts blank. Clear the express rate to disable it. The threshold uses the item subtotal after coupons. Customers choose a method in the cart. If rates change, refresh rates before submitting the order.

Checkout verifies the fee server-side. Orders store a snapshot of the method and fee. Stripe test payments and invoices include shipping. Cancellation of a paid order refunds the full amount, while item returns and credit notes use only the returned items’ net value. Merchandise sales and profit reports exclude shipping.

In **Admin → Orders**, change a paid or demo order to **Processing**, enter the courier and tracking number and click **Mark shipped**. Customers see these details in **My orders** and receive a shipment notification. Mark the order **Delivered** after confirming delivery. Tracking is manually updated, with no external courier API.

### Checkout coupons

Admins can create fixed USD or percentage discounts under **Coupons**, set a minimum subtotal, optional local expiration and global usage cap, and deactivate codes. Codes are case insensitive. Use **Refresh** to check usage after new orders.

Customers enter one code in the cart. After cart changes the code stays visible. Checkout requires reapplying or clearing the code. Stripe receives the net amount and StockPilot coupon details in payment metadata. The server checks current prices, availability, coupon rules and the quoted total at checkout. Previewing a discount does not consume it. Usage is recorded atomically with the order, including pending payments. Cancellations and refunds do not restore uses.

Invoices show the savings. Net unit prices drive Stripe test payments, reports and refunds. When cents cannot divide evenly, units of one product appear on two lines one cent apart. A coupon must leave at least one cent per unit and satisfy Stripe test checkout limits when enabled.

### Customer profiles

Customers can open **My profile** to update contact details, manage saved delivery addresses and change their password using their current password. The sign-in email is read-only. Accounts created before the CustomerProfiles migration show “Not recorded” for registration.

Checkout starts with the first saved address until the customer chooses another default. Deleting the default selects the next address alphabetically by label. Checkout edits apply only to the current order. Order history and invoices retain the original delivery details.

### Customer overview

[Preview the customer dashboard](docs/samples/customer-overview.png). Customers can track the latest order, review updates, open invoices and credit notes, and add recent purchases to the cart at current prices. The catalog shows availability. Checkout validates quantities against stock. Active orders include Placed, Processing and Shipped. Pending returns count requests awaiting a decision. Select **Returns & refunds** to see eligible orders and past requests.

### Searching orders and returns

Select **My orders** to filter by status and order date, search by order number, or sort by date or amount. In **Returns & refunds**, **Eligible for return** uses the order date and requires at least one available unit. **My return requests** lists individual requests by submission date. Search by order number or request ID. Changes apply automatically. The date boundaries include both selected days in UTC.

History filters and page numbers are independent for each tab during the signed-in session. Choose 10, 25, 50 or 100 rows per page. The server applies filters before counting and paging. The admin audit history, purchase orders, orders, customer requests and direct returns share the history controls. Direct returns with **With returns only** selected use the latest refund date per sale.

### Stripe test checkout

Use the Development launch profile from the StockPilot directory. Run `zsh scripts/set-stripe-test-key.zsh` once to save the sandbox secret to .NET User Secrets. Restart the API with `dotnet run --project backend/StockPilot.Api` and run `npm run dev` from frontend. The return address is configured by `Frontend:BaseUrl` and defaults to `http://localhost:5173`. This integration redirects to Stripe-hosted Checkout and needs no publishable key. Without a key, new orders use the original demo flow. An unsupported key blocks checkout.

1. Sign in as a customer. Open **Shop → Shopping cart → Pay with Stripe (test)**. Use [Stripe test cards](https://docs.stripe.com/testing) only. No real money moves.
2. A pending order reserves stock. A declined card can be retried in Checkout. Returning without paying leaves **Continue to Stripe** and **Cancel unpaid order** in **My orders**. Unopened reservations expire after 14 minutes and opened Checkout sessions expire 45 minutes after order creation.
3. The API verifies the test session ID, order reference, USD amount, payment intent and payment state before showing the invoice, recognizing revenue or allowing fulfillment. The return link alone cannot mark an order paid. A worker rechecks pending sessions every 30 seconds while the API runs.
4. A paid cancellation or recorded return queues a test refund with the same database commit as the inventory update. **My orders** and admin **Orders** show refund progress. A credit note records the return. Check the individual Stripe refund status for settlement. Investigate **Needs review** in Stripe before any manual intervention. Earlier demo orders and walk-in sales keep manual payments.

For local webhook delivery, install the [Stripe CLI](https://docs.stripe.com/stripe-cli) and run the following command in a separate terminal from StockPilot.

```sh
zsh scripts/stripe-listen.zsh
```

The script uses the test key from .NET User Secrets, saves the listener signing secret if it changes, and forwards only completed and expired Checkout sessions to `http://localhost:5080/api/payments/webhook`. Keep one listener running during development. Press Control-C to stop it. If the API returns HTTP 503 after initial configuration, restart it with the Development profile. The background payment check also runs without a listener. Use a separate endpoint signing secret for deployment.

### Demonstrate the workflow

1. As a customer, place a multi-item order. Open **My orders → Download invoice**.
2. As an administrator, move the order through **Processing** to **Shipped**. Mark it **Delivered** once delivery is confirmed.
3. Request a partial return as the customer. Follow the admin notification to approve,
   inspect and record the refund. Open the customer's order to compare its original
   invoice with the new credit note. Check net revenue in **Analytics → Sales**.
4. Record a separate walk-in sale in **Point of sale**. Choose **Print receipt**,
   then print from the browser PDF viewer. Reopen older receipts under
   **Returns → Direct returns** by expanding the sale.

### Document design and access

- The API renders PDFs on demand with QuestPDF. Original sale IDs identify invoices
  and receipts. Each saved refund has its own credit note ID. No customer PDF files
  are stored in the application directory.
- Customers can retrieve only their own invoices and credit notes. Admins can
  retrieve both, plus walk-in receipts. Cancelled orders have no downloadable invoice.
- The templates use USD and UTC. They do not calculate taxes, verify payment or
  include a registered seller identity. Configure those details before business use.
  This portfolio build uses QuestPDF Community.

## Features

### Catalog & Inventory

- **Product catalog:** Track SKU, description, price, and reorder level with low-stock visibility.
- **Admin product controls:** Create, edit, and activate/deactivate products while preserving discontinued items and historical order snapshots.
- **Validated stock adjustments:** Staff stock updates with server-side validation and full audit history (actor, timestamp, and before/after values).
- **First-run demo catalog:** Automatically seeds sample products when the inventory database is empty.

### Suppliers

Administrators can open **Suppliers** to add and edit contacts, search by name,
email or phone, and filter by status. Deactivation blocks new purchase orders
while retaining supplier history. Select **Inactive** to find and reactivate a supplier.
Changes appear in **Audit history**.

### Purchase orders

Open **Purchase orders → New purchase order** as an administrator. Choose an active
supplier, add products, then enter quantities and unit costs in USD. Creating the
order records an audit event and saves the order as **Ordered**. It does not send
a supplier email or change stock. Search by supplier or order number and expand a
record to see quantities, unit costs and totals.

### Receive stock

Expand a purchase order and choose **Receive stock**. Enter only this delivery's
quantities. Blank or zero means no delivery on that line. **Fill remaining** selects
all outstanding units. Check the total and choose **Confirm receipt** to increase
stock and record the product and order audit entries together. Completed orders
cannot receive more units. If a conflict occurs, refresh and check what was
recorded before entering another delivery.

### Stock alerts and reordering

[Stock alerts preview](docs/samples/stock-alerts.png) with sample data. Open **Admin → Stock alerts** from the sidebar, the notification bell or an Overview stock alert. The orange bell indicator shows active shortages separately from unread return requests. SignalR updates the list after changes, with a 30-second fallback.

- Active products at or below their reorder level stay listed until stock rises above the threshold. Stock already ordered reduces the suggested quantity. Partial deliveries count only the units still outstanding.
- The target is the reorder level plus the last 30 days of net units sold, with a minimum of one unit above the reorder level. Cancelled orders and pending payments are excluded. Days left estimates how long current stock will last at that sales rate. A dash means no recent demand.
- **New purchase order** opens an editable draft. StockPilot suggests the most recently ordered line with a receipt from an active supplier. Without that history, choose a supplier and review the product's default unit cost or enter a price. All three staff roles can submit the order.

### Admin overview

The admin landing page compares net revenue, net profit, net margin, non-cancelled orders and refunds with the preceding equal number of UTC days. Select a chart interval to open its profit report. The order distribution includes cancelled orders and walk-in sales. Stock, inventory value, recent activity and action counts always show current data. Inventory value uses active products and their current default costs. Missing costs leave affected figures blank. SignalR triggers updates after business changes, with a one-minute fallback.

### Profit and loss

Open **Admin → Analytics → Profit & loss** to compare monthly net sales and profit, review margins and export a CSV. The report uses UTC sale dates. It excludes cancelled sales and applies refunds to the original sale period.

- **Unit costs → Future sales** sets a product's default cost. Receiving a delivery updates it to the latest received unit price. Checkout saves that cost on each sale line. This is a latest-cost estimate, not FIFO or weighted average.
- **Unit costs → Sales in period** lets an admin correct individual historical costs without changing future sales. A dash marks a figure that cannot be calculated. Use purchase records to fill missing costs.
- Gross profit equals net sales less the cost of units customers kept. Net profit also deducts the cost of damaged returns and recorded operating expenses. Enter expenses by date and void incorrect entries. Unrecorded expenses and taxes are excluded.

### Purchase analytics

Administrators can open **Analytics → Purchases**. The date range selects purchase
orders by creation date (inclusive UTC dates, last 30 days by default). Received
value uses all receipts to date for those orders, even after the end date.
Outstanding value is the unreceived quantity multiplied by each line's unit cost.
These USD figures describe purchases and deliveries, not payments.

The supplier summary groups orders by supplier ID and displays the most recent
name in the period. Filter the order report by supplier or outstanding deliveries
and choose **Export CSV** to download all matching pages. The summary above the
order report always covers the full selected date range.

### Point of Sale & Orders

- **Customer & walk-in POS:** Cart and checkout flows for both signed-in customers and admin walk-in sales.
- **Server-trusted pricing & atomic saves:** Sales always use prices stored by the server, reducing stock and committing orders in the same database save.
- **Order isolation & cancellation:** Each customer sees only their own orders; admin order cancellation atomically restores stock, records audit entries, and sends a status email.
- **Server-side querying:** Paging, search, and sorting for products, orders, and customer lists.

### Sales returns and refunds

Administrators can open **Returns** to search walk-in sales and shipped or delivered orders
by receipt number, product, SKU or customer email. Use order cancellation for
unshipped purchases. Expand a sale, select the returned quantities, enter a reason,
and confirm the refund amount calculated from the original sale prices.

For direct returns, confirm only items fit for resale. Every directly returned unit goes back into inventory.
StockPilot records the refund for reporting. Stripe test orders also queue a simulated payment refund.
Use **With returns only** to review recorded refunds by sale. Sales analytics
attribute returns to the original sale date and show net revenue, refunds and net units.
Order count includes fully returned sales and excludes cancelled orders.

### Customer return requests

In **My Orders**, customers can request a return on their own shipped or delivered orders,
select quantities and give a reason. Pending and approved requests may be withdrawn.
Open requests reserve quantities against both additional requests and direct refunds.

In **Returns → Customer requests**, administrators can filter by status, approve a
request or reject it with a customer-visible reason. In **Receive & inspect**, enter how many units actually arrived and how many of
those can be resold. Enter zero for missing lines. At least one unit must arrive.
Review the damaged count, refund amount and restock preview before confirming.
Inspection counts are final. Missing units remain eligible for a new request.
**Record refund** refunds received units at the original sale price, including
damaged items, and restocks only the resellable units. Check the order for Stripe test refund progress.
Each transition writes an audit event and queues a customer notification through
the email outbox. Refresh My Orders to see the latest status.

### Customer notifications

The customer bell lists new order, shipping, cancellation, return and refund
updates for the signed-in account. Opening an update marks it read and shows
its order in **My orders**. Notifications start when this feature is installed.
The customer SignalR hub at `/api/customer/notification-hub` tells the relevant
user's sessions to refresh. The inbox also refreshes on focus and every 30 seconds.

### Admin return notifications

New customer requests appear in the top-bar bell and trigger a temporary alert.
Opening a notification marks it read for that administrator and opens the specific
request. The bell lists existing requests too, including previously completed ones.
The Returns badge and Pending Returns card count requests awaiting review, whether
read or unread. Select either count to open the pending queue.

SignalR sends change events through the management hub at
`/api/admin/notification-hub`. Keep WebSocket forwarding enabled on the API proxy.
The browser also refreshes counts every 30 seconds and when the window gains focus.

### Security & Accounts

- **Customer authentication & recovery:** Registration and sign-in using ASP.NET Core Identity cookies, required email confirmation before sign-in, and token-based password reset.
- **Role-based authorization:** Enforces `Admin`, `Manager`, `WarehouseStaff` and `Customer` permissions across API endpoints.
- **Per-IP rate limiting:**
  - Sign-in: **5 requests / minute**
  - Registration & account-email requests: **5 requests / 15 minutes**
  - Confirmation & password-reset token requests: **10 requests / minute**
  - Requests over a limit receive `HTTP 429` with a Problem Details response.
- **Configurable bootstrap admin:** Creates the initial administrator account and roles at startup from secrets/environment variables; no default credentials are included.

### Operations & Delivery

- **Durable email outbox:** Queues order and account-recovery emails in the inventory database for delivery by a background worker (logs email previews and links in Development when SMTP is not configured).
- **Single-container production bundle:** Serves the compiled React and TypeScript frontend directly from ASP.NET Core in the production container.

---

## Technology & Architecture

- **Frontend:** React, TypeScript, Vite
- **Backend:** C#, ASP.NET Core Web API and Identity on .NET 10 LTS
- **Persistence:** EF Core 10 and PostgreSQL (inventory and auth schemas)
- **Tests:** xUnit (service unit tests, a synchronized SQLite stock concurrency test, and HTTP integration tests for authorization, account recovery, rate limits, and paged list behavior)
- **Delivery:** Docker and GitHub Actions to build, test, and publish versioned images to GitHub Container Registry (`GHCR`)

### Solution Structure

The solution separates responsibilities across five projects:

- **`StockPilot.Domain`** — Domain entities, SKU validation, and stock rules.
- **`StockPilot.Application`** — Application commands/queries, workflow rules, and validated server-side paging, filtering, and ordering.
- **`StockPilot.Infrastructure`** — EF Core `DbContext` definitions, migrations, PostgreSQL persistence, and background email worker.
- **`StockPilot.Api`** — HTTP endpoints, cookie authentication, role authorization, rate limiting, health checks, and startup migration/seeding host.
- **`StockPilot.Tests`** — Unit, SQLite concurrency, and HTTP integration tests.

---

## Run Locally

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Node.js 24](https://nodejs.org/) and `npm`

### 1. Configure the Bootstrap Administrator

Before starting the API for the first time, initialize .NET User Secrets and set credentials for the initial admin account (use a private password of at least 8 characters with uppercase, lowercase, and a digit):

```sh
dotnet user-secrets init --project backend/StockPilot.Api
dotnet user-secrets set "BootstrapAdmin:Email" "admin@example.com" --project backend/StockPilot.Api
dotnet user-secrets set "BootstrapAdmin:Password" "ChooseASecret123" --project backend/StockPilot.Api
```

### 2. Configure PostgreSQL

Create an empty database named `StockPilot` for a fresh installation. The development
settings target localhost on port 5432. Override the connection for other machines
or containers with the environment variable below. Use a secret store for passwords.

```sh
export ConnectionStrings__StockPilotDb='Host=localhost;Port=5432;Database=StockPilot;Username=your_role'
dotnet run --project backend/StockPilot.Api
```

The API applies migrations to the `inventory` and `auth` schemas on startup.
Each schema has an independent migration history. The role needs permission to create
schemas and manage their objects. For Docker, supply the same environment variable
with a database hostname reachable from the container. SQLite files are no longer
read on startup. Existing SQLite installations require a separate data transfer
before first launch.

### Testing

`dotnet test` runs isolated tests with temporary SQLite databases. To exercise the
HTTP integration tests against PostgreSQL, use a local test role with CREATEDB.
The test factory creates a unique database per instance and removes it on disposal.

```sh
STOCKPILOT_TEST_POSTGRES='Host=localhost;Database=postgres' dotnet test
```

The standalone concurrency test uses SQLite in both modes.
