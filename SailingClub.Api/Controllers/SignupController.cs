using System.Security.Claims;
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
/// Creating a login with email verification. Step 1 (POST): the form is checked and parked as a PendingSignup, and a link
/// is emailed. Step 2 (POST verify): using the link creates the login (email confirmed) and signs the person in.
/// Online sign-ups also get a six-digit code in the same email (POST verify-code), for typing into the sign-up page.
/// Joining online: the person creates a login only (name, email, password). Once signed in they fill in the membership
/// application, and ask for boat spaces if they want them (JoinController).
/// Staff (Admin, Secretary) sign someone up with the whole application (POST office): it has no password, and the new
/// member chooses one when they open the link, which creates the login, member, Pending membership and invoice in one
/// transaction. That is how members are added, so every member has a login. Boats are added afterwards on the Boats screen.
/// A pending sign-up with a password is an online login; one without is a staff sign-up.
/// [AllowAnonymous] is on each public action rather than the class, because on the class it would override the
/// staff-only [Authorize] on Office.
/// </summary>
[ApiController, Route("api/signup")]
public class SignupController(ClubDbContext db, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, Mailer mailer, ILogger<SignupController> log) : ControllerBase
{
    private static readonly TimeSpan LinkLife = TimeSpan.FromHours(48);
    private static readonly TimeSpan PendingKeep = TimeSpan.FromDays(7);
    private static readonly TimeSpan ResendGap = TimeSpan.FromMinutes(1);
    // The code is only six digits, so it is short-lived and allows few tries; the link stays the long-lived way in.
    private static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(15);
    private const int CodeTries = 5;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [HttpGet("options"), AllowAnonymous]
    public async Task<SignupOptions> Options()
    {
        var today = Joining.Today;
        var season = await Joining.SeasonAsync(db);
        var boatTypes = await db.BoatTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name)
            .Select(t => new BoatTypeDto(t.BoatTypeId, t.Name, t.AnnualStorageFee, t.IsActive)).ToListAsync();
        var keyDeposit = await ClubKeys.DepositAsync(db);
        if (season is null) return new(false, Joining.Closed, null, null, [], boatTypes, keyDeposit);

        var types = await db.MembershipTypes.AsNoTracking().Where(t => t.IsActive).OrderByDescending(t => t.AnnualFee).ToListAsync();
        var spa = StatePensionAge.Describe(today);
        var options = types.Select(t =>
        {
            var (days, amount) = PricingRules.JoiningCharge(t.AnnualFee, today, season.EndsOn);
            return new MembershipTypeOption(t.MembershipTypeId, t.Name, t.AnnualFee, t.MinAge, t.MaxAge, t.FromStatePensionAge,
                t.FromStatePensionAge ? spa : null, t.AllowsStudents, t.IsHousehold, amount, days, t.Description);
        }).ToList();
        return new(true, null, season.Name, season.EndsOn, options, boatTypes, keyDeposit);
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string NewToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    private static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
    // Salted with the email so the same code for two people hashes differently.
    private static string CodeHash(string email, string code) => Hash($"{email.ToLowerInvariant()}:{code}");

    private const string Taken = "That email address is already registered. Sign in, or contact the club if you cannot.";

    private async Task<bool> EmailTakenAsync(string email) =>
        await db.Members.AnyAsync(m => m.Email == email) || await users.FindByEmailAsync(email) is not null;

