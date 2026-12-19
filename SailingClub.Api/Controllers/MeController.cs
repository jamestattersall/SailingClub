using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>What a signed-in member can see and do about themselves. Everything is scoped to the member linked to the login.</summary>
[ApiController, Route("api/me"), Authorize]
public class MeController(ClubDbContext db, UserManager<IdentityUser> users) : ControllerBase
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private Task<Member?> CurrentAsync() => ActingMember.ResolveAsync(db, users, User, Request);

    private ObjectResult NotLinked() =>
        Problem("Your login is not linked to a member record. Ask the secretary to set one up.", statusCode: 403);

    // ---------- Profile
    [HttpGet("profile")]
    public async Task<ActionResult<MyProfile>> Profile()
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        return await BuildProfileAsync(m);
    }

    /// <summary>
    /// The member's name and how their membership stands, for the home page welcome. A paid membership for this season or a
    /// later one counts as active; otherwise one waiting for its invoice to be paid; otherwise none.
    /// </summary>
    [HttpGet("welcome")]
    public async Task<ActionResult<MyWelcome>> Welcome([FromServices] BoatPark boatPark)
    {
        var m = await CurrentAsync();
        if (m is null)
        {
            // A login made online that has not sent its membership application yet.
            var user = ActingMember.IsActing(User, Request) ? null : await users.GetUserAsync(User);
            if (user is null || !User.IsInRole("Member")) return NotLinked();
            var claims = await users.GetClaimsAsync(user);
            return new MyWelcome(claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.GivenName)?.Value ?? "",
                claims.FirstOrDefault(c => c.Type == System.Security.Claims.ClaimTypes.Surname)?.Value ?? "",
                WelcomeStanding.NotJoined, null, null, null, false, false, [], 0, 0);
        }
        var today = Today;
        var (unpaid, owed) = await UnpaidAsync(m.MemberId);

        // Applied to join with a boat: waiting for the boat park manager, or for the applicant's choice after "no space".
        if (await boatPark.ApplicationAsync(m.MemberId) is { } application)
        {
            var stage = await boatPark.StageAsync(m);
            var season = await db.Seasons.AsNoTracking().FirstAsync(s => s.SeasonId == application.SeasonId);
            return new MyWelcome(m.FirstName, m.LastName,
                stage == JoinStage.BoatSpaceDeclined ? WelcomeStanding.BoatSpaceDeclined : WelcomeStanding.AwaitingBoatSpace,
                application.MembershipType.Name, season.Name, season.EndsOn, m.IsBillingContact, false,
                await WelcomeBoatsAsync(m.MemberId, today, withDeclined: true), unpaid, owed);
        }

        var current = await db.Memberships.AsNoTracking()
            // Last year's membership still counts in January (the grace month), with this year's renewal awaiting payment.
            .Where(x => x.MemberId == m.MemberId && x.Season.EndsOn >= MembershipYear.CurrentFrom(today)
                && (x.Status == MembershipStatus.Active || x.Status == MembershipStatus.Pending))
            .OrderBy(x => x.Season.StartsOn)
            .Select(x => new { x.Status, Type = x.MembershipType.Name, Season = x.Season.Name, x.Season.StartsOn, x.Season.EndsOn })
            .ToListAsync();

        var boats = await WelcomeBoatsAsync(m.MemberId, today, withDeclined: false);

        var active = current.FirstOrDefault(x => x.Status == MembershipStatus.Active);
        var pending = current.FirstOrDefault(x => x.Status == MembershipStatus.Pending);
        if (active is not null)
            return new MyWelcome(m.FirstName, m.LastName, WelcomeStanding.Active, active.Type, active.Season, active.EndsOn,
                m.IsBillingContact, RenewalAwaitingPayment: pending is not null && pending.StartsOn > active.EndsOn, boats, unpaid, owed);
        if (pending is not null)
            return new MyWelcome(m.FirstName, m.LastName, WelcomeStanding.AwaitingPayment, pending.Type, pending.Season, pending.EndsOn,
                m.IsBillingContact, false, boats, unpaid, owed);
        return new MyWelcome(m.FirstName, m.LastName, WelcomeStanding.Inactive, null, null, null, m.IsBillingContact, false, boats, unpaid, owed);
    }

    /// <summary>
    /// The member's own boats kept at the club or waiting for a space (and, with <paramref name="withDeclined"/>, those the
    /// boat park could not take), with how their insurance stands today and their storage space this season.
    /// </summary>
    private async Task<List<WelcomeBoat>> WelcomeBoatsAsync(int memberId, DateOnly today, bool withDeclined)
    {
        var boats = await db.Boats.AsNoTracking()
            .Where(b => b.OwnerMemberId == memberId && (b.Status == BoatStatus.Stored || b.Status == BoatStatus.Requested
                || (withDeclined && b.Status == BoatStatus.Declined)))
            .OrderBy(b => b.Name)
            .Select(b => new { b.BoatId, b.Name, b.SailNumber, b.BoatClass, b.InsuranceExpiresOn, b.Status, b.DeclineReason }).ToListAsync();
        if (boats.Count == 0) return [];

        // Spaces are given out for the season covering tomorrow, so an applicant's new space shows on 31 December too.
        var season = await BoatCharges.SeasonOnAsync(db, today) ?? await Joining.SeasonAsync(db);
        var ids = boats.Select(b => b.BoatId).ToList();
        var spaces = season is null ? [] : (await db.StorageAllocations.AsNoTracking()
                .Where(a => ids.Contains(a.BoatId) && a.SeasonId == season.SeasonId)
                .Select(a => new { a.BoatId, a.Space.Code }).ToListAsync())
            .GroupBy(a => a.BoatId).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(a => a.Code).Order()));

        return boats.Select(b => new WelcomeBoat(b.BoatId, b.Name, b.SailNumber, b.BoatClass, b.InsuranceExpiresOn,
            InsuranceRules.State(b.InsuranceExpiresOn, today), spaces.GetValueOrDefault(b.BoatId), b.Status, b.DeclineReason)).ToList();
    }

    /// <summary>Members can update how to reach them and their emergency and medical details. Name, email and address go through the secretary.</summary>
    [HttpPut("profile")]
    public async Task<ActionResult<MyProfile>> UpdateProfile(MyProfileInput input)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        m.Phone = Clean(input.Phone);
        m.EmergencyContactName = Clean(input.EmergencyContactName);
        m.EmergencyContactPhone = Clean(input.EmergencyContactPhone);
        m.MedicalNotes = Clean(input.MedicalNotes);
        await db.SaveChangesAsync();
        return await BuildProfileAsync(m);
    }

    private async Task<MyProfile> BuildProfileAsync(Member m)
    {
        var family = m.HouseholdId is null ? null : await db.Households.AsNoTracking().FirstOrDefaultAsync(h => h.HouseholdId == m.HouseholdId);
        var address = await AddressQueries.GetAsync(db, m.AddressId);
        if (address is not null) address = address with { Occupants = [] }; // other residents' names are not shown to members

        var memberships = await db.Memberships.AsNoTracking().Where(x => x.MemberId == m.MemberId)
            .OrderByDescending(x => x.Season.StartsOn)
            .Select(x => new MyMembership(x.Season.Name, x.MembershipType.Name, x.Status)).ToListAsync();

        var (unpaid, owed) = await UnpaidAsync(m.MemberId);
        return new(m.MemberId, m.FirstName, m.LastName, m.Email, m.Phone, m.DateOfBirth, m.JoinedOn,
            m.EmergencyContactName, m.EmergencyContactPhone, m.MedicalNotes,
            family?.Name, m.IsBillingContact, address, memberships, unpaid, owed);
    }

    // A Secretary acting for a member does not see their invoices: money is for the Admin and Treasurer.
    private bool MayReadInvoices => !ActingMember.IsActing(User, Request) || User.IsInRole("Admin");
    private ObjectResult NoInvoices() => Problem("Invoices are for the Admin and Treasurer. Use the Invoices screen.", statusCode: 403);

    // ---------- Invoices: those billed to me, or covering one of my memberships (e.g. my family's invoice)
    [HttpGet("invoices")]
    public async Task<ActionResult<List<InvoiceListItem>>> Invoices()
    {
        if (!MayReadInvoices) return NoInvoices();
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var me = m.MemberId;
        var items = await db.Invoices.AsNoTracking()
            .Where(i => i.MemberId == me || db.Memberships.Any(x => x.InvoiceId == i.InvoiceId && x.MemberId == me))
            .OrderByDescending(i => i.IssuedOn)
            .Select(i => new { i, T = i.Lines.Sum(l => l.Amount), P = i.Payments.Sum(p => p.Amount) })
            .Select(x => new InvoiceListItem(x.i.InvoiceId, x.i.Member.LastName + ", " + x.i.Member.FirstName,
                x.i.IssuedOn, x.i.DueOn, x.i.Status, x.T, x.P, x.T - x.P))
            .ToListAsync();
        var inFlight = await InvoiceRules.OnlinePaymentsInFlightAsync(db, items.Select(x => x.InvoiceId).ToList());
        return items.Select(x => x with { OnlinePaymentPending = inFlight.Contains(x.InvoiceId) }).ToList();
    }

    [HttpGet("invoices/{id:int}")]
    public async Task<ActionResult<InvoiceDetail>> Invoice(int id, [FromServices] GoCardlessService gocardless)
    {
        if (!MayReadInvoices) return NoInvoices();
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var i = await LoadMyInvoiceAsync(m.MemberId, id, tracked: false);
        if (i is null) return NotFound();
        var pending = await InvoiceRules.OnlinePaymentInFlightAsync(db, i.InvoiceId);
        var canPayOnline = gocardless.IsConfigured && !pending && IsPayable(i) && !ActingMember.IsActing(User, Request);
        return InvoiceRules.ToDetail(i) with { OnlinePaymentPending = pending, CanPayOnline = canPayOnline };
    }

    /// <summary>Starts paying the invoice's balance online and returns the GoCardless page to send the member to.</summary>
    [HttpPost("invoices/{id:int}/gocardless")]
    public async Task<ActionResult<OnlinePaymentStart>> PayOnline(int id, [FromServices] GoCardlessService gocardless,
        [FromServices] Mailer mailer, [FromServices] ILogger<MeController> log)
    {
        if (ActingMember.IsActing(User, Request))
            return Problem("Members pay online themselves. Record a payment received on the Invoices screen.", statusCode: 403);
        if (!gocardless.IsConfigured) return Problem("Online payment is not available. Please contact the club treasurer.", statusCode: 409);
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var i = await LoadMyInvoiceAsync(m.MemberId, id, tracked: true);
        if (i is null) return NotFound();
        if (!IsPayable(i)) return Problem("This invoice has nothing left to pay.", statusCode: 409);
        if (await InvoiceRules.OnlinePaymentInFlightAsync(db, i.InvoiceId)) return Problem(InvoiceRules.InFlightMessage, statusCode: 409);
        var baseUrl = mailer.BaseUrl(Request);
        if (baseUrl is null) return Problem("Online payment is not set up yet (Email:BaseUrl). Please contact the club treasurer.", statusCode: 409);

        try { return new OnlinePaymentStart(await gocardless.StartAsync(i, baseUrl)); }
        catch (Exception ex) when (GoCardlessService.IsGoCardlessFailure(ex))
        {
            log.LogError(ex, "GoCardless refused to start a payment for invoice {InvoiceId}", i.InvoiceId);
            return Problem("Online payment is not available right now. Please try again later or contact the club treasurer.", statusCode: 502);
        }
    }

    /// <summary>
    /// The member's invoices with something left to pay (the same ones My invoices lists: billed to them, or covering one of
    /// their memberships), and the total owing, for the Pay now buttons. None while a Secretary acts for them.
    /// </summary>
    private async Task<(int Count, decimal Owed)> UnpaidAsync(int me)
    {
        if (!MayReadInvoices) return (0, 0);
        var balances = await db.Invoices.AsNoTracking()
            .Where(i => (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartPaid)
                && (i.MemberId == me || db.Memberships.Any(x => x.InvoiceId == i.InvoiceId && x.MemberId == me)))
            .Select(i => i.Lines.Sum(l => l.Amount) - i.Payments.Sum(p => p.Amount))
            .ToListAsync();
        var owing = balances.Where(b => b > 0).ToList();
        return (owing.Count, owing.Sum());
    }

    private static bool IsPayable(Invoice i) => i.Balance > 0 && i.Status is InvoiceStatus.Issued or InvoiceStatus.PartPaid;

    private Task<Invoice?> LoadMyInvoiceAsync(int me, int id, bool tracked)
    {
        var q = db.Invoices.Include(x => x.Member).Include(x => x.Lines).Include(x => x.Payments).AsQueryable();
        if (!tracked) q = q.AsNoTracking();
        return q.Where(x => x.InvoiceId == id && (x.MemberId == me || db.Memberships.Any(y => y.InvoiceId == x.InvoiceId && y.MemberId == me)))
            .FirstOrDefaultAsync();
    }

    // ---------- Duties
    [HttpGet("duties")]
    public async Task<ActionResult<MyDuties>> Duties()
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var today = Today;
        var slots = await db.DutySlots.AsNoTracking().Where(s => s.ClubEvent.Date >= today.AddDays(-30))
            .OrderBy(s => s.ClubEvent.Date).ThenBy(s => s.Role)
            .Select(s => new { s.DutySlotId, Date = s.ClubEvent.Date, EventTitle = s.ClubEvent.Title, s.Role, s.Notes, s.RequiredCount,
                s.QualificationId, Qualification = s.Qualification == null ? null : s.Qualification.Name }).ToListAsync();
        var ids = slots.Select(s => s.DutySlotId).ToList();
        var assignments = await db.DutyAssignments.AsNoTracking().Where(a => ids.Contains(a.DutySlotId))
            .Select(a => new { a.DutySlotId, a.MemberId, Name = a.Member.FirstName + " " + a.Member.LastName, a.Status }).ToListAsync();
        var held = (await db.MemberQualifications.Where(x => x.MemberId == m.MemberId).Select(x => x.QualificationId).ToListAsync()).ToHashSet();

        var mine = new List<DutyView>();
        var open = new List<DutyView>();
        var cover = new List<CoverView>();
        foreach (var s in slots)
        {
            var here = assignments.Where(a => a.DutySlotId == s.DutySlotId).ToList();
            var me = here.FirstOrDefault(a => a.MemberId == m.MemberId);
            var qualified = s.QualificationId is not { } q || held.Contains(q);
            var view = new DutyView(s.DutySlotId, s.Date, s.EventTitle, s.Role, s.Notes, s.RequiredCount, here.Count, me?.Status, s.Qualification, qualified);
            if (me is not null) mine.Add(view);
            else if (s.Date >= today)
            {
                if (here.Count < s.RequiredCount) open.Add(view);
                foreach (var o in here.Where(a => a.Status == DutyStatus.Offered))
                    cover.Add(new CoverView(s.DutySlotId, s.Date, s.EventTitle, s.Role, s.Notes, o.MemberId, o.Name, s.Qualification, qualified));
            }
        }
        return new MyDuties(mine, open, cover);
    }

    [HttpPost("duties/{slotId:int}/signup")]
    public async Task<IActionResult> SignUp(int slotId)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var slot = await db.DutySlots.Include(s => s.ClubEvent).Include(s => s.Assignments).FirstOrDefaultAsync(s => s.DutySlotId == slotId);
        if (slot is null) return NotFound();
        if (slot.ClubEvent.Date < Today) return Problem("That duty has already happened.", statusCode: 409);
        if (slot.Assignments.Any(a => a.MemberId == m.MemberId)) return Problem("You are already on this duty.", statusCode: 409);
        if (slot.Assignments.Count >= slot.RequiredCount) return Problem("This duty is already full.", statusCode: 409);
        if (await NeedsQualificationAsync(slot, m) is { } problem) return problem;
        slot.Assignments.Add(new DutyAssignment { MemberId = m.MemberId, Status = DutyStatus.Assigned });
        return await SaveAsync();
    }

    /// <summary>Drop out of a duty. Only possible two or more days ahead; closer than that, offer it for cover instead.</summary>
    [HttpPost("duties/{slotId:int}/withdraw")]
    public async Task<IActionResult> Withdraw(int slotId)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var a = await db.DutyAssignments.Include(x => x.Slot).ThenInclude(x => x.ClubEvent).FirstOrDefaultAsync(x => x.DutySlotId == slotId && x.MemberId == m.MemberId);
        if (a is null) return NotFound();
        if (a.Slot.ClubEvent.Date < Today.AddDays(2))
            return Problem("It is too close to the date to drop out. Offer the duty for cover, or ask the secretary.", statusCode: 409);
        db.DutyAssignments.Remove(a);
        return await SaveAsync();
    }

    /// <summary>Put your duty up for another member to take over. You stay on it until someone does.</summary>
    [HttpPost("duties/{slotId:int}/offer")]
    public Task<IActionResult> Offer(int slotId) => ChangeMyStatusAsync(slotId, DutyStatus.Assigned, DutyStatus.Offered);

    [HttpPost("duties/{slotId:int}/offer/cancel")]
    public Task<IActionResult> CancelOffer(int slotId) => ChangeMyStatusAsync(slotId, DutyStatus.Offered, DutyStatus.Assigned);

    private async Task<IActionResult> ChangeMyStatusAsync(int slotId, DutyStatus from, DutyStatus to)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var a = await db.DutyAssignments.Include(x => x.Slot).ThenInclude(x => x.ClubEvent).FirstOrDefaultAsync(x => x.DutySlotId == slotId && x.MemberId == m.MemberId);
        if (a is null) return NotFound();
        if (a.Slot.ClubEvent.Date < Today) return Problem("That duty has already happened.", statusCode: 409);
        if (a.Status != from) return Problem($"This duty is {a.Status}, so that is not possible.", statusCode: 409);
        a.Status = to;
        return await SaveAsync();
    }

    /// <summary>Take over a duty someone else has offered: it moves from them to you.</summary>
    [HttpPost("duties/{slotId:int}/take")]
    public async Task<IActionResult> Take(int slotId, TakeRequest request)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var slot = await db.DutySlots.Include(s => s.ClubEvent).Include(s => s.Assignments).FirstOrDefaultAsync(s => s.DutySlotId == slotId);
        if (slot is null) return NotFound();
        if (slot.ClubEvent.Date < Today) return Problem("That duty has already happened.", statusCode: 409);
        if (slot.Assignments.Any(a => a.MemberId == m.MemberId)) return Problem("You are already on this duty.", statusCode: 409);
        var offered = slot.Assignments.FirstOrDefault(a => a.MemberId == request.FromMemberId && a.Status == DutyStatus.Offered);
        if (offered is null) return Problem("That duty is no longer on offer.", statusCode: 409);
        if (await NeedsQualificationAsync(slot, m) is { } problem) return problem;
        db.DutyAssignments.Remove(offered);
        slot.Assignments.Add(new DutyAssignment { MemberId = m.MemberId, Status = DutyStatus.Assigned });
        return await SaveAsync();
    }

    /// <summary>A duty that needs a qualification is only for members who hold it.</summary>
    private async Task<ObjectResult?> NeedsQualificationAsync(DutySlot slot, Member m) =>
        await QualificationRules.MissingAsync(db, slot.QualificationId, m.MemberId) is { } missing
            ? Problem($"This duty needs {missing}. If {(ActingMember.IsActing(User, Request) ? "the member holds" : "you hold")} it, "
                + "tick it under Qualifications on Account first.", statusCode: 409)
            : null;

    // ---------- Qualifications: members say which they hold
    [HttpGet("qualifications")]
    public async Task<ActionResult<MyQualifications>> Qualifications()
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        return await BuildQualificationsAsync(m.MemberId);
    }

    /// <summary>
    /// Replaces the member's qualifications with the ones ticked. A retired qualification can be kept but not newly added.
    /// Duties the member is already on are not changed.
    /// </summary>
    [HttpPut("qualifications")]
    public async Task<ActionResult<MyQualifications>> UpdateQualifications(MyQualificationsInput input)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var wanted = input.QualificationIds.Distinct().ToHashSet();
        var current = await db.MemberQualifications.Where(x => x.MemberId == m.MemberId).ToListAsync();
        var adding = wanted.Except(current.Select(x => x.QualificationId)).ToList();
        if (adding.Count > 0 && await db.Qualifications.CountAsync(q => adding.Contains(q.QualificationId) && q.IsActive) != adding.Count)
            return Problem("The list of qualifications has changed. Reload the page and choose again.", statusCode: 409);
        db.MemberQualifications.RemoveRange(current.Where(x => !wanted.Contains(x.QualificationId)));
        db.MemberQualifications.AddRange(adding.Select(id => new MemberQualification { MemberId = m.MemberId, QualificationId = id }));
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Problem("Your qualifications changed while you were working. Reload and try again.", statusCode: 409); }
        return await BuildQualificationsAsync(m.MemberId);
    }

    private async Task<MyQualifications> BuildQualificationsAsync(int memberId)
    {
        var held = await db.MemberQualifications.AsNoTracking().Where(x => x.MemberId == memberId).Select(x => x.QualificationId).ToListAsync();
        var options = await db.Qualifications.AsNoTracking().Where(q => q.IsActive || held.Contains(q.QualificationId)).OrderBy(q => q.Name)
            .Select(q => new QualificationOption(q.QualificationId, q.Name, q.IsActive)).ToListAsync();
        return new MyQualifications(held, options);
    }

    // ---------- Groups: the club groups the member is in (staff keep them on the Groups screen)
    [HttpGet("groups")]
    public async Task<ActionResult<List<MyGroup>>> Groups()
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        return await db.GroupMembers.AsNoTracking().Where(x => x.MemberId == m.MemberId).OrderBy(x => x.Group.Name)
            .Select(x => new MyGroup(x.Group.Name, x.Group.Description, x.Position)).ToListAsync();
    }

    private async Task<IActionResult> SaveAsync()
    {
        try { await db.SaveChangesAsync(); return NoContent(); }
        catch (DbUpdateException) { return Problem("That duty changed while you were working. Reload and try again.", statusCode: 409); }
    }
}
