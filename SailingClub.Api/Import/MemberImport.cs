using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;

namespace SailingClub.Api.Import;

/// <summary>
/// Importing members from a membermojo export (CSV): families, addresses, members, this season's memberships, boats and
/// keys. Run from the command line, never from the web app:
///
///   dotnet run --project SailingClub.Api -- import-members "C:\path\membership.csv"
///
/// Without --commit it only plans: it reads the file and the database, works out what it would create, and prints a report.
/// With --commit it prints the same report and then saves it all in one transaction. The report names rows by their row number in the file and their membermojo ID, never by name, so it
/// can be shared. The CSV holds personal data: keep it out of the repository.
/// </summary>
public static class MemberImport
{
    /// <summary>
    /// How a membermojo membership comes into the app: the membership type (FamilyType instead when the family has more than
    /// one person in the file), and the member flags it brings. Skip: the rows are not imported at all.
    /// </summary>
    sealed record Mapping(string? Type, string? FamilyType = null, bool Honorary = false, bool Toddbrook = false, bool Skip = false);

    // membermojo's membership names and this app's membership types. A name not listed is reported and its members get no
    // membership. Everyone in a family takes the lead member's membership, flags included.
    static readonly Dictionary<string, Mapping> TypeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sailing Individual"] = new("Sailing Adult"),
        ["Sailing Family"] = new("Sailing Family"),
        ["Sailing Retired"] = new("Sailing Retired"),
        ["Sailing Junior/Student"] = new("Sailing Junior"),
        ["Paddling Individual"] = new("Paddling Adult"),
        ["Paddling Family"] = new("Paddling Family"),
        ["Paddling Retired"] = new("Paddling retired"),
        ["Paddling Junior/Student"] = new("Paddling Junior/student"),
        ["Sailing Toddbrook"] = new("Sailing Adult", FamilyType: "Sailing Family", Toddbrook: true),
        ["Honorary"] = new("Sailing Adult", Honorary: true),
        ["Outport"] = new("Outport"),
        ["Life Outport"] = new("Outport", Honorary: true),
        ["Group"] = new(null, Skip: true),
    };
    const string DinghyBoatType = "Sailing dinghy";
    // Paddle craft stored at the club: the boat type from words in its description (first match wins).
    static readonly (string Pattern, string BoatType)[] CraftTypes =
    [
        (@"\b(sup|paddle ?board|paddle|board)\b", "Paddleboard"),
        (@"\bkayak", "Kayak"),
        (@"\b(canoe|canadian)\b", "Canoe"),
    ];

    public static async Task<int> RunAsync(IServiceProvider services, string csvPath, bool commit)
    {
        if (!File.Exists(csvPath)) { Console.Error.WriteLine($"File not found: {csvPath}"); return 2; }

        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClubDbContext>();
        var rows = MembermojoCsv.Read(csvPath);
        var plan = await PlanAsync(db, rows);
        var report = plan.Report(commit);
        Console.WriteLine(report);
        // Each run's report is also kept beside the CSV, e.g. membership-import-report-20261210-143000.txt (git ignores these).
        var reportPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(csvPath))!,
            $"{Path.GetFileNameWithoutExtension(csvPath)}-import-report-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        await File.WriteAllTextAsync(reportPath, $"File: {Path.GetFileName(csvPath)}\nRun: {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n\n{report}");
        if (commit)
        {
            string saved;
            try { saved = await CommitAsync(db, plan); }
            catch (Exception ex) { saved = "NOT SAVED: the import failed and nothing was changed. " + ex.GetBaseException().Message; }
            Console.WriteLine();
            Console.WriteLine(saved);
            await File.AppendAllTextAsync(reportPath, $"\n{saved}\n");
            if (saved.StartsWith("NOT SAVED")) { Console.WriteLine($"Report written to {reportPath}"); return 1; }
        }
        Console.WriteLine($"Report written to {reportPath}");
        return 0;
    }

    /// <summary>
    /// Saves the plan in one transaction. Memberships come in Active with no invoice (they were paid in membermojo), boats as
    /// Stored with no storage charge for this season, keys as handed over. A family with anyone already in the app is left out
    /// whole, so running it again creates nothing.
    /// </summary>
    static async Task<string> CommitAsync(ClubDbContext db, Plan plan)
    {
        var families = plan.Members.GroupBy(m => m.LeadId).Where(g => !g.Any(m => m.Existing)).ToList();
        var addresses = new Dictionary<string, Address>();
        var members = new Dictionary<string, Member>();
        int households = 0, memberships = 0;

        foreach (var family in families)
        {
            var lead = family.FirstOrDefault(m => m.MojoId == family.Key) ?? family.First();
            var isHousehold = family.Count() > 1 || (lead.Type?.IsHousehold ?? false);
            Household? household = null;
            if (isHousehold) { household = new Household { Name = $"{lead.LastName} family" }; households++; }

            // Families at the same street and postcode share one address row.
            Address? address = null;
            if (lead.AddressKey != "|" && !addresses.TryGetValue(lead.AddressKey, out address))
            {
                address = new Address
                {
                    Line1 = Trim(lead.Line1 ?? "", 150), Line2 = Cut(lead.Line2, 150), City = Cut(lead.City, 80),
                    Postcode = Cut(lead.Postcode?.ToUpperInvariant(), 12),
                };
                addresses[lead.AddressKey] = address;
            }

            foreach (var p in family)
            {
                var isLead = ReferenceEquals(p, lead);
                var member = new Member
                {
                    FirstName = Trim(p.FirstName, 80), LastName = Trim(p.LastName, 80), Email = p.Email, Phone = p.Phone,
                    DateOfBirth = p.DateOfBirth, Gender = p.Gender, JoinedOn = p.JoinedOn, Status = MemberStatus.Active,
                    Household = household, Address = address, IsBillingContact = household is not null && isLead,
                    // Honorary is for an individual membership only; Toddbrook for their own, or the family's when they lead it.
                    IsHonorary = p.Honorary && !(p.Type?.IsHousehold ?? false),
                    IsToddbrook = p.Toddbrook && (household is null || isLead),
                };
                if (p.Type is not null && p.Season is not null)
                {
                    member.Memberships.Add(new Membership
                    {
                        SeasonId = p.Season.SeasonId, MembershipTypeId = p.Type.MembershipTypeId, Status = MembershipStatus.Active
                    });
                    memberships++;
                }
                db.Members.Add(member);
                members[p.MojoId] = member;
            }
        }

        var boats = 0;
        foreach (var b in plan.Boats)
        {
            if (!members.TryGetValue(b.MojoId, out var owner)) continue;
            db.Boats.Add(new Boat
            {
                Owner = owner, Name = Trim(b.Name, 80), SailNumber = b.SailNumber, BoatClass = Cut(b.BoatClass, 60),
                BoatTypeId = b.Type?.BoatTypeId, InsurerName = Cut(b.Insurer, 80), InsurancePolicyNumber = Cut(b.Policy, 40),
                InsuranceExpiresOn = b.InsuranceExpiresOn, Status = BoatStatus.Stored,
            });
            boats++;
        }

        var keys = 0;
        foreach (var k in plan.Keys)
        {
            if (!members.TryGetValue(k.MojoId, out var holder)) continue;
            db.KeyRequests.Add(new KeyRequest
            {
                Member = holder, Deposit = k.Deposit ?? 0m, Status = KeyStatus.HandedOver, OrderedOn = k.HandedOverOn,
                HandedOverOn = k.HandedOverOn,
                Notes = k.Deposit is null ? "Imported from membermojo, which had no deposit amount." : "Imported from membermojo.",
            });
            keys++;
        }

        await db.SaveChangesAsync();   // one SaveChanges is one transaction: all of it is saved, or none

        var leftOut = plan.Members.Count(m => !members.ContainsKey(m.MojoId));
        return $"SAVED: {members.Count} members, {households} families, {addresses.Count} addresses, {memberships} memberships, " +
               $"{boats} boats, {keys} keys. Left out because they or their family are already in the app: {leftOut}.";
    }

    // ---- The plan: what would be created, and what needs looking at.

    public sealed record PlannedMember(int Row, string MojoId, string LeadId, string FirstName, string LastName, string? Email,
        string? Phone, DateOnly? DateOfBirth, Gender? Gender, DateOnly JoinedOn, string MojoType, MembershipType? Type,
        Season? Season, string AddressKey, bool Existing, bool Honorary, bool Toddbrook,
        string? Line1, string? Line2, string? City, string? Postcode);
    public sealed record PlannedBoat(int Row, string MojoId, string Name, string? SailNumber, string? BoatClass, BoatType? Type,
        string? Insurer, string? Policy, DateOnly? InsuranceExpiresOn);
    public sealed record PlannedKey(int Row, string MojoId, decimal? Deposit, DateOnly HandedOverOn);

    public sealed class Plan
    {
        public int Records, Skipped;
        public List<PlannedMember> Members = [];
        public List<PlannedBoat> Boats = [];
        public List<PlannedKey> Keys = [];
        public int Families, Addresses;
        public Dictionary<string, int> TypeCounts = new();
        public SortedDictionary<string, List<string>> Issues = new();   // issue → rows (as "row 12 (#3456)")
        public List<string> Notes = [];

        public void Flag(string issue, int row, string mojoId)
        {
            if (!Issues.TryGetValue(issue, out var list)) Issues[issue] = list = [];
            list.Add($"{row} (#{mojoId})");
        }

        public string Report(bool commit = false)
        {
            var s = new StringBuilder();
            var create = Members.Where(m => !m.Existing).ToList();
            s.AppendLine(commit ? "MEMBER IMPORT: SAVING" : "MEMBER IMPORT: DRY RUN (nothing has been saved)");
            s.AppendLine();
            s.AppendLine($"Records in the file:            {Records}");
            s.AppendLine($"  Group memberships (skipped):  {Skipped}");
            s.AppendLine($"Members to create:              {create.Count}");
            s.AppendLine($"  already in the app (skipped): {Members.Count - create.Count}");
            s.AppendLine($"  honorary:                     {create.Count(m => m.Honorary)}  (renew their own membership free)");
            s.AppendLine($"  Toddbrook:                    {create.Count(m => m.Toddbrook)}  (renew free)");
            s.AppendLine($"Families (households):          {Families}");
            s.AppendLine($"Addresses:                      {Addresses}");
            s.AppendLine($"Memberships to create:          {create.Count(m => m.Type is not null && m.Season is not null)}");
            foreach (var (k, n) in TypeCounts.OrderByDescending(x => x.Value)) s.AppendLine($"  {n,4}  {k}");
            s.AppendLine($"Boats to create:                {Boats.Count}  (dinghies and paddle craft stored at the club)");
            s.AppendLine($"  with an insurance expiry date: {Boats.Count(b => b.InsuranceExpiresOn is not null)}");
            s.AppendLine($"Keys (handed over) to create:   {Keys.Count}");
            s.AppendLine($"Logins to create:               0  (invitations are a separate step)");
            s.AppendLine();
            foreach (var n in Notes) s.AppendLine("Note: " + n);
            if (Notes.Count > 0) s.AppendLine();
            s.AppendLine("TO CHECK (row number in the file, membermojo ID)");
            foreach (var (issue, list) in Issues)
            {
                s.AppendLine();
                s.AppendLine($"{issue}: {list.Count}");
                // A row with several boats is listed once, with a count.
                s.AppendLine("  " + string.Join(", ", list.GroupBy(x => x).Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key)));
            }
            return s.ToString();
        }
    }

    public static async Task<Plan> PlanAsync(ClubDbContext db, List<MembermojoCsv.Record> rows)
    {
        var plan = new Plan { Records = rows.Count };
        var types = await db.MembershipTypes.AsNoTracking().ToListAsync();
        var boatTypes = await db.BoatTypes.AsNoTracking().ToListAsync();
        var seasons = await db.Seasons.AsNoTracking().OrderBy(x => x.StartsOn).ToListAsync();
        var existing = await db.Members.AsNoTracking()
            .Select(m => new { m.FirstName, m.LastName, m.Email, m.DateOfBirth }).ToListAsync();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var current = seasons.FirstOrDefault(x => x.StartsOn <= today && x.EndsOn >= today);
        if (current is null) plan.Notes.Add($"There is no season covering today ({today:yyyy-MM-dd}): create it on Renewals first.");

        MembershipType? AppType(string? name) =>
            name is null ? null : types.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        foreach (var (mojo, map) in TypeMap)
            foreach (var name in new[] { map.Type, map.FamilyType }.OfType<string>())
                if (AppType(name) is null)
                    plan.Notes.Add($"\"{mojo}\" is mapped to \"{name}\", which is not a membership type in this database.");
        var dinghyType = boatTypes.FirstOrDefault(t => string.Equals(t.Name, DinghyBoatType, StringComparison.OrdinalIgnoreCase));
        if (dinghyType is null) plan.Notes.Add($"There is no boat type \"{DinghyBoatType}\" for dinghies.");

        // Everyone in a family has their lead's address and membership.
        var byId = rows.ToDictionary(r => r["membermojo ID"]);
        Mapping? MapOf(MembermojoCsv.Record r) => TypeMap.GetValueOrDefault(r["Membership"]);
        MembermojoCsv.Record LeadOf(MembermojoCsv.Record r) => byId.GetValueOrDefault(r["Lead membermojo ID"]) ?? r;

        // Group memberships are not imported: their rows, and anyone whose family lead holds one, are left out entirely.
        var skipped = rows.Where(r => MapOf(LeadOf(r))?.Skip == true).ToList();
        plan.Skipped = skipped.Count;
        rows = rows.Except(skipped).ToList();
        var familySize = rows.GroupBy(r => LeadOf(r)["membermojo ID"]).ToDictionary(g => g.Key, g => g.Count());
        var emailCount = rows.Select(r => r["Email"].ToLowerInvariant()).Where(e => e != "")
            .GroupBy(e => e).ToDictionary(g => g.Key, g => g.Count());

        foreach (var r in rows)
        {
            var id = r["membermojo ID"];
            var leadId = r["Lead membermojo ID"];
            if (!byId.TryGetValue(leadId, out var lead)) { plan.Flag("Lead member not in the file (imported on their own)", r.Row, id); lead = r; leadId = id; }
            var first = r["First name"]; var last = r["Last name"];
            var email = Blank(r["Email"]);
            var dob = Date(r["Date of birth"]);
            var gender = r["Gender"] switch { "Male" => Gender.Male, "Female" => Gender.Female, _ => (Gender?)null };
            if (gender is null) plan.Flag("No gender", r.Row, id);
            var joined = Date(r["Member since"]) ?? Date(r["Renewed on"]);
            if (Date(r["Member since"]) is null) plan.Flag("No \"Member since\" date (joined date taken from \"Renewed on\")", r.Row, id);
            if (joined is null) { joined = today; plan.Flag("No joined date at all (today used)", r.Row, id); }
            var phone = Phone(r["Mobile number"]) ?? Phone(r["Landline number"]);

            var mojoType = lead["Membership"];
            var map = MapOf(lead);
            var inFamily = familySize.GetValueOrDefault(leadId) > 1;
            var type = map is null ? null : AppType(inFamily && map.FamilyType is not null ? map.FamilyType : map.Type);
            if (type is null) plan.Flag($"Membership \"{mojoType}\" not mapped to a type in the app (no membership)", r.Row, id);
            bool honorary = map?.Honorary == true, toddbrook = map?.Toddbrook == true;

            // The season the membership is for: membermojo's expiry date is the end of a season. Membermojo uses 31 January (the end
            // of the grace month), which is the year that ended on 31 December before it.
            Season? season = null;
            var expires = Date(r["Expires on"]);
            if (expires is null) plan.Flag("No expiry date (no membership created)", r.Row, id);
            else
            {
                season = seasons.FirstOrDefault(x => x.EndsOn == expires)
                    ?? (expires.Value is { Month: 1, Day: 31 } ? seasons.FirstOrDefault(x => x.EndsOn == expires.Value.AddMonths(-1)) : null);
                if (season is null && current is not null && expires > current.EndsOn)
                {
                    season = current;
                    plan.Flag($"Paid beyond this season (to {expires:yyyy-MM-dd}): only this season's membership is created", r.Row, id);
                }
                else if (season is null) plan.Flag($"No season ending {expires:yyyy-MM-dd} (no membership created)", r.Row, id);
            }
            if (type is not null && season is not null && dob is DateOnly d)
            {
                if (!type.AgeFits(d, season.StartsOn, season.StartsOn))
                    plan.Flag($"Age on {MembershipType.AgeDay(season.StartsOn):d MMM yyyy} outside the type's age limits", r.Row, id);
            }
            if (r["Membership Category"] == "Junior" && dob is DateOnly jd && AgeOn(jd, today) >= 18) plan.Flag("Category Junior but aged 18 or over", r.Row, id);
            if (r["Membership Category"] is "Junior" or "Student" && dob is null) plan.Flag("Junior or student with no date of birth", r.Row, id);

            if (email is null) plan.Flag("No email address (cannot have a login)", r.Row, id);
            else if (emailCount[email.ToLowerInvariant()] > 1 && leadId != id && string.Equals(email, Blank(lead["Email"]), StringComparison.OrdinalIgnoreCase))
                plan.Flag("Same email as their family's lead (only the lead can have a login with it)", r.Row, id);
            else if (emailCount[email.ToLowerInvariant()] > 1 && leadId == id)
            { /* the lead keeps it */ }
            else if (emailCount[email.ToLowerInvariant()] > 1) plan.Flag("Email also used by someone outside their family", r.Row, id);

            var already = existing.Any(m =>
                (email is not null && string.Equals(m.Email, email, StringComparison.OrdinalIgnoreCase) && string.Equals(m.FirstName, first, StringComparison.OrdinalIgnoreCase)) ||
                (dob is not null && m.DateOfBirth == dob && string.Equals(m.FirstName, first, StringComparison.OrdinalIgnoreCase) && string.Equals(m.LastName, last, StringComparison.OrdinalIgnoreCase)) ||
                // With no email or date of birth to go on, the same name with neither is taken as the same person.
                (email is null && dob is null && m.Email is null && m.DateOfBirth is null &&
                 string.Equals(m.FirstName, first, StringComparison.OrdinalIgnoreCase) && string.Equals(m.LastName, last, StringComparison.OrdinalIgnoreCase)));
            if (already) plan.Flag("Already in the app (would be skipped)", r.Row, id);

            var addressKey = (lead["House name/number and street"] + "|" + lead["Postcode"]).ToUpperInvariant().Replace(" ", "");
            if (addressKey == "|") plan.Flag("No address", r.Row, id);

            plan.Members.Add(new PlannedMember(r.Row, id, leadId, first, last, email, phone, dob, gender, joined.Value, mojoType, type,
                season, addressKey, already, honorary, toddbrook,
                Blank(lead["House name/number and street"]), Blank(lead["Village"]), Blank(lead["Town"]), Blank(lead["Postcode"])));
            if (!already && type is not null && season is not null)
                plan.TypeCounts[$"{mojoType} -> {type.Name}"] = plan.TypeCounts.GetValueOrDefault($"{mojoType} -> {type.Name}") + 1;
            if (already) continue;

            // Dinghies: all kept at the club.
            for (var n = 1; n <= 4; n++)
            {
                var text = r[$"Dinghy {n} Class and Sail Number"];
                if (text == "") continue;
                var (cls, sail) = ClassAndSail(text);
                if (sail is null) plan.Flag("Dinghy class and sail number could not be split (kept as the class)", r.Row, id);
                var ins = Insurance(r[$"Dinghy {n} Insurance Company and Policy Number and Expiry Date"]);
                if (ins.Expires is null) plan.Flag("Boat insurance with no readable expiry date", r.Row, id);
                plan.Boats.Add(new PlannedBoat(r.Row, id, sail is null ? cls : $"{cls} {sail}", sail, cls, dinghyType, ins.Insurer, ins.Policy, ins.Expires));
            }
            // Paddle craft: only those stored at the club are boats in this app.
            string[] store = ["Do you want to store your rigid craft at the club?", "Do you want to store your 2nd rigid craft at the club?",
                              "Do you want to store your 3rd rigid craft at the club?", "Do you want to store your 4th rigid craft at the club?"];
            for (var n = 1; n <= 4; n++)
            {
                var text = r[$"Craft {n} Description"];
                if (text == "") continue;
                if (!string.Equals(r[store[n - 1]], "yes", StringComparison.OrdinalIgnoreCase))
                { plan.Flag("Paddle craft not stored at the club (not imported)", r.Row, id); continue; }
                var typeName = CraftTypes.FirstOrDefault(c => Regex.IsMatch(text, c.Pattern, RegexOptions.IgnoreCase)).BoatType;
                var bt = boatTypes.FirstOrDefault(t => string.Equals(t.Name, typeName, StringComparison.OrdinalIgnoreCase));
                if (bt is null) plan.Flag("Stored paddle craft of unknown type (no boat type)", r.Row, id);
                var ins = Insurance(r[$"Craft {n} Insurance Company and Policy Number and Expiry Date"]);
                if (ins.Expires is null) plan.Flag("Boat insurance with no readable expiry date", r.Row, id);
                plan.Boats.Add(new PlannedBoat(r.Row, id, Trim(text, 80), null, null, bt, ins.Insurer, ins.Policy, ins.Expires));
            }

            // Keys: a key issue date means they hold one.
            if (Date(r["Key Issue Date"]) is not null && Date(r["Key Return Date"]) is not null)
                plan.Flag("Key issued and since returned (no key created)", r.Row, id);
            else if (Date(r["Key Issue Date"]) is DateOnly issued)
            {
                var deposit = Money(r["Keys Deposit \u00a3"]);
                if (deposit is null) plan.Flag("Key held with no deposit amount", r.Row, id);
                plan.Keys.Add(new PlannedKey(r.Row, id, deposit, issued));
            }
            else if (r["Key Deposit"] == "Yes") plan.Flag("Key deposit ticked but no key issue date (no key created)", r.Row, id);

            // Not imported yet: kept here so nothing is lost without anyone knowing.
            if (r["Donation"] == "yes") plan.Flag("Donation this season (not imported: decide how)", r.Row, id);
            if (r.Values.Where((v, i) => r.Header[i].StartsWith("Fees ")).Any(v => v.Contains("Work Part", StringComparison.OrdinalIgnoreCase)))
                plan.Flag("Work-party discount this season (not imported)", r.Row, id);
            if (r["Site role"] != "Member") plan.Flag($"membermojo role \"{r["Site role"]}\" (no login or role created)", r.Row, id);
            if (r["Parent/Guardian's First Name"] != "") plan.Flag("Parent/guardian named (not imported: no field)", r.Row, id);
        }

        var created = plan.Members.Where(m => !m.Existing).ToList();
        plan.Families = created.GroupBy(m => m.LeadId).Count(g => g.Count() > 1 || (g.First().Type?.IsHousehold ?? false));
        plan.Addresses = created.Select(m => m.AddressKey).Where(k => k != "|").Distinct().Count();
        plan.Notes.Add("Not imported (no place in the app yet): directory and photo consents, Paddle UK / CRT licence, powerboat " +
                       "qualifications, skills, second email address, key information text.");
        return plan;
    }

    // ---- Reading the values

    static string? Blank(string v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    static string Trim(string v, int max) => v.Length <= max ? v : v[..max];
    static string? Cut(string? v, int max) => v is null ? null : Trim(v, max);
    static DateOnly? Date(string v) =>
        DateOnly.TryParseExact(v.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    static decimal? Money(string v) =>
        decimal.TryParse(v.Replace("\u00a3", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? m : null;
    static int AgeOn(DateOnly dob, DateOnly on) => on.Year - dob.Year - (on < dob.AddYears(on.Year - dob.Year) ? 1 : 0);

    // membermojo writes phone numbers as "M:07700 900123" or "L:01298 ...".
    static string? Phone(string v)
    {
        var p = Regex.Replace(v, @"^\s*[A-Za-z]+\s*:\s*", "").Trim();
        return p == "" ? null : Trim(Regex.Replace(p, @"\s+", " "), 30);
    }

    // "Byte 1234", "RS Aero 7 3456": the class, then the sail number at the end.
    static (string Class, string? Sail) ClassAndSail(string v)
    {
        var m = Regex.Match(v.Trim(), @"^(?<cls>.*\D)\s*(?<sail>\d{2,6})\.?$");
        return m.Success ? (m.Groups["cls"].Value.Trim(' ', ',', '-', '.'), m.Groups["sail"].Value) : (v.Trim(), null);
    }

    // Free text such as "Navigators & General NG12345 01/03/2026": the insurer, a policy number (a word with digits in it)
    // and an expiry date, when they can be found.
    static (string? Insurer, string? Policy, DateOnly? Expires) Insurance(string v)
    {
        v = v.Trim();
        if (v == "") return (null, null, null);
        DateOnly? expires = null;
        var dm = Regex.Match(v, @"\b(?<d>\d{1,2})[/.\-](?<m>\d{1,2})[/.\-](?<y>\d{2}|\d{4})\b");
        if (dm.Success)
        {
            var y = int.Parse(dm.Groups["y"].Value); if (y < 100) y += 2000;
            try { expires = new DateOnly(y, int.Parse(dm.Groups["m"].Value), int.Parse(dm.Groups["d"].Value)); } catch (ArgumentOutOfRangeException) { }
            v = v.Remove(dm.Index, dm.Length);
        }
        else if (Regex.Match(v, @"\b\d{4}-\d{2}-\d{2}\b") is { Success: true } im && DateOnly.TryParse(im.Value, CultureInfo.InvariantCulture, out var iso))
        { expires = iso; v = v.Remove(im.Index, im.Length); }
        v = Regex.Replace(v, @"\b(expiry|expires|exp|policy|no\.?|number|renewal)\b", " ", RegexOptions.IgnoreCase);
        var pm = Regex.Match(v, @"[A-Za-z]*\d[\w\-/]*");
        string? policy = pm.Success ? pm.Value : null;
        var insurer = (pm.Success ? v[..pm.Index] : v).Trim(' ', ',', '-', ':', ';');
        return (insurer == "" ? null : Trim(insurer, 100), policy is null ? null : Trim(policy, 50), expires);
    }
}

/// <summary>Reads a membermojo CSV export (Windows-1252, quoted fields) into records looked up by column name.</summary>
public static class MembermojoCsv
{
    public sealed record Record(int Row, string[] Header, string[] Values)
    {
        /// <summary>The trimmed value in the first column with this name.</summary>
        public string this[string column]
        {
            get
            {
                var i = Array.IndexOf(Header, column);
                if (i < 0) throw new InvalidOperationException($"The file has no column \"{column}\". Is it a membermojo member export?");
                return i < Values.Length ? Values[i].Trim() : "";
            }
        }
    }

    public static List<Record> Read(string path)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var text = File.ReadAllText(path, Encoding.GetEncoding(1252));
        var rows = Parse(text);
        if (rows.Count == 0) return [];
        var header = rows[0];
        // Row numbers as a spreadsheet shows them: the header is row 1.
        return rows.Skip(1).Select((v, i) => new Record(i + 2, header, v)).ToList();
    }

    static List<string[]> Parse(string s)
    {
        var rows = new List<string[]>(); var row = new List<string>(); var f = new StringBuilder(); var quoted = false;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (quoted)
            {
                if (c != '"') f.Append(c);
                else if (i + 1 < s.Length && s[i + 1] == '"') { f.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(f.ToString()); f.Clear(); }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < s.Length && s[i + 1] == '\n') i++;
                row.Add(f.ToString()); f.Clear();
                if (row.Any(x => x.Trim() != "")) rows.Add([.. row]);
                row.Clear();
            }
            else f.Append(c);
        }
        if (f.Length > 0 || row.Count > 0) { row.Add(f.ToString()); if (row.Any(x => x.Trim() != "")) rows.Add([.. row]); }
        return rows;
    }
}
