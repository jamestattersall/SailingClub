using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SailingClub.Domain;
namespace SailingClub.Infrastructure;

public static class Seeder
{
    public static async Task RunAsync(IServiceProvider sp, IConfiguration cfg, bool demoData, string? webRoot = null)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClubDbContext>();
                
        await db.Database.MigrateAsync();

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var r in new[] { "Admin", "Treasurer", "Secretary", "Member" })
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var email = cfg["SeedAdmin:Email"]; var pw = cfg["SeedAdmin:Password"];
        if (!string.IsNullOrEmpty(email) && !string.IsNullOrEmpty(pw) && await users.FindByEmailAsync(email) is null)
        {
            var u = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            if ((await users.CreateAsync(u, pw)).Succeeded) await users.AddToRoleAsync(u, "Admin");
        }

        if (!await db.MembershipTypes.AnyAsync())
            db.MembershipTypes.AddRange(
                new MembershipType { Name = "Full", AnnualFee = 240m },
                new MembershipType { Name = "Family", AnnualFee = 380m, IsHousehold = true },
                new MembershipType { Name = "Junior", AnnualFee = 60m, MaxAge = 17 },
                new MembershipType { Name = "Social", AnnualFee = 80m });
        if (!await db.Seasons.AnyAsync())
        {
            // Membership years run 1 January to 31 December (the constitution). Seed the one we are in now.
            var (startsOn, endsOn, name) = MembershipYear.For(DateTime.Today.Year);
            db.Seasons.Add(new Season { Name = name, StartsOn = startsOn, EndsOn = endsOn, RenewalOpensOn = startsOn.AddMonths(-2) });
        }
        // Placeholder fees: the treasurer sets the real ones on the Boat types screen.
        if (!await db.BoatTypes.AnyAsync())
            db.BoatTypes.AddRange(
                new BoatType { Name = "Sailing dinghy", AnnualStorageFee = 55m },
                new BoatType { Name = "Paddleboard", AnnualStorageFee = 25m },
                new BoatType { Name = "Kayak", AnnualStorageFee = 30m },
                new BoatType { Name = "Canoe", AnnualStorageFee = 30m },
                new BoatType { Name = "Scull", AnnualStorageFee = 80m });
        await db.SaveChangesAsync();

        if (demoData && !await db.Members.AnyAsync())
        {
            var season = await db.Seasons.FirstAsync();
            var full = await db.MembershipTypes.FirstAsync(t => t.Name == "Full");
            var today = DateOnly.FromDateTime(DateTime.Today);
            Member Make(string f, string l, string e) => new()
            {
                FirstName = f, LastName = l, Email = e, JoinedOn = today.AddYears(-3),
                Memberships = [new Membership { Season = season, MembershipType = full, Status = MembershipStatus.Active }]
            };
            var a = Make("Morwenna", "Trevithick", "morwenna@example.org");
            var b = Make("Callum", "Ainsley", "callum@example.org");
            var c = Make("Priya", "Raman", "priya@example.org");
            db.Members.AddRange(a, b, c);
            db.Invoices.AddRange(
                new Invoice { Member = a, SeasonId = season.SeasonId, IssuedOn = today.AddDays(-60), DueOn = today.AddDays(-30), Status = InvoiceStatus.Issued,
                              Lines = [new() { Description = "Full membership 2027", Amount = 240m }] },
                new Invoice { Member = b, SeasonId = season.SeasonId, IssuedOn = today.AddDays(-5), DueOn = today.AddDays(25), Status = InvoiceStatus.Issued,
                              Lines = [new() { Description = "Full membership 2027", Amount = 240m }, new() { Description = "Dinghy park space D12", Amount = 55m }] });
            await db.SaveChangesAsync();
        }

        if (demoData && !await db.Households.AnyAsync())
        {
            var callum = await db.Members.Include(m => m.Memberships).FirstOrDefaultAsync(m => m.Email == "callum@example.org");
            if (callum is not null)
            {
                var family = await db.MembershipTypes.FirstAsync(t => t.Name == "Family");
                var season = await db.Seasons.OrderBy(s => s.StartsOn).FirstAsync();
                var hh = new Household { Name = "Ainsley family" };
                callum.Household = hh; callum.IsBillingContact = true;
                foreach (var ms in callum.Memberships.Where(x => x.SeasonId == season.SeasonId)) ms.MembershipTypeId = family.MembershipTypeId;
                Member Relative(string first, DateOnly dob) => new()
                {
                    FirstName = first, LastName = "Ainsley", JoinedOn = DateOnly.FromDateTime(DateTime.Today).AddYears(-3),
                    DateOfBirth = dob, Household = hh,
                    Memberships = [new Membership { Season = season, MembershipType = family, Status = MembershipStatus.Active }]
                };
                db.Members.AddRange(Relative("Rowan", new(1985, 3, 2)), Relative("Isla", new(2014, 5, 1)));
                await db.SaveChangesAsync();
            }
        }

        if (demoData && !await db.Addresses.AnyAsync())
        {
            var home = new Address { Line1 = "14 Harbour View", City = "Seaford", Postcode = "ZZ1 1AA" };
            var flat = new Address { Line1 = "Flat 3, 8 Quay Street", City = "Seaford", Postcode = "ZZ1 2BB" };
            foreach (var m in await db.Members.ToListAsync())
            {
                if (m.LastName == "Ainsley") m.Address = home;                                   // the whole family
                else if (m.Email is "morwenna@example.org" or "priya@example.org") m.Address = flat; // two individuals sharing
            }
            await db.SaveChangesAsync();
        }

        if (!await db.DiscountCategories.AnyAsync())
        {
            db.DiscountCategories.AddRange(
                new DiscountCategory { Name = "Work party: 1 attended", Kind = DiscountKind.Fixed, Amount = 20m },
                new DiscountCategory { Name = "Work party: 2 attended", Kind = DiscountKind.Fixed, Amount = 40m });
            await db.SaveChangesAsync();
        }

        if (!await db.Qualifications.AnyAsync())
        {
            // The list the club started with. The Admin changes it on the Qualifications screen.
            db.Qualifications.AddRange(
                new Qualification { Name = "RYA Powerboat Level 2" },
                new Qualification { Name = "First Aid" },
                new Qualification { Name = "Can run races as OOD" },
                new Qualification { Name = "Sailing Instructor" },
                new Qualification { Name = "Paddle Sports Instructor" },
                new Qualification { Name = "SUP Instructor" });
            await db.SaveChangesAsync();
        }

        if (demoData && !await db.StorageSpaces.AnyAsync())
        {
            for (var n = 1; n <= 12; n++) db.StorageSpaces.Add(new StorageSpace { Code = $"D{n}", Area = "Dinghy park" });
            for (var n = 1; n <= 4; n++) db.StorageSpaces.Add(new StorageSpace { Code = $"B{n}", Area = "Boat store" });
            var owner = await db.Members.FirstOrDefaultAsync(m => m.Email == "callum@example.org");
            if (owner is not null)
                db.Boats.Add(new Boat { Owner = owner, Name = "Kittiwake", SailNumber = "4521", BoatClass = "Wayfarer",
                                        BoatType = await db.BoatTypes.FirstAsync(t => t.Name == "Sailing dinghy"),
                                        InsurerName = "Demo Marine Insurance", InsurancePolicyNumber = "DM-12345",
                                        InsuranceExpiresOn = DateOnly.FromDateTime(DateTime.Today).AddMonths(5) });
            await db.SaveChangesAsync();
        }

        if (!await db.EventTypes.AnyAsync())
        {
            // Starting event types and their usual duties. The club edits these to suit.
            db.EventTypes.AddRange(
                new EventType { Name = "Club race day", Description = "Sunday and Saturday club racing", DefaultDuties =
                    [new() { Role = "Officer of the day", RequiredCount = 1 }, new() { Role = "Safety boat", RequiredCount = 2 }, new() { Role = "Galley", RequiredCount = 1 }] },
                new EventType { Name = "Work party", Description = "Maintenance and clean-up", DefaultDuties =
                    [new() { Role = "Work party lead", RequiredCount = 1 }, new() { Role = "Volunteers", RequiredCount = 6 }] },
                new EventType { Name = "Social event", Description = "Club socials and dinners", DefaultDuties =
                    [new() { Role = "Bar", RequiredCount = 2 }, new() { Role = "Catering", RequiredCount = 2 }] },
                new EventType { Name = "Training", Description = "Courses and coaching", DefaultDuties =
                    [new() { Role = "Instructor", RequiredCount = 2 }, new() { Role = "Safety boat", RequiredCount = 1 }] });
            await db.SaveChangesAsync();
        }

        if (!await db.SiteMenuItems.AnyAsync(i => i.Placement != MenuPlacement.Office))
        {
            // The public menu as it was when menus became editable: links to the club's existing website. Admins change it
            // on the Website menus screen. (If every item is deleted, this comes back on the next start.)
            const string site = "https://www.combssailingclub.co.uk";
            SiteMenuItem Link(string label, string path, int order) =>
                new() { Label = label, Kind = MenuItemKind.Url, Url = path.StartsWith('#') ? path : site + path, SortOrder = order };
            SiteMenuItem Menu(string label, int order, params SiteMenuItem[] children) =>
                new() { Label = label, Kind = MenuItemKind.None, SortOrder = order, Children = [.. children] };

            db.SiteMenuItems.AddRange(
                Menu("Club", 1,
                    Link("History", "/history/", 1), Link("Constitution", "/constitution/", 2),
                    Link("Bye Laws", "/constitution#byelaws", 3), Link("Boat park rules", "/constitution#boatparkrules", 4),
                    Link("General Purposes committee", "/general-purposes-gp-committee-members/", 5),
                    Link("Sailing committee", "/sailing-committee/", 6), Link("Join the club", "#/signup", 7)),
                Menu("Sailing", 2,
                    Link("Learn to sail", "/learn-to-sail/", 1), Link("Sailing instructions", "/sailing-instructions/", 2),
                    Link("Rules supplement 2015", "/rules-supplement-2015/", 3), Link("Duties", "/duties/", 4), Link("Results", "/results-2/", 5)),
                Menu("Paddling & Swimming", 3,
                    Link("Paddling committee", "/paddling-committee/", 1), Link("Paddling and swimming FAQs", "/paddling-and-swimming-faqs/", 2),
                    Link("Club paddleboards", "/club-paddleboards/", 3)),
                Link("Contact us", "/contact-us/", 4),
                // Not in any menu (hidden), but its text is the home page's welcome.
                new SiteMenuItem
                {
                    Label = "Welcome", Placement = MenuPlacement.Left, SortOrder = 1, IsVisible = false, Kind = MenuItemKind.Page,
                    ShowOnHomePage = true,
                    Content = "# Welcome to Combs Sailing Club\n\nSailing, paddling and swimming at Combs Reservoir in the High Peak.\n\n" +
                              "Members can [sign in](#/login) to see their details, boats, invoices and duties, or [join online](#/signup)."
                });
            await db.SaveChangesAsync();
        }

        if (!await db.SiteMenuItems.AnyAsync(i => i.Placement != MenuPlacement.Office && i.Url == "#/forecast"))
        {
            // The forecast page's menu item, at the bottom of the left toolbar; also added to sites set up before the page existed.
            // (If it is deleted, it comes back on the next start: hide it instead on the Website menus screen.)
            var lastOrder = await db.SiteMenuItems.Where(i => i.ParentId == null && i.Placement == MenuPlacement.Left)
                .MaxAsync(i => (int?)i.SortOrder) ?? 0;
            db.SiteMenuItems.Add(new SiteMenuItem
            {
                Label = "7-day forecast", Placement = MenuPlacement.Left, SortOrder = lastOrder + 1, Kind = MenuItemKind.Url, Url = "#/forecast"
            });
            await db.SaveChangesAsync();
        }

        if (!await db.SiteMenuItems.AnyAsync(i => i.ParentId == null && i.Placement == MenuPlacement.Office))
        {
            // The club office side panel menu, grouped. Admins change it on the Website menus screen (Club office menu).
            // Each item shows only to staff whose role can open its page. (If every item is deleted, this comes back on the next start.)
            SiteMenuItem Page(string label, string path, int order) =>
                new() { Label = label, Kind = MenuItemKind.Url, Url = path, SortOrder = order, Placement = MenuPlacement.Office };
            SiteMenuItem Group(string label, int order, params SiteMenuItem[] children) =>
                new() { Label = label, Kind = MenuItemKind.None, SortOrder = order, Placement = MenuPlacement.Office, Children = [.. children] };

            db.SiteMenuItems.AddRange(
                Group("Membership", 1,
                    Page("Membership types", "#/membership-types", 1), Page("Members", "#/members", 2), Page("Families", "#/households", 3),
                    Page("Qualifications", "#/qualifications", 4), Page("Groups", "#/groups", 5)),
                Group("Site layout", 2,
                    Page("Articles", "#/website/articles", 1), Page("Website menus", "#/website", 2),
                    Page("Home page pictures", "#/website/pictures", 3), Page("Membership information", "#/website/join", 4)),
                Group("Events", 3,
                    Page("Calendar", "#/duties", 1), Page("Event types", "#/event-types", 2)),
                Group("Boats", 4,
                    Page("Boats", "#/boats", 1), Page("Boat types", "#/boat-types", 2), Page("Storage", "#/storage", 3),
                    Page("Boat park requests", "#/boat-requests", 4), Page("Boat park map", "#/office/boat-park", 5)),
                Page("Keys", "#/keys", 5),
                Group("Accounting", 6,
                    Page("Invoices", "#/invoices", 1), Page("Discounts", "#/discounts", 2), Page("Renewals", "#/renewals", 3),
                    Page("Donations", "#/donations", 4)));
            await db.SaveChangesAsync();
        }

        if (webRoot is not null && !await db.CarouselImages.AnyAsync())
        {
            // The home page pictures the site started with. Admins change them on the Home page pictures screen.
            // (As with the menus, if every picture is deleted these come back on the next start.)
            (string File, string Description)[] start =
            [
                ("sail-race.jpg", "Dinghies racing on Combs Reservoir, with the hills behind"),
                ("single sailor.jpg", "A sailor standing in a single-handed dinghy on the reservoir"),
                ("haloween paddle.jpeg", "Paddleboarders and canoeists on the reservoir on a sunny autumn day")
            ];
            var order = 0;
            foreach (var (file, description) in start)
            {
                var path = Path.Combine(webRoot, "img", file);
                if (!File.Exists(path)) continue;
                var data = await File.ReadAllBytesAsync(path);
                db.CarouselImages.Add(new CarouselImage
                {
                    PublicId = Guid.NewGuid(), Description = description, FileName = file,
                    ContentType = file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg",
                    Size = data.Length, SortOrder = ++order, UploadedAt = DateTime.UtcNow,
                    File = new CarouselImageFile { Data = data }
                });
            }
            await db.SaveChangesAsync();
        }

        if (!await db.JoinPages.AnyAsync())
        {
            // The membership information page the site started with. Admins change it on the Membership information screen.
            var page = new JoinPageContent
            {
                Text = "Sailing membership includes paddling and the use of sailing dinghies, paddleboards, kayaks and canoes owned by " +
                       "the club. Paddling membership is for paddling only (no sailing) and the use of the paddleboards, kayaks and " +
                       "canoes owned by the club.",
                UpdatedAt = DateTime.UtcNow
            };
            var path = webRoot is null ? null : Path.Combine(webRoot, "img", "sail-race.jpg");
            if (path is not null && File.Exists(path))
            {
                var data = await File.ReadAllBytesAsync(path);
                page.PictureDescription = "Dinghies racing on Combs Reservoir, with the hills behind";
                page.PicturePublicId = Guid.NewGuid();
                page.PictureFileName = "sail-race.jpg";
                page.PictureContentType = "image/jpeg";
                page.PictureSize = data.Length;
                page.Picture = new JoinPagePicture { Data = data };
            }
            db.JoinPages.Add(page);
            await db.SaveChangesAsync();
        }

        if (demoData && !await db.ClubEvents.AnyAsync())
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var saturday = today.AddDays(((int)DayOfWeek.Saturday - (int)today.DayOfWeek + 7) % 7);
            var raceDay = await db.EventTypes.Include(t => t.DefaultDuties).FirstAsync(t => t.Name == "Club race day");
            for (var week = 0; week < 6; week++)
                db.ClubEvents.Add(new ClubEvent
                {
                    Title = "Club race day", Date = saturday.AddDays(7 * week), StartTime = "13:00", EventTypeId = raceDay.EventTypeId,
                    Duties = raceDay.DefaultDuties.Select(d => new DutySlot { Role = d.Role, RequiredCount = d.RequiredCount, Notes = d.Notes }).ToList()
                });
            await db.SaveChangesAsync();
        }

        if (demoData) // demo boats made before boat types existed get the dinghy type so they can be billed
        {
            var dinghy = await db.BoatTypes.FirstAsync(t => t.Name == "Sailing dinghy");
            foreach (var boat in await db.Boats.Where(b => b.BoatTypeId == null).ToListAsync()) boat.BoatTypeId = dinghy.BoatTypeId;
            await db.SaveChangesAsync();
        }

        if (demoData) // a login for one demo member so the member screens can be tried
        {
            var member = await db.Members.FirstOrDefaultAsync(m => m.Email == "callum@example.org" && m.IdentityUserId == null);
            if (member is not null && await users.FindByEmailAsync(member.Email!) is null)
            {
                var login = new IdentityUser { UserName = member.Email, Email = member.Email, EmailConfirmed = true };
                if ((await users.CreateAsync(login, "Change-me-123!")).Succeeded)
                {
                    await users.AddToRoleAsync(login, "Member");
                    member.IdentityUserId = login.Id;
                    await db.SaveChangesAsync();
                }
            }
        }
    }
}
