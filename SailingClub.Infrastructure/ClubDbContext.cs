using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
namespace SailingClub.Infrastructure;

public class ClubDbContext(DbContextOptions<ClubDbContext> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Household> Households => Set<Household>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<Boat> Boats => Set<Boat>();
    public DbSet<BoatType> BoatTypes => Set<BoatType>();
    public DbSet<BoatStorageCharge> BoatStorageCharges => Set<BoatStorageCharge>();
    public DbSet<PendingSignup> PendingSignups => Set<PendingSignup>();
    public DbSet<StorageSpace> StorageSpaces => Set<StorageSpace>();
    public DbSet<StorageAllocation> StorageAllocations => Set<StorageAllocation>();
    public DbSet<EventType> EventTypes => Set<EventType>();
    public DbSet<EventTypeDuty> EventTypeDuties => Set<EventTypeDuty>();
    public DbSet<ClubEvent> ClubEvents => Set<ClubEvent>();
    public DbSet<DutySlot> DutySlots => Set<DutySlot>();
    public DbSet<DutyAssignment> DutyAssignments => Set<DutyAssignment>();
    public DbSet<DutySwapOffer> DutySwapOffers => Set<DutySwapOffer>();
    public DbSet<DiscountCategory> DiscountCategories => Set<DiscountCategory>();
    public DbSet<Qualification> Qualifications => Set<Qualification>();
    public DbSet<MemberQualification> MemberQualifications => Set<MemberQualification>();
    public DbSet<ClubGroup> ClubGroups => Set<ClubGroup>();
    public DbSet<GroupMember> GroupMembers => Set<GroupMember>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<MembershipType> MembershipTypes => Set<MembershipType>();
    public DbSet<Season> Seasons => Set<Season>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<GoCardlessPayment> GoCardlessPayments => Set<GoCardlessPayment>();
    public DbSet<ProcessedWebhookEvent> ProcessedWebhookEvents => Set<ProcessedWebhookEvent>();
    public DbSet<SiteMenuItem> SiteMenuItems => Set<SiteMenuItem>();
    public DbSet<SiteDocument> SiteDocuments => Set<SiteDocument>();
    public DbSet<SiteDocumentFile> SiteDocumentFiles => Set<SiteDocumentFile>();
    public DbSet<CarouselImage> CarouselImages => Set<CarouselImage>();
    public DbSet<CarouselImageFile> CarouselImageFiles => Set<CarouselImageFile>();
    public DbSet<JoinPageContent> JoinPages => Set<JoinPageContent>();
    public DbSet<JoinPagePicture> JoinPagePictures => Set<JoinPagePicture>();
    public DbSet<Article> Articles => Set<Article>();
    public DbSet<ArticleSection> ArticleSections => Set<ArticleSection>();
    public DbSet<ArticleSectionPicture> ArticleSectionPictures => Set<ArticleSectionPicture>();
    public DbSet<KeyRequest> KeyRequests => Set<KeyRequest>();
    public DbSet<Donation> Donations => Set<Donation>();
    public DbSet<ClubSettings> ClubSettings => Set<ClubSettings>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.Entity<Member>(e =>
        {
            e.Property(x => x.FirstName).HasMaxLength(80);
            e.Property(x => x.LastName).HasMaxLength(80);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.MedicalNotes).HasMaxLength(1000);
            e.HasIndex(x => new { x.LastName, x.FirstName });
            e.HasIndex(x => x.Email);
        });
        b.Entity<Address>(e =>
        {
            e.Property(x => x.Line1).HasMaxLength(150);
            e.Property(x => x.Line2).HasMaxLength(150);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.Postcode).HasMaxLength(12);
            e.HasIndex(x => x.Postcode);
        });
        b.Entity<Membership>().HasIndex(x => new { x.MemberId, x.SeasonId }).IsUnique();
        b.Entity<Membership>().HasOne(x => x.Invoice).WithMany().HasForeignKey(x => x.InvoiceId)
            .OnDelete(DeleteBehavior.NoAction); // avoids multiple cascade paths via Member
        b.Entity<Season>().HasIndex(x => x.Name).IsUnique();
        b.Entity<MembershipType>().Property(x => x.Description).HasMaxLength(300);
        b.Entity<Invoice>().Property(x => x.VoidReason).HasMaxLength(200);
        b.Entity<DiscountCategory>().Property(x => x.Name).HasMaxLength(60);
        b.Entity<Boat>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.SailNumber).HasMaxLength(20);
            e.Property(x => x.BoatClass).HasMaxLength(60);
            e.Property(x => x.InsurerName).HasMaxLength(80);
            e.Property(x => x.InsurancePolicyNumber).HasMaxLength(40);
            e.Property(x => x.DeclineReason).HasMaxLength(300);
            // Boats that existed before requests were introduced are all kept at the club.
            // The sentinel is the same value, so a Stored boat is simply left to the default (and EF has no 0 to worry about).
            e.Property(x => x.Status).HasDefaultValue(BoatStatus.Stored).HasSentinel(BoatStatus.Stored);
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerMemberId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.BoatType).WithMany().HasForeignKey(x => x.BoatTypeId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<BoatType>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(40);
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<PendingSignup>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.CodeHash).HasMaxLength(64);
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.TokenHash).IsUnique();
        });
        b.Entity<BoatStorageCharge>(e =>
        {
            e.HasIndex(x => new { x.BoatId, x.SeasonId }).IsUnique(); // a boat is charged once per season
            e.HasOne(x => x.Boat).WithMany().HasForeignKey(x => x.BoatId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Season).WithMany().HasForeignKey(x => x.SeasonId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.InvoiceLine).WithMany().HasForeignKey(x => x.InvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<StorageSpace>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Area).HasMaxLength(40);
            e.HasIndex(x => x.Code).IsUnique();
        });
        b.Entity<StorageAllocation>(e =>
        {
            // One boat per space per season, except a rack, which holds any number: checked where boats are allocated
            // (StorageController, BoatPark), so this index is not unique.
            e.HasIndex(x => new { x.StorageSpaceId, x.SeasonId });
            e.HasIndex(x => new { x.BoatId, x.SeasonId }).IsUnique();         // one space per boat per season
        });
        b.Entity<EventType>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Description).HasMaxLength(200);
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<EventTypeDuty>(e =>
        {
            e.Property(x => x.Role).HasMaxLength(40);
            e.Property(x => x.Notes).HasMaxLength(200);
            e.HasIndex(x => new { x.EventTypeId, x.Role }).IsUnique();
            e.HasOne(x => x.EventType).WithMany(t => t.DefaultDuties).HasForeignKey(x => x.EventTypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Qualification).WithMany().HasForeignKey(x => x.QualificationId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ClubEvent>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(100);
            e.Property(x => x.StartTime).HasMaxLength(5);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => x.Date);
            // An event type with events cannot be deleted (deactivate it instead).
            e.HasOne(x => x.EventType).WithMany().HasForeignKey(x => x.EventTypeId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DutySlot>(e =>
        {
            e.Property(x => x.Role).HasMaxLength(40);
            e.Property(x => x.Notes).HasMaxLength(200);
            e.HasIndex(x => new { x.ClubEventId, x.Role }).IsUnique(); // a role appears once per event
            e.HasOne(x => x.ClubEvent).WithMany(v => v.Duties).HasForeignKey(x => x.ClubEventId).OnDelete(DeleteBehavior.Cascade);
            // A qualification a duty needs cannot be deleted (retire it instead).
            e.HasOne(x => x.Qualification).WithMany().HasForeignKey(x => x.QualificationId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<DutyAssignment>(e =>
        {
            e.HasKey(x => new { x.DutySlotId, x.MemberId });
            e.HasOne(x => x.Slot).WithMany(s => s.Assignments).HasForeignKey(x => x.DutySlotId);
            e.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId);
        });
        b.Entity<DutySwapOffer>(e =>
        {
            e.HasKey(x => new { x.DutySlotId, x.MemberId, x.OfferedByMemberId });
            // The offers go with the duty they answer.
            e.HasOne(x => x.Assignment).WithMany(a => a.SwapOffers).HasForeignKey(x => new { x.DutySlotId, x.MemberId }).OnDelete(DeleteBehavior.Cascade);
            // SQL Server allows only one cascade path from Member, so deleting a member removes the offers they made in code.
            e.HasOne(x => x.OfferedBy).WithMany().HasForeignKey(x => x.OfferedByMemberId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<Qualification>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<MemberQualification>(e =>
        {
            e.HasKey(x => new { x.MemberId, x.QualificationId });
            e.HasOne(x => x.Member).WithMany(m => m.Qualifications).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
            // A qualification someone holds cannot be deleted (retire it instead).
            e.HasOne(x => x.Qualification).WithMany().HasForeignKey(x => x.QualificationId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ClubGroup>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.Name).IsUnique();
        });
        b.Entity<GroupMember>(e =>
        {
            e.HasKey(x => new { x.ClubGroupId, x.MemberId });
            e.Property(x => x.Position).HasMaxLength(40);
            // Deleting a group or a member takes their group places with them.
            e.HasOne(x => x.Group).WithMany(g => g.Members).HasForeignKey(x => x.ClubGroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Member).WithMany(m => m.Groups).HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Invoice>().HasIndex(x => new { x.MemberId, x.Status });
        b.Entity<InvoiceLine>().Property(x => x.Description).HasMaxLength(200);
        b.Entity<Payment>(e =>
        {
            e.Property(x => x.Reference).HasMaxLength(100);
            e.Property(x => x.ExternalId).HasMaxLength(50);
            e.HasIndex(x => x.ExternalId).IsUnique().HasFilter("[ExternalId] IS NOT NULL");
        });
        b.Entity<GoCardlessPayment>(e =>
        {
            e.Property(x => x.BillingRequestId).HasMaxLength(50);
            e.Property(x => x.PaymentId).HasMaxLength(50);
            e.HasIndex(x => x.BillingRequestId).IsUnique().HasFilter("[BillingRequestId] IS NOT NULL");
            e.HasIndex(x => x.PaymentId).IsUnique().HasFilter("[PaymentId] IS NOT NULL");
            e.HasIndex(x => new { x.InvoiceId, x.Status });
            e.HasOne(x => x.Invoice).WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SiteMenuItem>(e =>
        {
            e.Property(x => x.Label).HasMaxLength(60);
            e.Property(x => x.Url).HasMaxLength(500);
            e.HasIndex(x => new { x.ParentId, x.SortOrder });
            // Deleting is refused while an item has sub-items, so no cascade is needed (and SQL Server forbids one on a self-reference).
            e.HasOne(x => x.Parent).WithMany(x => x.Children).HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
            // A document in use by a menu item cannot be deleted.
            e.HasOne(x => x.Document).WithMany().HasForeignKey(x => x.SiteDocumentId).OnDelete(DeleteBehavior.Restrict);
            // Likewise an article.
            e.HasOne(x => x.Article).WithMany().HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Article>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120);
            e.HasMany(x => x.Sections).WithOne(x => x.Article).HasForeignKey(x => x.ArticleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ArticleSection>(e =>
        {
            e.Property(x => x.Subtitle).HasMaxLength(150);
            e.Property(x => x.Body).HasMaxLength(20000);
            e.Property(x => x.PictureDescription).HasMaxLength(200);
            e.Property(x => x.PictureFileName).HasMaxLength(200);
            e.Property(x => x.PictureContentType).HasMaxLength(100);
            e.HasIndex(x => new { x.ArticleId, x.SortOrder });
            e.HasIndex(x => x.PicturePublicId).IsUnique().HasFilter("[PicturePublicId] IS NOT NULL");
            e.HasOne(x => x.Picture).WithOne().HasForeignKey<ArticleSectionPicture>(x => x.ArticleSectionId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ArticleSectionPicture>().HasKey(x => x.ArticleSectionId);
        b.Entity<SiteDocument>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.FileName).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.HasIndex(x => x.PublicId).IsUnique();
            e.HasOne(x => x.File).WithOne().HasForeignKey<SiteDocumentFile>(x => x.SiteDocumentId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<SiteDocumentFile>().HasKey(x => x.SiteDocumentId);
        b.Entity<CarouselImage>(e =>
        {
            e.Property(x => x.Description).HasMaxLength(200);
            e.Property(x => x.FileName).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.HasIndex(x => x.PublicId).IsUnique();
            e.HasOne(x => x.File).WithOne().HasForeignKey<CarouselImageFile>(x => x.CarouselImageId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CarouselImageFile>().HasKey(x => x.CarouselImageId);
        b.Entity<JoinPageContent>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(4000);
            e.Property(x => x.PictureDescription).HasMaxLength(200);
            e.Property(x => x.PictureFileName).HasMaxLength(200);
            e.Property(x => x.PictureContentType).HasMaxLength(100);
            e.HasOne(x => x.Picture).WithOne().HasForeignKey<JoinPagePicture>(x => x.JoinPageContentId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<JoinPagePicture>().HasKey(x => x.JoinPageContentId);
        b.Entity<KeyRequest>(e =>
        {
            e.Property(x => x.KeyNumber).HasMaxLength(30);
            e.Property(x => x.RefundReference).HasMaxLength(100);
            e.Property(x => x.GoCardlessRefundId).HasMaxLength(50);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.GoCardlessRefundId).IsUnique().HasFilter("[GoCardlessRefundId] IS NOT NULL");
            e.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
            // The invoice line stays (invoices are records), so a key can always find what it was charged on.
            e.HasOne(x => x.InvoiceLine).WithMany().HasForeignKey(x => x.InvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Donation>(e =>
        {
            e.Property(x => x.GiftAidFirstName).HasMaxLength(80);
            e.Property(x => x.GiftAidLastName).HasMaxLength(80);
            e.Property(x => x.GiftAidHouse).HasMaxLength(150);
            e.Property(x => x.GiftAidAddress).HasMaxLength(400);
            e.Property(x => x.GiftAidPostcode).HasMaxLength(12);
            e.HasIndex(x => x.MadeOn);
            e.HasOne(x => x.Member).WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Restrict);
            // The invoice line stays (invoices are records), so a donation can always find what it was charged on.
            e.HasOne(x => x.InvoiceLine).WithMany().HasForeignKey(x => x.InvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ProcessedWebhookEvent>(e =>
        {
            e.HasKey(x => x.EventId);
            e.Property(x => x.EventId).HasMaxLength(50);
            e.Property(x => x.ResourceType).HasMaxLength(50);
            e.Property(x => x.Action).HasMaxLength(50);
        });
        foreach (var p in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal)))
            p.SetPrecision(9); // scale 2 set below
        foreach (var p in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal)))
            p.SetScale(2);
    }
}
