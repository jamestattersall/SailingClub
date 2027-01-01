# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# Combs Sailing Club membership app

Membership system for a sailing club: members, families, invoices and renewals, boats and storage, events calendar with duties, member
portal, public home page and online sign-up with email verification. See `README.md` for the feature descriptions.

## Stack and layout
- .NET 11 Web API, EF Core 11, SQL Server (LocalDB in development), ASP.NET Core Identity with cookie auth.
- `SailingClub.Domain` – entities, enums, pure rules (`PricingRules`, `DiscountRules`). No dependencies on the other projects.
- `SailingClub.Infrastructure` – `ClubDbContext`, `Seeder`, EF migrations.
- `SailingClub.Api` – controllers, DTOs (`Dtos.cs`), services (`RenewalService`, `BoatCharges`, `BoatPark`, `Mailer`), static helpers
  (`InvoiceRules`, `AddressQueries`, `ActingMember`, `Joining`), and the front end in `wwwroot`. Most business logic still lives inline in controllers.
- Front end: Vue 3 with **no build step**. `wwwroot/index.html` holds the layout and every view template (`<template id="...-tpl">`);
  `wwwroot/js/views/*.js` hold the view logic; `js/router.js` holds routes. Vue and vue-router are pinned copies in `wwwroot/js`, loaded through an import map.
  There is no npm, bundler or TypeScript. Do not add one without asking.

