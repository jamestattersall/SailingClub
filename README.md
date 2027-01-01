# Sailing club membership (scaffold)

.NET 11 Web API (EF Core 11) (cookie auth via ASP.NET Core Identity) + SQL Server + Vue 3 SPA (no build step) served from `wwwroot`.

## Requirements
.NET 11 SDK. Packages use the floating range `11.0.*-*`: it resolves to the stable 11.0.x release if your NuGet
feed has it, otherwise the newest 11.0 preview. Pin an exact version once you've settled on one.

## First run
The solution (`SailingClub.slnx`) and the `Initial` migration are already in the repo, so just run:
```bash
dotnet run --project SailingClub.Api --launch-profile https
```
To create or apply migrations by hand, install the EF tool once: `dotnet tool install --global dotnet-ef`.
Startup applies migrations, seeds roles, membership types, the current membership year, and (Development only)
an admin `admin@club.test` / `Change-me-123!` plus three demo members. Change the admin password and move
`SeedAdmin` to user-secrets or environment variables before deploying anywhere real.

Edit the `Club` connection string in `appsettings.json` if you are not using LocalDB.

## .NET 11 / EF Core 11 notes
- EF Core 11 throws if the assembly has no migrations. The repo includes `Initial`, so don't delete it without adding another.
- `UseSqlServer` now defaults to SQL Server 2022 compatibility (level 160). On an older server or LocalDB, add
  `s => s.UseCompatibilityLevel(150)` to `UseSqlServer(...)` in `Program.cs`.
- EF Core 11 uses Microsoft.Data.SqlClient 7, which dropped the built-in Azure/Entra auth. For Azure SQL with Entra ID,
  add the `Microsoft.Data.SqlClient.Extensions.Azure` package.
- Synchronous EF I/O now always throws. This code is async throughout, so keep it that way.

## How cookie auth + CSRF work here
- Login sets an HttpOnly, Secure, SameSite=Strict `club.auth` cookie. Unauthenticated calls get 401, not a redirect.
- Every endpoint requires sign-in by default (fallback policy); roles are applied per controller.
- Mutating requests need the `X-XSRF-TOKEN` header, copied from the `XSRF-TOKEN` cookie by `js/api.js`.
  The token is tied to the signed-in identity, so the SPA re-fetches it after login and logout.

## Memberships, families and addresses
- **Individual membership:** one member, invoiced on their own.
- **Family membership:** several members at one address. The **lead member** is invoiced for the whole family (one invoice, one membership row per person).
  In the code and database a family is a `Household` and the lead member is `IsBillingContact`; the screens say Family and Lead member.
- **Addresses** belong to the member, not the family, and are shared rows: several people can point at one address
  (flatmates, a couple on separate individual memberships, a family). On a member's page choose *Same address as someone else*,
  *Enter a new address*, or *Correct this address* (a correction changes it for everyone living there).
- **A family always lives at one address.** Changing a family member's address moves the whole family. To move one person alone, remove them
  from the family first. Adding a member who lives elsewhere asks you to confirm they move to the family's address.
- Addresses nobody lives at any more are deleted automatically.

## Renewals
Renewals screen > pick a season > preview > create invoices. The run is one transaction, so it is all or nothing, and running it twice creates
nothing the second time. New memberships start as Pending and become Active when their invoice is paid in full.

**Choosing each person's type** (`PricingRules.cs`): keep last season's type if it still fits their age; otherwise the best-fitting individual
type (age-banded types such as Junior first, then the dearer one, so a Junior turning 18 becomes Full). Members with no date of birth are never
moved into an age-banded type. Anyone no type fits appears under "Needs attention" and is left out of the run.

