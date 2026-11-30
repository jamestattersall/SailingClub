# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

# Combs Sailing Club membership app

Membership system for a sailing club: members, families, invoices and renewals, boats and storage, events calendar with duties, member
portal, public home page and online sign-up with email verification. See `README.md` for the feature descriptions.

## Stack and layout
- .NET 11 Web API, EF Core 11, SQL Server (LocalDB in development), ASP.NET Core Identity with cookie auth.
- `SailingClub.Domain` – entities, enums, pure rules (`PricingRules`, `DiscountRules`). No dependencies on the other projects.
- `SailingClub.Infrastructure` – `ClubDbContext`, `Seeder`, EF migrations.
- `SailingClub.Api` – controllers, DTOs (`Dtos.cs`), services (`RenewalService`, `BoatCharges`, `Mailer`), static helpers
  (`InvoiceRules`, `AddressQueries`, `ActingMember`), and the front end in `wwwroot`. Most business logic still lives inline in controllers.
- Front end: Vue 3 with **no build step**. `wwwroot/index.html` holds the layout and every view template (`<template id="...-tpl">`);
  `wwwroot/js/views/*.js` hold the view logic; `js/router.js` holds routes. Vue and vue-router load from unpkg through an import map.
  There is no npm, bundler or TypeScript. Do not add one without asking.

## Commands
- Build: `dotnet build` in the repo root (uses `SailingClub.slnx`). `dotnet build SailingClub.Api` also works (it builds the other two projects as references).
- Run: `dotnet run --project SailingClub.Api` (https://localhost:7082), or F5 in Visual Studio.
  **Starting the app applies pending migrations** (`Seeder.RunAsync` calls `MigrateAsync`) and seeds data, so running it after a model
  change counts as a database update: ask first.
- New migration: `dotnet ef migrations add <Name> -p SailingClub.Infrastructure -s SailingClub.Api`
- Apply: `dotnet ef database update -p SailingClub.Infrastructure -s SailingClub.Api`
- **Always run `dotnet build` after changing C# and fix errors before saying the work is done.** There are no automated tests yet.
- The owner creates and applies migrations. Write the model and DbContext changes, then tell them the migration name to use and any data
  that must be cleared first. Do not run `database update` or `database drop` unless asked.
- Front-end JS has no build, so check syntax with `node --check` on a copy named `.mjs`.
- Migrations live in `SailingClub.Infrastructure/Migrations` (the latest is `AddMembershipTypeDescription`); check there before adding one.
- EF Core 11 throws on synchronous I/O: keep all EF calls async.

## Domain rules to keep
- A family is a `Household`; its lead is the `Member` with `IsBillingContact`. One invoice per family, billed to the lead.
- Addresses belong to members and are shared rows. A family always lives at one address, so moving one family member moves them all.
  Call `AddressQueries.PruneAsync` after anything that can leave an address with nobody living there.
- Membership seasons run 1 Feb – 31 Jan (creating a season requires `EndsOn` = 31 Jan). A membership is Pending until its invoice is Paid.
  After changing an invoice's lines or payments, call `InvoiceRules.Refresh` (sets the status) and then `InvoiceRules.ActivateIfPaidAsync`.
- Only unpaid invoices can be voided. Voiding removes their Pending memberships and storage charges.
- Joining part-way through a season is pro-rata: `PricingRules.JoiningCharge` = annual × days remaining ÷ 365, 2 dp, capped at the annual fee.
  The sign-up season is the one covering tomorrow (`BoatCharges.SeasonOnAsync`).
- Each boat has a boat type with an annual storage fee, charged once per boat per season (`BoatStorageCharge`). Insurance details are per boat.
  Storage allocation is only location.
- Discounts are manual categories (fixed or percent), applied to the invoice total, or in the renewals preview. A discount is one negative
  invoice line per invoice, never more than what is still owed. A renewal invoice that is fully discounted is created Paid.
- The renewal run is one transaction and idempotent: running it twice creates nothing the second time.
- Roles: Admin, Treasurer, Secretary, Member. Admin and Secretary may act as a member through the `X-Act-As-Member` header (`ActingMember`);
  invoices viewed that way are Admin only. `js/api.js` adds the header only to `/me` and `/me/*` calls (while `store.actAs` is set), so
  a portal feature that should work while acting for a member must live under `/api/me`.
- Events: an `EventType` has default duties (`EventTypeDuty`). Scheduling a `ClubEvent` *copies* them to `DutySlot`s. Editing an event's duties
  never changes the type, and editing the type never changes existing events.
- Sign-up is two steps: the form is parked in `PendingSignup` and an email link is sent; verifying the link creates the login, member, boats,
  invoice and membership. Passwords and tokens are stored hashed only.

## Security conventions
- Secure by default: the fallback authorization policy needs a signed-in user. Anonymous endpoints must say `[AllowAnonymous]` deliberately.
- Cookie is HttpOnly, Secure, SameSite=Strict, and answers 401/403 rather than redirecting.
- All unsafe requests (POST/PUT/DELETE) are checked by `AntiforgeryFilter`: the SPA sends the `XSRF-TOKEN` cookie back in `X-XSRF-TOKEN`.
  Call `ensureCsrf()` after login, logout and sign-up verification.
- Public endpoints that create things (sign-up, verify, resend, login) are rate limited by the "signup" and "login" policies.
- Seeded admin and demo logins are for Development only. Secrets (SMTP password) go in user-secrets, never in the repo.

## Front-end conventions
- A view is `defineView('#template-id', factory, props?)` (see `js/defineView.js`): the factory returns state and methods in one object, and a
  `load()` method runs when the view mounts. Route params arrive as props.
- Templates are compiled in the browser, so: never put `v-if` and `v-for` on the same element; do not use self-closing custom components;
  close every tag. Check that new templates keep their tags balanced.
- Add pages in three places: the template in `index.html`, the view in `js/views/`, the route in `js/router.js` (with `meta.roles`), plus a
  nav link if it needs one.
- Dates are `yyyy-mm-dd` strings. Do not build them with `toISOString()` (time-zone shift); see `js/views/events.js` for helpers.
- Static files are served with `Cache-Control: no-cache`, so a normal refresh picks up changes.

## Style
- Keep controllers thin and DTOs in `Dtos.cs`. Validation errors use `Problem(message, statusCode: ...)` with a message the member can act on.
- Plain, friendly UK English in user-facing text; money as £ with 2 dp.
- Prefer small, focused changes. Explain any change that affects stored data.
