using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>
/// Requests for a space in the boat park, and what follows from the boat park manager's decisions.
/// A requested boat is not charged. Allocating it a space makes it Stored and charges its storage fee: an existing member's
/// goes on their open invoice for the season (or a new one); someone applying to join gets their joining invoice (membership
/// plus storage) once none of their requests is still waiting. If every request of an applicant is declined, they choose
/// to join without a space or to cancel (JoinController).
/// Emails are sent after saving; a failed email is logged and does not undo anything.
/// </summary>
public class BoatPark(ClubDbContext db, Mailer mailer, ILogger<BoatPark> log)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static string Money(decimal n) => "£" + n.ToString("0.00", Inv);

    /// <summary>The member's application to join that is waiting for the boat park, if they have one.</summary>
    public Task<Membership?> ApplicationAsync(int memberId) =>
        db.Memberships.Include(x => x.MembershipType)
            .FirstOrDefaultAsync(x => x.MemberId == memberId && x.Status == MembershipStatus.AwaitingBoatSpace);

    /// <summary>Where a member's application stands: Joined when they have none waiting.</summary>
    public async Task<JoinStage> StageAsync(Member member)
    {
        if (await ApplicationAsync(member.MemberId) is null) return JoinStage.Joined;
        var statuses = await db.Boats.Where(b => b.OwnerMemberId == member.MemberId).Select(b => b.Status).ToListAsync();
        return statuses.Any(s => s is BoatStatus.Requested or BoatStatus.Stored) ? JoinStage.AwaitingBoatSpace : JoinStage.BoatSpaceDeclined;
    }

    /// <summary>
    /// After a decision on one of an applicant's boats: once none is still waiting, issues the joining invoice if at least one
    /// boat has a space. Returns the invoice issued (null if none) and where the application now stands. Nothing is saved.
    /// </summary>
    private async Task<(Invoice? Invoice, JoinStage Stage)> SettleAsync(Member owner, Membership application, Season? season)
    {
        // Filtered in memory: the boat just decided on has its new status only in this unit of work, and a request just
        // withdrawn is still returned by the query (tracked as Deleted) until it is saved.
        var boats = (await db.Boats.Where(b => b.OwnerMemberId == owner.MemberId).ToListAsync())
            .Where(b => db.Entry(b).State != EntityState.Deleted).ToList();
        if (boats.Any(b => b.Status == BoatStatus.Requested)) return (null, JoinStage.AwaitingBoatSpace);
        if (!boats.Any(b => b.Status == BoatStatus.Stored)) return (null, JoinStage.BoatSpaceDeclined);
        if (season is null) return (null, JoinStage.AwaitingBoatSpace);   // no season to invoice for yet
        var invoice = await Joining.IssueAsync(db, owner, application, application.MembershipType, season, Joining.Today);
        return (invoice, JoinStage.Joined);
    }

    /// <summary>
    /// Allocates a space to a boat waiting for one, for the season spaces are being given out for (the one covering tomorrow).
    /// Saves. Returns an error message and status, or null.
    /// </summary>
    public async Task<(string? Error, int Status)> AllocateAsync(int boatId, int storageSpaceId, string? baseUrl)
    {
        var season = await Joining.SeasonAsync(db);
        if (season is null) return ("There is no membership season for tomorrow yet. Create it on the Renewals screen first.", 409);
        var boat = await db.Boats.Include(b => b.Owner).Include(b => b.BoatType).FirstOrDefaultAsync(b => b.BoatId == boatId);
        if (boat is null) return ("That boat is no longer on the list. Reload the page.", 404);
        if (boat.Status != BoatStatus.Requested) return ($"{boat.Name} is not waiting for a space any more. Reload the page.", 409);
        var space = await db.StorageSpaces.FindAsync(storageSpaceId);
        if (space is null || !space.IsActive) return ("Choose an available space.", 400);
        if (!space.IsRack && await db.StorageAllocations.AnyAsync(a => a.StorageSpaceId == space.StorageSpaceId && a.SeasonId == season.SeasonId))
            return ($"{space.Code} is already taken for {season.Name}. Choose another space.", 409);

        boat.Status = BoatStatus.Stored;
        boat.DeclineReason = null;
        db.StorageAllocations.Add(new StorageAllocation { StorageSpaceId = space.StorageSpaceId, Boat = boat, SeasonId = season.SeasonId });

        var application = await ApplicationAsync(boat.OwnerMemberId);
        Invoice? invoice = null;
        if (application is null) await BoatCharges.ChargeAsync(db, boat, boat.Owner, season);
        else (invoice, _) = await SettleAsync(boat.Owner, application, season);

        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return ("That space was just allocated by someone else. Reload and try again.", 409); }

        var fee = boat.BoatType?.AnnualStorageFee ?? 0;
        var text = new StringBuilder($"Hello {boat.Owner.FirstName},\n\nGood news: the boat park manager has allocated space {space.Code}");
        if (space.Area is not null) text.Append($" ({space.Area})");
        text.Append($" to {boat.Name} for {season.Name}.\n\n");
        if (application is null)
            text.Append(fee > 0 ? $"The storage fee of {Money(fee)} has been added to your invoice. Sign in to see it: {baseUrl}/#/me/invoices\n" : "");
        else if (invoice is not null)
            text.Append($"Your membership invoice is now ready: {Money(invoice.Total)}, including storage. Your membership starts when it is paid. " +
                        $"Sign in to see and pay it: {baseUrl}/#/me/invoices\n");
        else
            text.Append("Your membership invoice is issued once the boat park manager has decided on your other boats.\n");
        await TellAsync(boat.Owner.Email, $"Boat park space for {boat.Name} - Combs Sailing Club", text.ToString());
        return (null, 200);
    }

    /// <summary>The boat park has no space for a boat. Saves and tells the owner. Returns an error message and status, or null.</summary>
    public async Task<(string? Error, int Status)> DeclineAsync(int boatId, string? reason, string? baseUrl)
    {
        var boat = await db.Boats.Include(b => b.Owner).FirstOrDefaultAsync(b => b.BoatId == boatId);
        if (boat is null) return ("That boat is no longer on the list. Reload the page.", 404);
        if (boat.Status != BoatStatus.Requested) return ($"{boat.Name} is not waiting for a space any more. Reload the page.", 409);
        boat.Status = BoatStatus.Declined;
        boat.DeclineReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        var application = await ApplicationAsync(boat.OwnerMemberId);
        Invoice? invoice = null;
        var stage = JoinStage.Joined;
        if (application is not null) (invoice, stage) = await SettleAsync(boat.Owner, application, await Joining.SeasonAsync(db));
        await db.SaveChangesAsync();

        var text = new StringBuilder($"Hello {boat.Owner.FirstName},\n\nSorry, the boat park does not have a space for {boat.Name} at the moment.\n");
        if (boat.DeclineReason is not null) text.Append($"\nThe boat park manager says: {boat.DeclineReason}\n");
        text.Append(stage switch
        {
            JoinStage.BoatSpaceDeclined =>
                "\nYou can still join the club without a boat space, or cancel your application. Sign in to choose: " + $"{baseUrl}/#/home\n",
            JoinStage.Joined when invoice is not null =>
                $"\nYour membership invoice is now ready: {Money(invoice.Total)}. Sign in to see and pay it: {baseUrl}/#/me/invoices\n",
            JoinStage.AwaitingBoatSpace =>
                "\nYour membership invoice is issued once the boat park manager has decided on your other boats.\n",
            _ => ""
        });
        text.Append($"\nIf you have any questions, email the boat park manager at {mailer.BoatParkAddress}.");
        await TellAsync(boat.Owner.Email, $"Boat park request for {boat.Name} - Combs Sailing Club", text.ToString());
        return (null, 200);
    }

    /// <summary>
    /// The owner takes a boat away. One kept at the club is marked Removed and its spaces from this season on are released;
    /// there is no refund, and it is not charged at the next renewal. A request still waiting (or declined) is withdrawn
    /// and deleted. Saves and tells the boat park manager. Returns an error message, or null.
    /// </summary>
    public async Task<string?> RemoveAsync(Member owner, int boatId)
    {
        var boat = await db.Boats.FirstOrDefaultAsync(b => b.BoatId == boatId && b.OwnerMemberId == owner.MemberId && b.Status != BoatStatus.Removed);
        if (boat is null) return null;
        var today = Joining.Today;
        var wasWaiting = boat.Status == BoatStatus.Requested;
        var wasStored = boat.Status == BoatStatus.Stored;
        var released = new List<string>();

        if (boat.Status == BoatStatus.Stored)
        {
            var allocations = await db.StorageAllocations.Include(a => a.Space).Include(a => a.Season)
                .Where(a => a.BoatId == boat.BoatId && a.Season.EndsOn >= today).ToListAsync();
            released.AddRange(allocations.Select(a => $"{a.Space.Code} ({a.Season.Name})"));
            db.StorageAllocations.RemoveRange(allocations);
            boat.Status = BoatStatus.Removed;
            boat.RemovedOn = today;
        }
        else
        {
            if (await db.BoatStorageCharges.AnyAsync(c => c.BoatId == boat.BoatId) || await db.StorageAllocations.AnyAsync(a => a.BoatId == boat.BoatId))
                return "This boat has storage records, so the club needs to remove it. Please contact the boat park manager.";
            db.Boats.Remove(boat);
        }

        // An applicant withdrawing a boat: their application may now be decided either way.
        var application = await ApplicationAsync(owner.MemberId);
        if (application is not null) await SettleAsync(owner, application, await Joining.SeasonAsync(db));
        await db.SaveChangesAsync();

        if (wasStored || wasWaiting)
        {
            var who = $"{owner.FirstName} {owner.LastName}";
            var body = wasWaiting ? $"{who} has withdrawn their request for a space for {boat.Name}."
                : released.Count > 0 ? $"{who} has removed {boat.Name} from the boat park. These spaces are now free: {string.Join(", ", released)}."
                : $"{who} has removed {boat.Name}, which had no space allocated this season.";
            await TellAsync(mailer.BoatParkAddress, $"Boat removed: {boat.Name} ({who})", body);
        }
        return null;
    }

    /// <summary>Tells the boat park manager about new requests for a space.</summary>
    public async Task NotifyRequestAsync(Member owner, IReadOnlyList<Boat> boats, string? joiningAs, string? baseUrl)
    {
        var who = $"{owner.FirstName} {owner.LastName}";
        var text = new StringBuilder(joiningAs is null
            ? $"{who}, a member, has asked for a space in the boat park.\n\n"
            : $"{who} is applying to join the club ({joiningAs} membership) and has asked for a space in the boat park. " +
              "Their membership invoice is issued when you have decided on their request.\n\n");
        var types = await db.BoatTypes.AsNoTracking().ToDictionaryAsync(t => t.BoatTypeId, t => t.Name);
        foreach (var b in boats)
        {
            text.Append($"- {b.Name}");
            if (b.BoatTypeId is int t && types.TryGetValue(t, out var typeName)) text.Append($", {typeName}");
            if (b.BoatClass is not null) text.Append($", {b.BoatClass}");
            if (b.SailNumber is not null) text.Append($", sail number {b.SailNumber}");
            text.Append(b.InsuranceExpiresOn is { } d ? $". Insured with {b.InsurerName ?? "an insurer"} to {d.ToString("d MMM yyyy", Inv)}" : ". No insurance given");
            text.Append(".\n");
        }
        text.Append($"\nContact: {owner.Email ?? "no email"}{(owner.Phone is null ? "" : ", " + owner.Phone)}\n");
        text.Append($"\nAllocate a space or decline on the Boat park requests screen: {baseUrl}/#/boat-requests");
        await TellAsync(mailer.BoatParkAddress, $"Boat park request: {who}", text.ToString());
    }

    public Task TellBoatParkAsync(string subject, string body) => TellAsync(mailer.BoatParkAddress, subject, body);

    private async Task TellAsync(string? to, string subject, string body)
    {
        if (string.IsNullOrWhiteSpace(to)) return;
        try { await mailer.SendAsync(to, subject, body); }
        catch (Exception ex) { log.LogError(ex, "Could not send '{Subject}' to {To}", subject, to); }
    }
}