**Free renewals** (`Member.IsHonorary`, `Member.IsToddbrook`, set by an Admin on the member's page): an honorary member renews their own
individual membership free (a family membership is charged as usual); a Toddbrook member renews free, and so does their family when they are
its billed lead. The membership line is £0.00 with a note saying why; boat storage is charged as usual, and an invoice with nothing to pay is
created Paid.

Demo data (Development only) adds an "Ainsley family" at one address, and two individual members sharing a flat.

## Public home page
`#/home` is the landing page for anyone not signed in (and for `/` itself). Its menus and text are edited by an Admin on
**Website menus** (`#/website`), not in code:
- **Menus.** Top-level menus go either along the top, to the right of the logo (at most 4 visible), or in a toolbar down the left
  edge of the home page. Any item can have sub-items, up to 4 levels in all (drop-downs at the top, expanding sections on the left).
  Items can be reordered, moved into another menu, or hidden without deleting them; hiding a menu hides everything under it.
- **What an item does.** Show a page of text (opens at `#/page/{id}` in the home page layout), go to a web address (https, mailto,
  tel, or a page of this app such as `#/signup`), open an uploaded document, or nothing (it just opens its sub-items).
- **Page text** uses a small safe formatting syntax (`# heading`, `- list`, `**bold**`, `*italic*`, `[text](url)`), rendered by
  `wwwroot/js/markup.js`. HTML typed into a page is shown as text, never run. One page can be ticked "Show this text on the home
  page"; it shows there even if hidden from the menus (the seeded "Welcome" page works this way).
- **Club office menu.** The club office side panel is a third placement (`MenuPlacement.Office`) on the same screen. Its items go to
  a page of the app (`#/...`) or only open their sub-items; only top-level items show until one is clicked, and the group holding the
  current page stays open. Each item shows only to roles allowed on its route (`meta.roles` in `js/router.js`; the page's API checks
  again), and empty groups are left out. Served to staff by `GET /api/office-menu`. A default grouped menu (Membership, Site layout,
  Events, Boats, Keys, Accounting) is seeded when there is none, and Admins always get Website menus even if it is removed.
- **Documents.** PDF, Office, OpenDocument, text, CSV and images up to 20 MB, stored in the database. Each opens at
  `/api/site/documents/{random id}/{file name}`, which anyone with the link can open, so nothing private belongs there.
  HTML and SVG uploads are refused (they could run script as this site). A document used by a menu item cannot be deleted.

**Home page pictures** (`#/website/pictures`, Admin) sets the carousel behind the home page: JPG, PNG or WebP up to 8 MB, stored in
the database, each with a description for screen readers. They cross-fade every 7 seconds in the order set there, with pause and
picture buttons along the bottom; visitors who ask their device for reduced motion get a still picture. Pictures can be hidden
without deleting them. They are served at `/api/site/pictures/{random id}/{file name}` and cached by browsers for good (a picture
never changes; a new upload gets a new link). On first start the three pictures in `wwwroot/img` are seeded, and they come back
on the next start if every picture is deleted.

**Membership information** (`#/website/join`, Admin) sets the picture and paragraph on the page the Join links open
(`#/signup`). That page also lists the membership types with their annual and join-now prices and the boat storage fees,
and its Apply to join button opens the form that creates a login (`#/signup/apply`, see Sign-up). Seeded on first start with `wwwroot/img/sail-race.jpg` and
a paragraph about sailing and paddling membership.

On first start the menu is seeded with the club's previous menus (links to combssailingclub.co.uk). Staff also see a fixed
"Club office" link at the top. The sign-in and join pages share the same header. Everyone lands on the home page
after signing in, and "Club website" in the side menu returns to the home page.

## Front end (Vue 3, no build step)
The SPA is plain ES modules in `wwwroot`, so F5 in Visual Studio is all you need: no Node, npm or bundler.
- `index.html` has an import map that loads **Vue 3.5.13** and **Vue Router 4.5.0** from pinned copies in `js/`, the layout (public site header,
  staff/member side menu, "acting for" banner) and every screen's markup as `<template id="...-tpl">`.
- `js/router.js` is Vue Router with hash URLs (`#/members`, `#/me/invoices`, `#/as/12/me`): routes, role guards (`meta.roles`) and the act-as logic.
- `js/views/*.js` are the screens. Each is `defineView('#template-id', () => ({ state..., methods... }))` from `js/defineView.js`, which makes a Vue
  component, binds the methods, and calls `load()` when the screen opens. Route parameters arrive as props (`['id']`).
- `js/main.js` boots the app and registers helpers every template can use: `store`, `money`, `fmtDate`, `fmtDay`, `can`.
- To add a screen: add a `<template id>`, a view file, and a route in `router.js`; add a menu link in `index.html`.

Templates are compiled in the browser, which needs the full Vue build (the `esm-browser` file, as used here).
The import map points at Vue's **development** build, which prints helpful warnings in the console. For production, save
`https://unpkg.com/vue@3.5.13/dist/vue.esm-browser.prod.js` into `wwwroot/js/` and point the `vue` entry at `/js/vue.esm-browser.prod.js`.
Keep Vue and Vue Router as files on this site: the Content-Security-Policy refuses scripts from anywhere else, CDNs included.
(The third import-map entry, `@vue/devtools-api`, points at a local stub, `js/devtools-stub.js`, which Vue Router's browser build needs.)

**Security headers** (`SecurityHeaders.cs`): every response says `nosniff`, may not be framed (`X-Frame-Options: DENY`) and sends a
`Referrer-Policy` and `Permissions-Policy`. The page also gets a Content-Security-Policy: scripts, styles, pictures and API calls from this site
only, no framing, no plugins. It allows `'unsafe-eval'`, because Vue compiles the templates in the browser, and the inline import map by its
SHA-256 hash, which the app works out from `index.html` when it starts (edit the import map freely, then restart). Any other inline script is
refused, so new scripts go in their own files under `js/`; `js/startup-check.js` is the "app did not start" message.

## Discounts
Treasurer/Admin define **discount categories** (Discounts screen): a fixed amount or a percentage, e.g. "One work party" or "Two work parties".
Pick one per invoice, either in the renewals preview (a Discount column per row; the To pay column updates) or on an existing open invoice.
The discount is a negative invoice line, one per invoice, never bigger than what is still owed. A fully discounted renewal invoice is created
Paid, so those memberships go Active straight away. Attendance is not tracked: the treasurer chooses the category. (Counting work-party
attendance automatically would be a separate feature.)

## Void invoices
Invoices > select > Void, with a reason. Only unpaid invoices can be voided. Pending memberships and storage allocations on it are removed,
and keys ordered on it are cancelled.

## Membership years
A membership year (season) runs 1 January to 31 December (the constitution), e.g. "2027". The Renewals screen only lets you create seasons that end on
31 December. Renewal invoices are due by 31 January, and last year's Active members still count as current until then (the grace month,
`MembershipYear.CurrentFrom`). Fresh databases are seeded with the year we are in; an existing database needs the current year added there (Renewals >
New season), otherwise online sign-up reports that it is closed.

**Membership types** (`#/membership-types`, Admin/Treasurer) sets each type's name, annual fee, optional lowest and highest age (counted on
1 January of the membership year, as the constitution says; a type may also let older students in full-time education have it,
per `Member.InFullTimeEducation`) and whether it covers a family at one address. A changed fee applies to invoices raised from
then on. Types are never deleted, because memberships use them: untick **Available** to take one off the join form and out of the
renewal run. Whether a type covers a family can't change once a membership uses it; add a new type instead. An optional
explanation of who each type is for replaces the made-up wording on the membership information page and is the tooltip on
the join form's list of types.