## Commands
- Build: `dotnet build` in the repo root (uses `SailingClub.slnx`). `dotnet build SailingClub.Api` also works (it builds the other two projects as references).
- Run: `dotnet run --project SailingClub.Api` (https://localhost:7083), or F5 in Visual Studio.
  **Starting the app applies pending migrations** (`Seeder.RunAsync` calls `MigrateAsync`) and seeds data, so running it after a model
  change counts as a database update: ask first.
- New migration: `dotnet ef migrations add <Name> -p SailingClub.Infrastructure -s SailingClub.Api`
- Apply: `dotnet ef database update -p SailingClub.Infrastructure -s SailingClub.Api`
- **Always run `dotnet build` after changing C# and fix errors before saying the work is done.** There are no automated tests yet.
- The owner creates and applies migrations. Write the model and DbContext changes, then tell them the migration name to use and any data
  that must be cleared first. Do not run `database update` or `database drop` unless asked.
- Front-end JS has no build, so check syntax with `node --check` on a copy named `.mjs`.
- Migrations live in `SailingClub.Infrastructure/Migrations` (the latest is `AddJuniorStudents`); check there before adding one.
- EF Core 11 throws on synchronous I/O: keep all EF calls async.

## Domain rules to keep
- A family is a `Household`; its lead is the `Member` with `IsBillingContact`. One invoice per family, billed to the lead.
- Deleting a member (`MembersController.Delete`, Admin) is only for mistakes; leavers are set to Resigned. The database cascades from Member to
  invoices and payments, so `WhyNotDeleteAsync` must refuse anyone with payments, non-void invoices (except £0.00 ones covering nobody else), Stored or Requested boats, or live keys (Removed and Declined boats go with the member). Anything new that
  belongs to a member needs a decision there. A login with a staff role is kept; any other is deleted with the member.
- Addresses belong to members and are shared rows. A family always lives at one address, so moving one family member moves them all.
  Call `AddressQueries.PruneAsync` after anything that can leave an address with nobody living there.
- Membership seasons run 1 Jan – 31 Dec, as the constitution says (creating a season requires `EndsOn` = 31 Dec; `MembershipYear`). Renewal
  invoices are due 31 Jan (`MembershipYear.PayBy`), and "is a current member" checks use `Season.EndsOn >= MembershipYear.CurrentFrom(today)`
  so last year's membership counts through January (the grace month). A membership is Pending until its invoice is Paid.
  After changing an invoice's lines or payments, call `InvoiceRules.Refresh` (sets the status) and then `InvoiceRules.ActivateIfPaidAsync`.
- Only unpaid invoices can be voided. Voiding removes their Pending memberships and storage charges, and cancels keys ordered on it.
- Joining part-way through a season is pro-rata: `PricingRules.JoiningCharge` = annual × days remaining ÷ 365, 2 dp, capped at the annual fee.
  The sign-up season is the one covering tomorrow (`BoatCharges.SeasonOnAsync`).
- Each boat has a boat type with an annual storage fee, charged once per boat per season (`BoatStorageCharge`). Insurance details are per boat.
  Storage allocation is only location.
- Membership type age limits: always check with `MembershipType.AgeFits` / `HasAgeLimit`, never MinAge/MaxAge directly.
  `FromStatePensionAge` (retired types) replaces MinAge with UK State Pension age from the date of birth (`StatePensionAge`, the
  legal timetable; update it if Parliament changes it). MinAge/MaxAge count on 1 January of the year the season starts (`MembershipType.AgeDay`, the constitution's rule); State Pension age on
  the joining day, or the season start for renewals. `AllowsStudents` (Junior) lifts MaxAge for a member with `InFullTimeEducation`.
- Boat park: `Boat.Status` is Stored, Requested, Declined or Removed. Only Stored boats are charged (`BoatCharges.ChargeAsync` and the renewal
  run both check). Members and applicants *request* a space; Admin/Secretary allocate or decline on Boat park requests, through `BoatPark`
  (it charges, issues an applicant's invoice, and emails). Removing a Stored boat releases its spaces with no refund. Don't allocate a Requested
  boat any other way.
- Boat park map: the layout and the full list of space codes live in `wwwroot/data/boat-park-map.json` (`BoatParkMap` reads it; the
  `#/me/boat-park` page draws it). Space codes in the database should match it; Storage "Match spaces to the map" brings them in line.
  Racks 1–3 (`R1`, `R2`, `R3`, `StorageSpace.IsRack`) hold any number of boats a season; every other space holds one. The one-boat
  rule is checked in code wherever a space is allocated, not by a unique index.
- Articles (`Article`, `ArticleSection`, `ArticlesController`, `#/website/articles`, Admin): documents written in the app, not uploaded
  files. Optional title, layout Expanded or Collapsed (FAQ: `<details>` per section), sections with sub-title, text (site formatting, via
  `renderText`) and an optional picture uploaded to a saved section. A menu item of kind Article shows one at `#/article/{menuItemId}`
  (`/api/site/articles/{menuItemId}`), so the menu item's Hidden and Members only rules apply; its pictures follow the same rules.
  An article on a menu cannot be deleted.
- Free renewals: `Member.IsHonorary` (own individual membership only, never a family's) and `Member.IsToddbrook` (own membership, or
  the family's when they are its billed lead). The renewal run makes the membership line £0.00; boat storage is still charged. Only an Admin
  may change either flag (`MembersController.Update`). Joining fees are unaffected (the flags are set after someone joins).
- Qualifications (`Qualification`, `MemberQualification`, `QualificationsController`, `#/qualifications`): Admin keeps the list; members tick
  theirs on Account (`/api/me/qualifications`). `EventTypeDuty` and `DutySlot` have an optional `QualificationId`, copied when scheduling.
  Only holders can be put on such a duty: checked (`QualificationRules.MissingAsync`) on staff assign, member sign-up and swaps. Changing
  a duty's requirement always saves; people already on it who lack it stay on, flagged (`DutyAssignmentDto.Qualified`). Retired qualifications can be kept but not newly chosen; held or needed ones are not deleted.
- Duty swaps (`DutySwapOffer`, `/api/me/duties/{slot}/swap...`): a member requests a swap (status `Offered`, shown as "Swap requested"; the duty
  stays theirs), others accept (an offer row; nothing moves), and the requester chooses one of an accepting member's duties: both move in one
  save. `MeController.SwappableDuties` is the one rule for what can be exchanged. Offers are cleared when a duty stops being `Offered`; those a
  member made are removed in code when the member is deleted. Members cannot drop out; staff remove them on the event.
  `DutySwapMail` emails the requester when someone accepts, and both members when the duties are swapped.
- Groups (`ClubGroup`, `GroupMember` with an optional `Position`, `GroupsController`, `#/groups`, Admin and Secretary): who is in club
  groups such as the Sailing Committee. Members see theirs read-only on Account (`/api/me/groups`). Deleting a group or a member cascades.
- Discounts are manual categories (fixed or percent), applied to the invoice total, or in the renewals preview. A discount is one negative
  invoice line per invoice, never more than what is still owed. A renewal invoice that is fully discounted is created Paid.
  Discounts never reduce key deposits (`ClubKeys.DepositsOnAsync`) or donations (`Donations.OnInvoiceAsync`).
- Donations (`Donation`, `Donations`, `MyDonationsController`): made on the online join form (on the joining invoice, via
  `Joining.IssueAsync`) or from Account (`/api/me/donations`, its own invoice). Always billed to the donor, never the family lead.
  With Gift Aid, the donor's name and address are copied onto the donation when declared. Paid/unpaid comes from the invoice.
  Not offered on staff "Add a member", because the Gift Aid declaration must be the donor's own.
  The office Donations page (`DonationsController`, Admin/Treasurer) lists them by date (paid date, else date made; default the
  current tax year) and exports a CSV whose first nine columns follow HMRC's Gift Aid schedule.
- Club keys (`KeyRequest`, `ClubKeys`, `KeysController`): ordered on the join form (deposit on the joining invoice, via `Joining.IssueAsync`)
  or by an Active member (`/api/me/keys`, its own invoice to the payer). Status Ordered → HandedOver (only once the invoice is Paid) →
  Returned → Refunded, or Cancelled. Each key stores the deposit it was charged (`ClubSettings.KeyDeposit` is for new orders). Refunds go
  through GoCardless when its invoice was paid that way, otherwise are recorded by hand; they are kept on the key and never change invoices.
- The renewal run is one transaction and idempotent: running it twice creates nothing the second time.
- Roles: Admin, Treasurer, Secretary, Member. Admin and Secretary may act as a member through the `X-Act-As-Member` header (`ActingMember`);
  invoices viewed that way are Admin only. `js/api.js` adds the header only to `/me` and `/me/*` calls (while `store.actAs` is set), so
  a portal feature that should work while acting for a member must live under `/api/me`.
  An Admin sets a member's staff roles on their page (`MembersController.SetRoles`), never removing their own Admin role. Logins are
  re-checked every minute (`SecurityStampValidatorOptions`), so anything that changes the user's own security stamp must call `RefreshSignInAsync`.
- Events: an `EventType` has default duties (`EventTypeDuty`). Scheduling a `ClubEvent` *copies* them to `DutySlot`s. Editing an event's duties
  never changes the type, and editing the type never changes existing events.
- Joining online: create a login (parked in `PendingSignup`, emailed link plus a 6-digit code typed on the page, 15 min, 5 tries; verifying creates only the login, name kept as claims), then the
  membership application (`JoinController`, `#/join`). Without boats the invoice is issued at once (`Joining.IssueAsync`). With boats the
  membership is `AwaitingBoatSpace` with no invoice until the boat park decides; if every request is declined the applicant joins without a
  space or cancels. Staff "Add a member" (`/api/signup/office`) is one step: the link creates login, member, membership and invoice.
  A pending sign-up with a password hash is an online login; without one it is a staff sign-up. Passwords and tokens are stored hashed only.
- "Forgot your password?" emails a link (Identity reset token, `LoginInvites`) and a 6-digit code (`ResetCodes`: hashed in AspNetUserTokens,
  15 min, 5 tries; `POST api/auth/reset-code` swaps it for the link's token, then `set-password` as usual).
- `/auth/me` returns `hasMember`; a Member login without one is sent to `#/join` (`stillJoining` in `store.js`).
- Staff logins (Admin, Secretary, Treasurer) with no member record get "Become a member" in the office menu (`canBecomeMember`): `#/join` offers
  to link the one member record with the login's email (`GET api/join/existing`, `POST api/join/link`), else the normal application.
  Linking or joining adds the Member role and refreshes the sign-in. Staff who are members see their home page welcome with a Club office button.

## Security conventions
- Secure by default: the fallback authorization policy needs a signed-in user. Anonymous endpoints must say `[AllowAnonymous]` deliberately.
- Cookie is HttpOnly, Secure, SameSite=Strict, and answers 401/403 rather than redirecting.
- All unsafe requests (POST/PUT/DELETE) are checked by `AntiforgeryFilter`: the SPA sends the `XSRF-TOKEN` cookie back in `X-XSRF-TOKEN`.
  Call `ensureCsrf()` after login, logout and sign-up verification.
- Public endpoints that create things (sign-up, verify, resend, login) are rate limited by the "signup" and "login" policies.
- Seeded admin and demo logins are for Development only. Secrets (SMTP password, GoCardless, Ecowitt keys) go in user-secrets, never in the repo.
- Outside services are called from the server, never the browser (the CSP allows this site only): e.g. the home page wind,
  `EcowittWind` (Ecowitt's public v3 API, cached two minutes) behind the anonymous `GET /api/weather/wind`, and the 7-day forecast (`#/forecast`),
  `OpenMeteoForecast` (Open-Meteo, no key, cached five minutes, must be credited on the page) behind `GET /api/weather/forecast`.
- `SecurityHeaders.cs` adds nosniff, no framing and a Content-Security-Policy on the page: scripts, styles, pictures and
  data from this site only. No inline scripts (the import map is allowed by a hash worked out at start-up) and no CDNs;
  `'unsafe-eval'` is there only because Vue compiles the templates in the browser.

## Front-end conventions
- A view is `defineView('#template-id', factory, props?)` (see `js/defineView.js`): the factory returns state and methods in one object, and a
  `load()` method runs when the view mounts. Route params arrive as props.
- Templates are compiled in the browser, so: never put `v-if` and `v-for` on the same element; do not use self-closing custom components;
  close every tag. Check that new templates keep their tags balanced.
- Add pages in three places: the template in `index.html`, the view in `js/views/`, the route in `js/router.js` (with `meta.roles`).
  The club office side panel is data, not markup: Website menus, Club office menu (`MenuPlacement.Office`, `js/officeMenu.js`), where an
  item links to `#/path` and shows only to the route's `meta.roles`. A new office page gets a menu item there (and in the
  `Seeder` default). A page with no item of its own sets `meta.menu` to the path whose item it highlights.
- Dates are `yyyy-mm-dd` strings. Do not build them with `toISOString()` (time-zone shift); see `js/views/events.js` for helpers.
- Static files are served with `Cache-Control: no-cache`, so a normal refresh picks up changes.
- The club office User guide (`#/guide`, "User guide" in the office top bar) is plain text in `wwwroot/data/office-guide.txt`
  (`# ` chapter, optional `Who:` roles line, `## ` topic, body in site formatting). Keep its button names and steps in step with the screens
  when you change them. It is `.txt` because the static file server does not serve unknown types such as `.md`.

## Style
- Keep controllers thin and DTOs in `Dtos.cs`. Validation errors use `Problem(message, statusCode: ...)` with a message the member can act on.
- Plain, friendly UK English in user-facing text; money as £ with 2 dp.
- Prefer small, focused changes. Explain any change that affects stored data.