    private async Task<string?> SendLinkAsync(PendingSignup pending, string firstName)
    {
        var baseUrl = mailer.BaseUrl(Request);
        if (baseUrl is null) return "Email is not configured (Email:BaseUrl).";
        var token = NewToken();
        pending.TokenHash = Hash(token);
        pending.LastSentAtUtc = DateTime.UtcNow;
        // Online sign-ups also get a code to type into the page they are on. Staff sign-ups have no such page.
        var code = pending.PasswordHash is null ? null : NewCode();
        pending.CodeHash = code is null ? null : CodeHash(pending.Email, code);
        pending.CodeAttempts = 0;
        await db.SaveChangesAsync();

        var link = $"{baseUrl}/#/verify?token={token}";
        var body = pending.PasswordHash is null
            // Signed up by the club: they have not chosen a password yet.
            ? $"Hello {firstName},\n\nCombs Sailing Club has signed you up as a member. To finish joining, open this link and choose a password for signing in:\n\n{link}\n\n" +
              $"The link works for {(int)LinkLife.TotalHours} hours. Your membership invoice is created when you finish.\n\n" +
              "If you were not expecting this, you can ignore this message."
            : $"Hello {firstName},\n\nThank you for creating a login with Combs Sailing Club. Please confirm your email address by opening this link:\n\n{link}\n\n" +
              $"Or type this code into the sign-up page: {code![..3]} {code[3..]}\n\n" +
              $"The link works for {(int)LinkLife.TotalHours} hours and the code for {(int)CodeLife.TotalMinutes} minutes. You then fill in your membership application, and can ask for a space " +
              "in the boat park.\n\nIf you did not ask for this, you can ignore this message.";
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

    /// <summary>Joining online, step 1: a login. The membership application follows once the email is confirmed.</summary>
    [HttpPost, AllowAnonymous, EnableRateLimiting("signup")]
    public async Task<IActionResult> Register(AccountInput input)
    {
        if (await Joining.SeasonAsync(db) is null) return Problem(Joining.Closed, statusCode: 409);
        var email = input.Email.Trim();
        // Check the password now so the person finds out before waiting for an email.
        var passwordProblem = await PasswordProblemAsync(email, input.Password);
        if (passwordProblem is not null) return Problem(passwordProblem, statusCode: 400);
        var passwordHash = users.PasswordHasher.HashPassword(new IdentityUser { UserName = email, Email = email }, input.Password!);
        input.Password = null;   // never stored in the payload
        input.Email = email;
        return await ParkAsync(email, input.FirstName.Trim(), JsonSerializer.Serialize(input, Json), passwordHash);
    }

    /// <summary>
    /// Staff sign someone up with the whole application, without a password. The person is emailed a link; opening it, they
    /// choose a password, and that creates their login, membership and invoice.
    /// </summary>
    [HttpPost("office"), Authorize(Roles = "Admin,Secretary")]
    public async Task<IActionResult> Office(SignupInput input)
    {
        var (error, status, _, _) = await Joining.CheckAsync(db, input, Joining.Today);
        if (error is not null) return Problem(error, statusCode: status);
        var email = input.Email.Trim();
        input.Email = email;
        var result = await ParkAsync(email, input.FirstName.Trim(), JsonSerializer.Serialize(input, Json), passwordHash: null);
        if (result is AcceptedResult) log.LogInformation("{User} signed up {Email} for membership", User.Identity?.Name, email);
        return result;
    }

    /// <summary>Parks a checked form as a PendingSignup, then emails the link that completes it.</summary>
    private async Task<IActionResult> ParkAsync(string email, string firstName, string payloadJson, string? passwordHash)
    {
        if (await EmailTakenAsync(email)) return Problem(Taken, statusCode: 409);

        // Tidy away abandoned sign-ups, then park this one (replacing any earlier attempt with the same email).
        var cutoff = DateTime.UtcNow - PendingKeep;
        await db.PendingSignups.Where(p => p.CreatedAtUtc < cutoff).ExecuteDeleteAsync();

        var pending = await db.PendingSignups.FirstOrDefaultAsync(p => p.Email == email);
        if (pending is null)
        {
            pending = new PendingSignup { Email = email, TokenHash = Hash(NewToken()) };
            db.PendingSignups.Add(pending);
        }
        pending.PasswordHash = passwordHash;
        pending.PayloadJson = payloadJson;
        pending.CreatedAtUtc = DateTime.UtcNow;

        var failure = await SendLinkAsync(pending, firstName);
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
        var input = JsonSerializer.Deserialize<AccountInput>(pending.PayloadJson, Json);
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
        var input = JsonSerializer.Deserialize<AccountInput>(pending.PayloadJson, Json);
        return new VerifyInfo(pending.Email, input?.FirstName ?? "", pending.PasswordHash is null);
    }

    // On the "login" limit (10 a minute) rather than "signup" (5 in 10 minutes): someone choosing a password here may
    // need a few tries to meet the rules, and the link itself is unguessable.
    [HttpPost("verify"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Verify(VerifyRequest req)
    {
        var pending = await FindPendingAsync(req.Token);
        if (pending is null) return Problem(LinkGone, statusCode: 410);
        var email = pending.Email;
        if (await EmailTakenAsync(email))
        {
            db.PendingSignups.Remove(pending);
            await db.SaveChangesAsync();
            return Problem(Taken, statusCode: 409);
        }
        return pending.PasswordHash is not null ? await CreateLoginAsync(pending) : await FinishOfficeSignupAsync(pending, req.Password);
    }

    private const string CodeWrong = "That code is not right, or it has expired. Check you used the code from the latest email, " +
        "or use the link in it. After 5 wrong tries the code stops working: send the email again for a new one.";

    /// <summary>
    /// Joining online: confirms with the six-digit code from the email instead of the link, so the person stays in the tab
    /// they signed up in. Every failure gives the same answer, so it does not tell anyone who has signed up.
    /// </summary>
    [HttpPost("verify-code"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> VerifyCode(VerifyCodeRequest req)
    {
        var email = req.Email.Trim();
        var code = new string(req.Code.Where(char.IsAsciiDigit).ToArray());
        var pending = await db.PendingSignups.FirstOrDefaultAsync(p => p.Email == email);
        if (pending?.CodeHash is null || pending.PasswordHash is null || code.Length != 6
            || DateTime.UtcNow - pending.LastSentAtUtc > CodeLife || DateTime.UtcNow - pending.CreatedAtUtc > LinkLife)
            return Problem(CodeWrong, statusCode: 400);

        // Count the try first, in one statement, so tries made at the same time cannot get past the limit.
        var counted = await db.PendingSignups
            .Where(p => p.PendingSignupId == pending.PendingSignupId && p.CodeHash == pending.CodeHash && p.CodeAttempts < CodeTries)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CodeAttempts, p => p.CodeAttempts + 1));
        if (counted == 0) return Problem(CodeWrong, statusCode: 400);

        var expected = Convert.FromHexString(pending.CodeHash);
        var given = Convert.FromHexString(CodeHash(pending.Email, code));
        if (!CryptographicOperations.FixedTimeEquals(expected, given)) return Problem(CodeWrong, statusCode: 400);

        if (await EmailTakenAsync(pending.Email))
        {
            db.PendingSignups.Remove(pending);
            await db.SaveChangesAsync();
            return Problem(Taken, statusCode: 409);
        }
        return await CreateLoginAsync(pending);
    }

    /// <summary>Joining online: creates the login only, with the person's name kept on it for the membership application.</summary>
    private async Task<IActionResult> CreateLoginAsync(PendingSignup pending)
    {
        var input = JsonSerializer.Deserialize<AccountInput>(pending.PayloadJson, Json)!;
        var (user, error) = await Transactions.RunAsync(db, async tx =>
        {
            var (user, error) = await NewUserAsync(pending.Email, pending.PasswordHash!);
            if (error is not null) return (user, error);
            await users.AddClaimsAsync(user!, [new Claim(ClaimTypes.GivenName, input.FirstName.Trim()), new Claim(ClaimTypes.Surname, input.LastName.Trim())]);
            db.PendingSignups.Remove(pending);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return (user, error);
        });
        if (error is not null) return error;

        await signIn.SignInAsync(user!, isPersistent: false);
        return Ok(new SignupResult(pending.Email, ["Member"], false, null, null));
    }

    /// <summary>Signed up by staff: the person chooses their password now, and their member record, membership and invoice are created.</summary>
    private async Task<IActionResult> FinishOfficeSignupAsync(PendingSignup pending, string? password)
    {
        var email = pending.Email;
        if (string.IsNullOrEmpty(password)) return Problem("Choose a password.", statusCode: 400);
        var passwordProblem = await PasswordProblemAsync(email, password);
        if (passwordProblem is not null) return Problem(passwordProblem, statusCode: 400);
        var passwordHash = users.PasswordHasher.HashPassword(new IdentityUser { UserName = email, Email = email }, password);

        var input = JsonSerializer.Deserialize<SignupInput>(pending.PayloadJson, Json)!;
        var today = Joining.Today;
        var (checkError, status, season, type) = await Joining.CheckAsync(db, input, today);
        if (checkError is not null) return Problem(checkError, statusCode: status);

        var (user, invoice, error) = await Transactions.RunAsync(db, async tx =>
        {
            var (user, error) = await NewUserAsync(email, passwordHash);
            if (error is not null) return (user, (Invoice?)null, error);

            var member = Joining.NewMember(input, email, user!.Id, type!, today);
            db.Members.Add(member);
            var membership = new Membership { Member = member, SeasonId = season!.SeasonId, MembershipTypeId = type!.MembershipTypeId };
            db.Memberships.Add(membership);
            if (input.OrderKey) ClubKeys.Order(db, member, await ClubKeys.DepositAsync(db), today);
            var invoice = await Joining.IssueAsync(db, member, membership, type, season, today);

            db.PendingSignups.Remove(pending);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return (user, invoice, error);
        });
        if (error is not null) return error;

        await signIn.SignInAsync(user!, isPersistent: false);
        return Ok(new SignupResult(email, ["Member"], true, invoice!.InvoiceId, invoice.Total));
    }

    /// <summary>A confirmed login in the Member role. Returns the user, or the problem to answer with.</summary>
    private async Task<(IdentityUser? User, IActionResult? Error)> NewUserAsync(string email, string passwordHash)
    {
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true, PasswordHash = passwordHash };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail")) return (null, Problem(Taken, statusCode: 409));
            return (null, Problem(string.Join(" ", created.Errors.Select(e => e.Description)), statusCode: 400));
        }
        await users.AddToRoleAsync(user, "Member");
        return (user, null);
    }
}