## Boats, insurance and storage fees
Each boat has a **boat type** (Sailing dinghy, Paddleboard, Kayak, Canoe, Scull; edit on the Boat types screen, Admin/Treasurer) and its own
insurance: insurer, policy number and expiry date. Each type has an **annual storage fee**. Every boat kept at the club is charged its type's
fee once per season on an invoice line: at renewal (one invoice per family/individual), when the boat park manager allocates it a space, or
when staff add a boat on the Boats screen (added to the owner's open invoice for the current season, or a new one; the family lead pays for a
family). A record per boat and season stops double billing, and
voiding an invoice clears its charges. Seeded fees are placeholders, so set the real ones. Boats that existed before types were introduced
show "Set type"; they are billed as soon as staff give them a type.
Storage **spaces** now only record where a boat is kept and carry no fee. Allocate them on the Storage screen (by space) or the Boats
screen (by boat): a boat's **Space** button opens, below its row, its space for the season chosen above the list (the current season to
start with). From there you can allocate a free space, move the boat to another, or release it (`PUT /api/storage/boats/{id}/space`).
A boat waiting for a space is sent to Boat park requests instead, so its owner is charged and told.

### The boat park
Space is limited, so members and people joining **ask** for a space. A boat has a status: **Stored** (kept at the club, charged each season),
**Requested** (waiting for the boat park manager, not charged), **Declined** (no space) or **Removed** (taken away by the owner).
- **Asking:** members use **My boats** (`#/me/boats`, also linked from the home page welcome); people joining ask on their membership
  application. Each request emails the boat park manager (`Email:BoatParkAddress`, default boatpark@combssailingclub.co.uk).
