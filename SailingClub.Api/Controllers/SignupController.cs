using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// Public sign-up with email verification. Step 1 (POST): the form is checked and parked as a PendingSignup, and a
/// link is emailed. Step 2 (POST verify): using the link creates, in one transaction, the login (email confirmed),
/// the member (and a family for a family membership), address, boats, a Pending membership and the invoice, then
/// signs the person in. The membership starts when the invoice is paid. Pro-rata is worked out on the day of verifying.
/// Staff (Admin, Secretary) can fill in the same form for someone (POST office): it has no password, and the new member
/// chooses one when they open the link. That is how members are added, so every member has a login.
/// [AllowAnonymous] is on each public action rather than the class, because on the class it would override the
/// staff-only [Authorize] on Office.
/// </summary>
[ApiController, Route("api/signup")]
public class SignupController(ClubDbContext db, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, Mailer mailer, ILogger<SignupController> log) : ControllerBase
{
    private static readonly TimeSpan LinkLife = TimeSpan.FromHours(48);
    private static readonly TimeSpan PendingKeep = TimeSpan.FromDays(7);
    private static readonly TimeSpan ResendGap = TimeSpan.FromMinutes(1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    // Someone joining on 31 January belongs to the year that starts the next day; otherwise the year they are in.
    private Task<Season?> SeasonAsync() => BoatCharges.SeasonOnAsync(db, Today.AddDays(1));

    [HttpGet("options"), AllowAnonymous]
    public async Task<SignupOptions> Options()
    {
        var season = await SeasonAsync();
        var boatTypes = await db.BoatTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name)
            .Select(t => new BoatTypeDto(t.BoatTypeId, t.Name, t.AnnualStorageFee, t.IsActive)).ToListAsync();
        if (season is null)
            return new(false, "Online sign-up is not open at the moment. Please contact the club.", null, null, [], boatTypes);

        var types = await db.MembershipTypes.AsNoTracking().Where(t => t.IsActive).OrderByDescending(t => t.AnnualFee).ToListAsync();
        var options = types.Select(t =>
        {
            var (days, amount) = PricingRules.JoiningCharge(t.AnnualFee, Today, season.EndsOn);
            return new MembershipTypeOption(t.MembershipTypeId, t.Name, t.AnnualFee, t.MinAge, t.MaxAge, t.IsHousehold, amount, days, t.Description);
        }).ToList();
        return new(true, null, season.Name, season.EndsOn, options, boatTypes);
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string NewToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Checks the form against the membership year, types and ages. Returns an error message, or null.</summary>
    private async Task<(string? Error, int Status, Season? Season, MembershipType? Type)> CheckAsync(SignupInput input, DateOnly today)
    {
        var season = await SeasonAsync();
        if (season is null) return ("Online sign-up is not open at the moment. Please contact the club.", 409, null, null);

        var type = await db.MembershipTypes.FirstOrDefaultAsync(t => t.MembershipTypeId == input.MembershipTypeId && t.IsActive);
        if (type is null) return ("Choose a membership type.", 400, null, null);
        if (type.MinAge is not null || type.MaxAge is not null)
        {
            if (input.DateOfBirth is not { } dob) return ($"A date of birth is needed for {type.Name} membership.", 400, null, null);
            var age = PricingRules.AgeOn(dob, today);
            if ((type.MinAge is not null && age < type.MinAge) || (type.MaxAge is not null && age > type.MaxAge))
                return ($"{type.Name} membership does not fit that date of birth. Choose another type.", 400, null, null);
        }
        if (input.DateOfBirth is { } d && (d > today || d < today.AddYears(-120))) return ("Check the date of birth.", 400, null, null);

        var boatTypeIds = input.Boats.Select(b => b.BoatTypeId).Distinct().ToList();
        var activeIds = await db.BoatTypes.Where(t => boatTypeIds.Contains(t.BoatTypeId) && t.IsActive).Select(t => t.BoatTypeId).ToListAsync();
        if (boatTypeIds.Any(id => !activeIds.Contains(id))) return ("Choose a boat type for each boat.", 400, null, null);
        return (null, 200, season, type);
    }

    private async Task<bool> EmailTakenAsync(string email) =>
        await db.Members.AnyAsync(m => m.Email == email) || await users.FindByEmailAsync(email) is not null;

    private async Task<string?> SendLinkAsync(PendingSignup pending, string firstName)
    {
        var baseUrl = mailer.BaseUrl(Request);
        if (baseUrl is null) return "Email is not configured (Email:BaseUrl).";
        var token = NewToken();
        pending.TokenHash = Hash(token);
        pending.LastSentAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var link = $"{baseUrl}/#/verify?token={token}";
        var body = pending.PasswordHash is null
            // Signed up by the club: they have not chosen a password yet.
            ? $"Hello {firstName},\n\nCombs Sailing Club has signed you up as a member. To finish joining, open this link and choose a password for signing in:\n\n{link}\n\n" +
              $"The link works for {(int)LinkLife.TotalHours} hours. Your membership invoice is created when you finish.\n\n" +
              "If you were not expecting this, you can ignore this message."
            : $"Hello {firstName},\n\nThank you for joining Combs Sailing Club. Please confirm your email address by opening this link:\n\n{link}\n\n" +
              $"The link works for {(int)LinkLife.TotalHours} hours. Your membership invoice is created when you confirm.\n\n" +
              "If you did not ask to join, you can ignore this message.";
        var subject = pending.PasswordHash is null ? "Finish joining Combs Sailing Club" : "Confirm your email address - Combs Sailing Club";
        try { await mailer.SendAsync(pending.Email, subject, body); }
        catch (Exception ex)
        {
            log.LogError(ex, "Could not send verification email to {Email}", pending.Email);
            return "We could not send the confirmation email. Please try again later or contact the club.";
        }
        return null;
    }

    /// <summary>Checks a new password against the Identity rules. Returns the problems as one sentence, or null.</summary>
    private async Task<string?> PasswordProblemAsync(string email, string? password)
    {
        var probe = new IdentityUser { UserName = email, Email = email };
        var problems = new List<string>();
        foreach (var v in users.PasswordValidators)
        {
            var r = await v.ValidateAsync(users, probe, password ?? "");
            if (!r.Succeeded) problems.AddRange(r.Errors.Select(e => e.Description));
        }
        return problems.Count > 0 ? string.Join(" ", problems) : null;
    }

    /// <summary>The public form: the person joining fills it in, password included.</summary>
    [HttpPost, AllowAnonymous, EnableRateLimiting("signup")]
    public async Task<IActionResult> Register(SignupInput input)
    {
        // Check the password now so the person finds out before waiting for an email.
        var passwordProblem = await PasswordProblemAsync(input.Email.Trim(), input.Password);
        if (passwordProblem is not null) return Problem(passwordProblem, statusCode: 400);
        var email = input.Email.Trim();
        return await ParkAsync(input, users.PasswordHasher.HashPassword(new IdentityUser { UserName = email, Email = email }, input.Password!));
    }

    /// <summary>
    /// Staff sign someone up with the same form, without a password. The person is emailed a link; opening it, they choose
    /// a password, and that creates their login, membership and invoice exactly as a public sign-up does.
    /// </summary>
    [HttpPost("office"), Authorize(Roles = "Admin,Secretary")]
    public async Task<IActionResult> Office(SignupInput input)
    {
        var result = await ParkAsync(input, passwordHash: null);
        if (result is AcceptedResult) log.LogInformation("{User} signed up {Email} for membership", User.Identity?.Name, input.Email);
        return result;
    }

    /// <summary>Checks the form and parks it as a PendingSignup, then emails the link that completes it.</summary>
    private async Task<IActionResult> ParkAsync(SignupInput input, string? passwordHash)
    {
        var today = Today;
        var (error, status, _, _) = await CheckAsync(input, today);
        if (error is not null) return Problem(error, statusCode: status);

        var email = input.Email.Trim();
        if (await EmailTakenAsync(email))
            return Problem("That email address is already registered. Sign in, or contact the club if you cannot.", statusCode: 409);

        // Tidy away abandoned sign-ups, then park this one (replacing any earlier attempt with the same email).
        var cutoff = DateTime.UtcNow - PendingKeep;
        await db.PendingSignups.Where(p => p.CreatedAtUtc < cutoff).ExecuteDeleteAsync();

        input.Password = null;   // never stored in the payload
        input.Email = email;
        var pending = await db.PendingSignups.FirstOrDefaultAsync(p => p.Email == email);
        if (pending is null)
        {
            pending = new PendingSignup { Email = email, TokenHash = Hash(NewToken()) };
            db.PendingSignups.Add(pending);
        }
        pending.PasswordHash = passwordHash;
        pending.PayloadJson = JsonSerializer.Serialize(input, Json);
        pending.CreatedAtUtc = DateTime.UtcNow;

        var failure = await SendLinkAsync(pending, input.FirstName.Trim());
        if (failure is not null) return Problem(failure, statusCode: 502);
        return Accepted(new SignupPending(email));
    }

    /// <summary>Sends the link again. Always answers 204 so it cannot be used to discover who has applied.</summary>
    [HttpPost("resend"), AllowAnonymous, EnableRateLimiting("signup")]
    public async Task<IActionResult> Resend(ResendRequest req)
    {
        var email = req.Email.Trim();
        var pending = await db.PendingSignups.FirstOrDefaultAsync(p => p.Email == email);
        if (pending is null || DateTime.UtcNow - pending.LastSentAtUtc < ResendGap) return NoContent();
        var input = JsonSerializer.Deserialize<SignupInput>(pending.PayloadJson, Json);
        pending.CreatedAtUtc = DateTime.UtcNow;   // a resend restarts the clock
        var failure = await SendLinkAsync(pending, input?.FirstName ?? "");
        if (failure is not null) return Problem(failure, statusCode: 502);
        return NoContent();
    }

    private const string LinkGone = "This link has already been used or has expired. If you have already confirmed, sign in. Otherwise, sign up again.";

    /// <summary>The pending sign-up behind a link, or null if the link is unknown or out of date (an expired one is removed).</summary>
    private async Task<PendingSignup?> FindPendingAsync(string token)
    {
        var hash = Hash(token.Trim());
        var pending = await db.PendingSignups.FirstOrDefaultAsync(p => p.TokenHash == hash);
        if (pending is null) return null;
        if (DateTime.UtcNow - pending.CreatedAtUtc > LinkLife)
        {
            db.PendingSignups.Remove(pending);
            await db.SaveChangesAsync();
            return null;
        }
        return pending;
    }

    /// <summary>
    /// What the link page needs before finishing: whose sign-up it is and whether they still have to choose a password
    /// (staff signed them up). Changes nothing. The token is 256 random bits, so this cannot be used to guess links.
    /// </summary>
    [HttpPost("verify/check"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<ActionResult<VerifyInfo>> CheckLink(VerifyRequest req)
    {
        var pending = await FindPendingAsync(req.Token);
        if (pending is null) return Problem(LinkGone, statusCode: 410);
        var input = JsonSerializer.Deserialize<SignupInput>(pending.PayloadJson, Json);
        return new VerifyInfo(pending.Email, input?.FirstName ?? "", pending.PasswordHash is null);
    }

    // On the "login" limit (10 a minute) rather than "signup" (5 in 10 minutes): someone choosing a password here may
    // need a few tries to meet the rules, and the link itself is unguessable.
    [HttpPost("verify"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Verify(VerifyRequest req)
    {
        var pending = await FindPendingAsync(req.Token);
        if (pending is null) return Problem(LinkGone, statusCode: 410);

        var input = JsonSerializer.Deserialize<SignupInput>(pending.PayloadJson, Json)!;
        var email = pending.Email;

        // Signed up by staff: the person chooses their password now.
        var passwordHash = pending.PasswordHash;
        if (passwordHash is null)
        {
            if (string.IsNullOrEmpty(req.Password)) return Problem("Choose a password.", statusCode: 400);
            var passwordProblem = await PasswordProblemAsync(email, req.Password);
            if (passwordProblem is not null) return Problem(passwordProblem, statusCode: 400);
            passwordHash = users.PasswordHasher.HashPassword(new IdentityUser { UserName = email, Email = email }, req.Password);
        }
        var today = Today;
        var (error, status, season, type) = await CheckAsync(input, today);
        if (error is not null) return Problem(error, statusCode: status);
        if (await EmailTakenAsync(email))
        {
            db.PendingSignups.Remove(pending);
            await db.SaveChangesAsync();
            return Problem("That email address is already registered. Sign in, or contact the club if you cannot.", statusCode: 409);
        }

        await using var tx = await db.Database.BeginTransactionAsync();

        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true, PasswordHash = passwordHash };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
                return Problem("That email address is already registered. Sign in, or contact the club if you cannot.", statusCode: 409);
            return Problem(string.Join(" ", created.Errors.Select(e => e.Description)), statusCode: 400);
        }
        await users.AddToRoleAsync(user, "Member");

        var member = new Member
        {
            FirstName = input.FirstName.Trim(), LastName = input.LastName.Trim(), Email = email, Phone = Clean(input.Phone),
            DateOfBirth = input.DateOfBirth, JoinedOn = today, Status = MemberStatus.Active, IdentityUserId = user.Id,
            EmergencyContactName = Clean(input.EmergencyContactName), EmergencyContactPhone = Clean(input.EmergencyContactPhone),
            Address = new Address
            {
                Line1 = input.AddressLine1.Trim(), Line2 = Clean(input.AddressLine2), City = input.City.Trim(),
                Postcode = input.Postcode.Trim().ToUpperInvariant()
            }
        };
        if (type!.IsHousehold)
        {
            // The person signing up leads the family and pays for it. Staff add the other family members later.
            member.Household = new Household { Name = $"{member.LastName} family" };
            member.IsBillingContact = true;
        }
        db.Members.Add(member);

        // The invoice: membership for the rest of this membership year, then each boat's storage fee.
        var (days, fee) = PricingRules.JoiningCharge(type.AnnualFee, today, season!.EndsOn);
        var inv = CultureInfo.InvariantCulture;
        var description = days >= 365
            ? $"{type.Name} membership {season.Name}"
            : $"{type.Name} membership {season.Name}, joining {today.ToString("d MMM yyyy", inv)}: " +
              $"£{type.AnnualFee.ToString("0.00", inv)} ÷ 365 × {days} days to {season.EndsOn.ToString("d MMM yyyy", inv)}";
        var invoice = new Invoice
        {
            Member = member, SeasonId = season.SeasonId, IssuedOn = today, DueOn = today.AddDays(30),
            Status = InvoiceStatus.Issued, Lines = [new InvoiceLine { Description = description, Amount = fee }]
        };
        db.Invoices.Add(invoice);

        foreach (var b in input.Boats)
        {
            var boat = new Boat
            {
                Owner = member, Name = b.Name.Trim(), SailNumber = Clean(b.SailNumber), BoatClass = Clean(b.BoatClass),
                BoatTypeId = b.BoatTypeId, InsurerName = Clean(b.InsurerName),
                InsurancePolicyNumber = Clean(b.InsurancePolicyNumber), InsuranceExpiresOn = b.InsuranceExpiresOn
            };
            db.Boats.Add(boat);
            await BoatCharges.ChargeAsync(db, boat, member, season, invoice);
        }

        var settled = invoice.Total <= 0;
        if (settled) invoice.Status = InvoiceStatus.Paid;
        db.Memberships.Add(new Membership
        {
            Member = member, SeasonId = season.SeasonId, MembershipTypeId = type.MembershipTypeId, Invoice = invoice,
            Status = settled ? MembershipStatus.Active : MembershipStatus.Pending
        });

        db.PendingSignups.Remove(pending);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        await signIn.SignInAsync(user, isPersistent: false);
        return Ok(new SignupResult(email, ["Member"], invoice.InvoiceId, invoice.Total));
    }
}