- **Deciding:** **Boat park requests** (`#/boat-requests`, Admin and Secretary; the boat park manager has an Admin login) lists the requests with
  the free spaces for the season covering tomorrow. **Allocate** makes the boat Stored, records the space and charges the storage fee (on the
  member's open invoice, or a new one; for someone joining it issues their joining invoice). **No space** declines it with an optional note.
  The owner is emailed either way. A requested boat cannot be allocated on the Storage screen, so the fee and the email are never missed.
- **Removing:** on My boats a member removes a boat they take away. Its spaces from this season on are released and the boat park manager is
  emailed. There is no refund for the rest of the year, and Removed boats are not charged at the next renewal (renewals charge Stored boats only).
  A request still waiting can be withdrawn, and a declined one cleared. Members also edit a boat's details and insurance there.
- **Boat park map:** `#/me/boat-park` (every signed-in member, and staff from the office menu; `#/boat-park` shows it on its own in the
  club website layout, for a link on the website menus) draws the park with the boat allocated to each
  space for a season, a search box that picks out a boat, sail number or owner, and the member's own boats highlighted. Staff also see
  expired insurance. The layout is `wwwroot/data/boat-park-map.json`, traced from the club's plan (Oct 2025 V1): one line per space
  with its code (`B7`), area and position, plus the buildings, tracks and shore. Racks 1, 2 and 3 (`R1`, `R2`, `R3`, marked
  `"rack": true`) are one space each that holds a list of boats, any number of them; every other space holds one boat a season.
  To change the park, edit that file; the Storage screen then offers **Match spaces to the map**, which adds the missing spaces,
  sets their areas and whether they are racks, and deletes spaces that are not on the map (with their allocations, after asking).

## Sign-up
`#/signup` (linked from the sign-in page) is public. Joining online has three steps:
1. **Create a login** (`#/signup/apply`): name, email and password. Nothing else is created yet (see Email verification).
2. **Choose** (`#/join`, after confirming the email): "Request a space to store my paddlecraft or sailing dinghy at the club before joining"
   or "Join the club now, and maybe request a space for my paddlecraft or dinghy later".
3. **Membership application** (`#/join/apply`): contact details, address and membership type. Joining now creates the member, a Pending
   membership and the invoice at once. Asking for a space adds a second step, the boat park request (boat details and insurance); the member and
   their Requested boats are created with the membership **waiting for a boat space** and no invoice, and the boat park manager is emailed.
   Once none of their boats is still waiting, allocating a space issues the joining invoice (membership plus storage). If the boat park has no
   space for any of them, the applicant's home page offers **Join without a boat space** (the membership invoice is issued then) or **Cancel my
   application** (removes the member record and requests; the login stays so they can apply again).

A login with no application yet goes to `#/join` (its home page welcome says "Continue joining"). A family membership also creates the family
with the new member as lead. People waiting for a boat space are left out of the renewal run.
For the year of joining the membership line is **annual fee / 365 x days remaining until the season ends on 31 December** (rounded to the
penny, never more than the annual fee); the line text shows the working. Boat storage fees are not pro-rated. Discounts are not offered at
sign-up; the treasurer can apply one on the invoice afterwards. The membership becomes Active when the invoice is paid in full.
### Email verification
Creating a login does not create anything yet: the name and email are parked in `PendingSignups` (password stored only as a hash, link token
stored only as a SHA-256 hash) and a confirmation link (`#/verify?token=...`) is emailed. Opening it, within 48 hours, creates the login (email
confirmed, Member role, with the name kept on it) and signs the person in, ready for the membership application. The pro-rata fee is worked out
on the day the invoice is issued. The sign-up page has a
"send again" button; unconfirmed sign-ups are deleted after 7 days. Sign-up, resend and verify are rate limited per IP.
### Members added by staff
Every member has a login, so **Add member** (Members list, `#/members/new`, Admin and Secretary) is the membership application, filled in by
staff with the member's email and without a password (`POST /api/signup/office`). The new member is emailed a link; opening it they choose
their password, and that creates their login, membership and invoice in one go. Add their boats afterwards on the Boats screen. Staff never know the password. The form follows the same
rules (an open membership year, membership types and ages, an email address not already registered).
### Forgot your password?
The sign-in page links to `#/forgot-password`, which asks for an email address (`POST /api/auth/forgot-password`, rate limited by the
"signup" policy). If the address has a login, it is emailed a `#/set-password` link carrying an Identity password-reset token: it works
once, for 3 days (the same links as for family logins, `LoginInvites`). The answer is the same whether or not the address has a login, so
the page cannot be used to find out who is a member. The old password keeps working until a new one is saved; saving it also lifts a
lockout from wrong guesses and signs the person in.

Configure the `Email` section of appsettings (keep the password in user-secrets: `dotnet user-secrets set "Email:Password" "..." --project SailingClub.Api`):
`Host`, `Port` (587), `EnableSsl` (TLS from the start on port 465, STARTTLS on other ports; sent with MailKit), `User`, `Password`, `FromAddress`, `FromName`,
`ReplyTo` (where members' replies go, e.g. when sending from a DoNotReply address; empty sends replies to the sender),
`BaseUrl` (public site address, e.g. `https://www.example.org`; required outside Development so links cannot be forged via the Host header),
`BoatParkAddress` (where boat park requests and removals are emailed),
`TestRecipient` (for testing: when set, every email the app sends goes to this address instead, with `[TEST for <real address>]` in
the subject and the real recipient named at the top; a warning is logged at startup while it is set. Leave it empty in live use).
In Development with no `Host`, the email is written to the console log so you can copy the link.
Email to a reserved test address (`example.com`, `.org`, `.net`, or a `.test`, `.example`, `.invalid` or `.localhost` domain) is never
sent, only logged: the demo members use `example.com`, and those messages could only bounce. With `TestRecipient` set they still go to it.

## Home page: coming events
The public home page has a "Coming events" side panel (next 8 events within 120 days; `GET /api/upcoming-events`, anonymous). Visitors can hide or show it with the button above the page text; the choice is remembered in their browser. Visitors see
date, time and title. When an active member is signed in, an event with unfilled duty places is annotated "n duties need people"; the
annotation links to **My duties**, where they can sign up. An event they are already on shows "You are on duty".

## Events calendar and duties
Admin/Secretary run the club calendar at **Events calendar** (`#/duties`): a month grid with the events on each day; click a day's **+** or
**Schedule an event** to add one, and click an event to open it.
- **Event types** (`#/event-types`) are kinds of event (Club race day, Work party, Social event, Training are seeded). Each lists the duties it
  needs by default (role, people needed, notes).
- **Scheduling** an event picks a type, a date, optional start time and notes, and optionally repeats it weekly until a date. The type's default
  duties are *copied* onto the event.
- On the event, duties can be added, removed or have their people-needed changed, and members assigned (Completed / No show). This affects that
  event only. Editing an event type's defaults affects events scheduled afterwards, never existing ones.
- Deleting an event removes its duties and assignments. An event type with events cannot be deleted; mark it inactive instead.
- **Qualifications** (`#/qualifications`, Admin): the list members can hold (RYA Powerboat Level 2, First Aid, Can run races as OOD,
  Sailing / Paddle Sports / SUP Instructor are seeded). Members tick theirs on Account. A duty (on an event type or an event) may need one;
  then only members who hold it can be assigned, sign up or take it over. One that is held or needed can be retired but not deleted.
- **Groups** (`#/groups`, Admin and Secretary): club groups such as the Sailing Committee. Add members with an optional position
  (Chair, Secretary…), remove them, and copy the group's email addresses. Members see their groups on Account. Deleting a group or a
  member removes their places in groups.
Members see their events' duties under My duties, and can sign up to open duties. **Request swap** offers one of their duties to other members as a
swap; it stays theirs meanwhile. Members who accept (they need a coming duty to give in exchange) are listed under the duty, and the member who
asked picks one of their duties: the two then change hands together.
The member who asked is emailed when someone accepts, and both are emailed when the duties are swapped (`DutySwapMail`). Members cannot drop out themselves; Admin/Secretary can take them off the event. Capacity checks on sign-up are best effort, so two people signing up at the same moment could over-fill a duty.
In Development a set of demo race days is seeded.

## A member's page (office view)
There is one page per member. In the Members list (or Families list) clicking a member opens `#/as/{id}/me`: the member's own pages, used on
their behalf by an **Admin or Secretary**. A yellow banner shows who is being acted for and links to the pages: Member details, Boats, Family,
Invoices (Admin only), Duties.
- **Member details** starts with the office record (name, email, phone, date of birth, status, emergency and medical details, address, and
  for Admins the member's login: create it or reset the password), then the member's memberships.
- **Boats** is the member's My boats page (ask for a space, edit, remove).
  New members are added by signing them up (see "Members added by staff"). The old `#/members/{id}` address redirects here.
- **Family, Duties** are the same screens members use (add family members, sign up for duties).
- **Invoices** is read-only and Admin only; payments, discounts and voiding stay on the Invoices screen for the Admin and Treasurer.
How it works: those pages call `/api/me/*` with an `X-Act-As-Member` header, which the server honours only for the Admin and Secretary roles
(`ActingMember.cs`), and the invoice endpoints refuse a Secretary acting. For everyone else the header is ignored. Password change is hidden while
acting (use Reset password). Members look after their own boats on My boats too (type is set once because it sets the storage fee; later changes
go through the club).

## Family members adding family
The lead member of a family sees **My family** in the portal: the family's people and their membership status for the current season, and an
**Add a family member** form (name, date of birth, phone, optional email, emergency and medical details). New people live at the lead's address and
join the family membership the lead holds this season, on the same invoice, with no extra charge because the family fee is flat. Their membership
is Pending until that invoice is paid, then Active. If the lead has no membership this season yet, the person is simply added and picked up at
renewal. Other family members can see the list but not add anyone; removing or editing family members stays with the secretary.
Someone added **with an email address** gets their own login (Member role) and is emailed a link (`#/set-password?...`) to choose a password;
it works once and for 3 days (an Identity password-reset token), and saving signs them in. Children and others without email are covered by the
family membership without a login. If the email cannot be sent, the person is still added; an Admin can then use Reset password on their page.

## Member portal
Members with a login see My details (edit phone, emergency contact and medical notes; change password), My invoices (with Pay by bank when GoCardless is set up) and My duties. While an invoice they can see is unpaid, the home page welcome and the Memberships panel on Account show what is owed and a **Pay now** button that opens My invoices.
Admin creates a login on the member's page: a one-time temporary password is shown, and the same button resets it.
Demo data (Development only) includes the login `callum@example.org` / `Change-me-123!`.

**Before real use:** change or remove the seeded admin and demo logins.

## Online payments (GoCardless)
On My invoices, a member can pay the balance with **Pay by bank**: GoCardless Instant Bank Pay, approved in their banking app on
GoCardless's own pages (the app never sees bank details). Coming back from GoCardless marks nothing paid. The invoice is paid,
and its memberships made Active, only when GoCardless's webhook reports the payment `confirmed`. A failed payment just clears;
a payment reversed after it was collected is removed again and the invoice goes back to owing (memberships back to Pending),
with a warning in the log.

While a payment is in progress the treasurer cannot record payments, change discounts or void that invoice. An attempt the member
abandons stops blocking after 15 minutes; the member can then start again, which cancels the old attempt with GoCardless.

Set-up (sandbox first):
1. Create a GoCardless sandbox account, make an access token (read-write), and check Instant Bank Pay is enabled on the account.
2. Add a webhook endpoint pointing at `https://<your site>/api/webhooks/gocardless` and note its secret. For local testing the URL must be
   public: use a tunnel (Visual Studio Dev Tunnels or ngrok) to https://localhost:7083.
3. Store both as secrets:
   `dotnet user-secrets set "GoCardless:AccessToken" "..." --project SailingClub.Api`
   `dotnet user-secrets set "GoCardless:WebhookSecret" "..." --project SailingClub.Api`
4. `Email:BaseUrl` must be set outside Development: GoCardless sends members back to it.
5. For real money, set `GoCardless:Environment` to `Live` and use a live token and webhook.

The button only appears when both secrets are set. Webhook events are recorded in `ProcessedWebhookEvents`, so a repeated event is ignored.

## Wind at Combs (home page)
The home page shows the wind now, as a small compass at the top of the Coming events panel: where it is coming from, the speed
and gusts in knots, and when the reading was taken. It comes from the club's Ecowitt weather station through Ecowitt's public API
(`EcowittWind`, `GET /api/weather/wind`, anonymous). The server asks Ecowitt at most once every two minutes and keeps the last good
reading through a short outage; visitors never contact Ecowitt themselves (the Content-Security-Policy would not let them).

It is off until the station's keys are set. On ecowitt.net, signed in as the club's account, open User profile > Private center to make
an Application Key and an API Key; the station's MAC address is on its device page. Then:
`dotnet user-secrets set "Ecowitt:ApplicationKey" "..." --project SailingClub.Api`
`dotnet user-secrets set "Ecowitt:ApiKey" "..." --project SailingClub.Api`
`dotnet user-secrets set "Ecowitt:Mac" "..." --project SailingClub.Api`
The "Weather at Combs" menu item is separate: it links to the station's public share page on ecowitt.net.

## 7-day forecast
`#/forecast` (public) shows the next seven days at Combs Reservoir: wind strength, gusts, direction, temperature, visibility, sunset
and dusk. Each day sums up its daylight hours. Today and tomorrow have an Hour by hour panel with every hour still to come; a
later day opens to its daylight hours. Dusk is when civil twilight ends (the sun 6 degrees below the horizon), worked out with the SunCalcSharp package. It comes live from Open-Meteo (`OpenMeteoForecast`,
`GET /api/weather/forecast`, anonymous), which needs no key and is free for non-commercial use as long as the page credits them.
The server keeps a forecast for five minutes, and through an outage shows the last one for up to three hours.
Its "7-day forecast" item in the left toolbar is added when the app starts if no public menu links to the page. To remove it, hide it on
Website menus; a deleted one comes back on the next start.

## Club keys
A key is lent on a deposit (£40 to start with; an Admin changes it at the top of the **Keys** page, and each key keeps the deposit it
was charged). It can be ordered:
- **when joining**: "Order a club key" on the join form (online, or staff Add a member). The deposit goes on the joining invoice. With a
  boat request, the key waits with the application and its deposit is invoiced with the membership.
- **by an active member at any time**: Account page > Club keys > Order a key (or staff acting for them). The deposit is a new invoice,
  billed to the family's lead member. Only members with a paid membership for this season can order this way.

The **Keys** page (Admin and Treasurer) lists the keys still needing something; click one for its next step, opened just below it:
hand it over (only once its invoice is Paid; optionally with the key's number), record its return, then refund the deposit. **Refund
through GoCardless** appears when the deposit's invoice was paid with GoCardless: it refunds the deposit from that payment. Otherwise
the treasurer pays it back another way and records the method, date and reference. An order not yet handed over can be cancelled:
unpaid, its deposit comes off the invoice (voiding it if that was all it billed); paid, the key is marked returned so the deposit can be
refunded. Voiding an invoice cancels any keys ordered on it. Refunds are recorded on the key and never change the invoice.
Discounts never reduce a key deposit.

GoCardless refunds are switched off for new accounts: turn them on in the GoCardless dashboard first. The club's GoCardless balance must
cover the refund. A refund GoCardless later reports as failed (webhook `refunds` failed, cancelled, bounced or funds_returned) puts the
key back to Returned with a note, so it can be refunded again or by hand.

## Not yet built
Audit interceptor, automatic discounts from attendance, Direct Debit mandates for renewals, tests.
Services are inline in controllers for now; extract to an Application project when it grows.
