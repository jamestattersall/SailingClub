using System.ComponentModel.DataAnnotations;
using SailingClub.Domain;
namespace SailingClub.Api;

public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

// ---- Addresses
public record AddressOccupant(int MemberId, string Name, int? HouseholdId);
public record AddressDto(int AddressId, string Line1, string? Line2, string? City, string? Postcode, List<AddressOccupant> Occupants);
public record AddressListItem(int AddressId, string Text, List<string> Occupants);

public class AddressInput
{
    [Required, StringLength(150)] public string Line1 { get; set; } = "";
    [StringLength(150)] public string? Line2 { get; set; }
    [StringLength(80)] public string? City { get; set; }
    [StringLength(12)] public string? Postcode { get; set; }
}

// ---- Members
public record MemberListItem(int MemberId, string FirstName, string LastName, string? Email, MemberStatus Status,
    string? MembershipType, int? AddressId, string? AddressLine1, string? AddressPostcode);

public record MemberDetail(int MemberId, string FirstName, string LastName, string? Email, string? Phone,
    DateOnly? DateOfBirth, DateOnly JoinedOn, MemberStatus Status, string? EmergencyContactName,
    string? EmergencyContactPhone, string? MedicalNotes, string RowVersion, int? HouseholdId, string? HouseholdName,
    AddressDto? Address, bool HasLogin);

public class MemberInput
{
    [Required, StringLength(80)] public string FirstName { get; set; } = "";
    [Required, StringLength(80)] public string LastName { get; set; } = "";
    [EmailAddress, StringLength(256)] public string? Email { get; set; }
    [StringLength(30)] public string? Phone { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public DateOnly? JoinedOn { get; set; }
    public MemberStatus Status { get; set; } = MemberStatus.Active;
    [StringLength(100)] public string? EmergencyContactName { get; set; }
    [StringLength(30)] public string? EmergencyContactPhone { get; set; }
    [StringLength(1000)] public string? MedicalNotes { get; set; }
    public string? RowVersion { get; set; }
    /// <summary>Live at an existing address (shared with whoever already lives there).</summary>
    public int? AddressId { get; set; }
    /// <summary>Live at a new address. Wins over AddressId. Neither set means "no address".</summary>
    public AddressInput? NewAddress { get; set; }
}

public record LoginCreated(string Email, string TemporaryPassword);

// ---- Invoices
/// <summary>An invoice in a list. OnlinePaymentPending: a GoCardless payment is in flight (only the member's own list fills it in).</summary>
public record InvoiceListItem(int InvoiceId, string MemberName, DateOnly IssuedOn, DateOnly DueOn, InvoiceStatus Status, decimal Total, decimal Paid, decimal Balance,
    bool OnlinePaymentPending = false);
public record LineDto(string Description, decimal Amount);
public record PaymentDto(int PaymentId, DateOnly PaidOn, decimal Amount, PaymentMethod Method, string? Reference);
public record InvoiceDetail(int InvoiceId, string MemberName, DateOnly IssuedOn, DateOnly DueOn, InvoiceStatus Status,
    decimal Total, decimal Paid, decimal Balance, List<LineDto> Lines, List<PaymentDto> Payments, string? VoidReason,
    bool OnlinePaymentPending = false, bool CanPayOnline = false);
public record OnlinePaymentStart(string RedirectUrl);

public class PaymentInput
{
    public DateOnly PaidOn { get; set; }
    [Range(0.01, 100000)] public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    [StringLength(100)] public string? Reference { get; set; }
}

public class VoidInvoiceInput { [Required, StringLength(200)] public string Reason { get; set; } = ""; }
public record ApplyDiscountRequest(int DiscountCategoryId);

// ---- Discounts
public record DiscountDto(int DiscountCategoryId, string Name, DiscountKind Kind, decimal Amount, bool IsActive);

public class DiscountInput
{
    [Required, StringLength(60)] public string Name { get; set; } = "";
    public DiscountKind Kind { get; set; }
    [Range(0.01, 100000)] public decimal Amount { get; set; }
    public bool IsActive { get; set; } = true;
}

// ---- Families (stored as Household)
public record HouseholdListItem(int HouseholdId, string Name, string? Address, int MemberCount);
public record HouseholdMemberDto(int MemberId, string Name, MemberStatus Status, bool IsBillingContact, string? MembershipType);
/// <summary>AddressMismatch is true when family members do not all share one address.</summary>
public record HouseholdDetail(int HouseholdId, string Name, AddressDto? Address, bool AddressMismatch, List<HouseholdMemberDto> Members);
public record AddMemberRequest(int MemberId, bool MoveToFamilyAddress = false);
public class HouseholdInput { [Required, StringLength(100)] public string Name { get; set; } = ""; }

// ---- Seasons
public record SeasonItem(int SeasonId, string Name, DateOnly StartsOn, DateOnly EndsOn, DateOnly? RenewalOpensOn, int MembershipCount);

public class SeasonInput
{
    [Required, StringLength(30)] public string Name { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public DateOnly? RenewalOpensOn { get; set; }
}

// ---- Boats and storage
public record BoatTypeDto(int BoatTypeId, string Name, decimal AnnualStorageFee, bool IsActive);

// ---- Membership types (Club office)
/// <summary>A membership type as the Membership types screen shows it. Memberships: how many memberships (any season) use it.</summary>
public record MembershipTypeDto(int MembershipTypeId, string Name, decimal AnnualFee, byte? MinAge, byte? MaxAge, bool IsHousehold,
    bool IsActive, int Memberships, string? Description);

public class MembershipTypeInput
{
    [Required(ErrorMessage = "Give the membership type a name."), StringLength(40, ErrorMessage = "Keep the name to 40 characters.")]
    public string Name { get; set; } = "";
    [Range(0, 100000, ErrorMessage = "The annual fee must be between £0 and £100,000.")] public decimal AnnualFee { get; set; }
    [Range(0, 120, ErrorMessage = "Ages must be between 0 and 120.")] public byte? MinAge { get; set; }
    [Range(0, 120, ErrorMessage = "Ages must be between 0 and 120.")] public byte? MaxAge { get; set; }
    public bool IsHousehold { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Optional words on who it is for. Left empty, the wording is made from the ages and family setting.</summary>
    [StringLength(300, ErrorMessage = "Keep the explanation to 300 characters.")] public string? Description { get; set; }
}

public class BoatTypeInput
{
    [Required, StringLength(40)] public string Name { get; set; } = "";
    [Range(0, 100000)] public decimal AnnualStorageFee { get; set; }
    public bool IsActive { get; set; } = true;
}

public record BoatDto(int BoatId, int OwnerMemberId, string OwnerName, string Name, string? SailNumber, string? BoatClass,
    int? BoatTypeId, string? BoatTypeName, decimal? StorageFee,
    string? InsurerName, string? InsurancePolicyNumber, DateOnly? InsuranceExpiresOn);

public class BoatInput
{
    [Range(1, int.MaxValue)] public int OwnerMemberId { get; set; }
    [Required, StringLength(80)] public string Name { get; set; } = "";
    [StringLength(20)] public string? SailNumber { get; set; }
    [StringLength(60)] public string? BoatClass { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose the boat type.")] public int BoatTypeId { get; set; }
    [StringLength(80)] public string? InsurerName { get; set; }
    [StringLength(40)] public string? InsurancePolicyNumber { get; set; }
    public DateOnly? InsuranceExpiresOn { get; set; }
}

public record StorageSpaceItem(int StorageSpaceId, string Code, string? Area, bool IsActive,
    int? AllocationId, int? BoatId, string? BoatName, string? OwnerName);

public class StorageSpaceInput
{
    [Required, StringLength(20)] public string Code { get; set; } = "";
    [StringLength(40)] public string? Area { get; set; }
    public bool IsActive { get; set; } = true;
}

public record AllocationRequest(int StorageSpaceId, int BoatId, int SeasonId);

// ---- Sign-up (public)
/// <summary>A membership type offered on the join form. Description: the Club Office's own words on who it is for (optional).</summary>
public record MembershipTypeOption(int MembershipTypeId, string Name, decimal AnnualFee, byte? MinAge, byte? MaxAge,
    bool IsHousehold, decimal FeeToday, int DaysToGo, string? Description = null);
public record SignupOptions(bool Open, string? Message, string? SeasonName, DateOnly? SeasonEnds,
    List<MembershipTypeOption> MembershipTypes, List<BoatTypeDto> BoatTypes);

public class SignupBoat
{
    [Required, StringLength(80)] public string Name { get; set; } = "";
    [StringLength(20)] public string? SailNumber { get; set; }
    [StringLength(60)] public string? BoatClass { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose the boat type.")] public int BoatTypeId { get; set; }
    [StringLength(80)] public string? InsurerName { get; set; }
    [StringLength(40)] public string? InsurancePolicyNumber { get; set; }
    public DateOnly? InsuranceExpiresOn { get; set; }
}

public class SignupInput
{
    [Required, StringLength(80)] public string FirstName { get; set; } = "";
    [Required, StringLength(80)] public string LastName { get; set; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Required, StringLength(30)] public string Phone { get; set; } = "";
    public DateOnly? DateOfBirth { get; set; }
    [Required, StringLength(150)] public string AddressLine1 { get; set; } = "";
    [StringLength(150)] public string? AddressLine2 { get; set; }
    [Required, StringLength(80)] public string City { get; set; } = "";
    [Required, StringLength(12)] public string Postcode { get; set; } = "";
    [StringLength(100)] public string? EmergencyContactName { get; set; }
    [StringLength(30)] public string? EmergencyContactPhone { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose a membership type.")] public int MembershipTypeId { get; set; }
    /// <summary>Required on the public form (checked there). Not sent when staff sign someone up: the member chooses it from the email.</summary>
    [StringLength(100)] public string? Password { get; set; }
    [MaxLength(10)] public List<SignupBoat> Boats { get; set; } = [];
}

public record SignupPending(string Email);
public class VerifyRequest
{
    [Required, StringLength(200)] public string Token { get; set; } = "";
    /// <summary>Only when staff signed the person up (see <see cref="VerifyInfo.NeedsPassword"/>).</summary>
    [StringLength(100)] public string? Password { get; set; }
}
public record VerifyInfo(string Email, string FirstName, bool NeedsPassword);
/// <summary>From the "set your password" link a new login is emailed (family members added with an email address).</summary>
public class SetPasswordRequest
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Required, StringLength(1000)] public string Token { get; set; } = "";
    [Required, StringLength(100)] public string Password { get; set; } = "";
}
public class ResendRequest { [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = ""; }
public record SignupResult(string Email, List<string> Roles, int InvoiceId, decimal Total);

// ---- Events and duties
public record DutyAssignmentDto(int MemberId, string Name, DutyStatus Status);
public record EventDutyDto(int DutySlotId, string Role, int RequiredCount, string? Notes, List<DutyAssignmentDto> Assignments);
public record ClubEventDto(int ClubEventId, string Title, DateOnly Date, string? StartTime, string? Notes,
    int EventTypeId, string EventTypeName, List<EventDutyDto> Duties);

/// <summary>
/// An event on the public home page. Unfilled (duty places still needed) and MyDuties (the roles the member is on at this
/// event, empty if none) are null unless an active member is signed in.
/// </summary>
public record UpcomingEventDto(int ClubEventId, string Title, DateOnly Date, string? StartTime, string EventTypeName, int? Unfilled, List<string>? MyDuties);
/// <summary>The events for the home page panel. More: there are future events not in the list (the Show all button).</summary>
public record UpcomingEventsDto(List<UpcomingEventDto> Events, bool More);

public class DefaultDutyInput
{
    [Required, StringLength(40)] public string Role { get; set; } = "";
    [Range(1, 20)] public int RequiredCount { get; set; } = 1;
    [StringLength(200)] public string? Notes { get; set; }
}
public record DefaultDutyDto(string Role, int RequiredCount, string? Notes);
public record EventTypeDto(int EventTypeId, string Name, string? Description, bool IsActive, int EventCount, List<DefaultDutyDto> Duties);
public class EventTypeInput
{
    [Required, StringLength(60)] public string Name { get; set; } = "";
    [StringLength(200)] public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    [MaxLength(30)] public List<DefaultDutyInput> Duties { get; set; } = [];
}

public class ClubEventInput
{
    [Required, StringLength(100)] public string Title { get; set; } = "";
    public DateOnly Date { get; set; }
    [RegularExpression(@"^([01]\d|2[0-3]):[0-5]\d$", ErrorMessage = "Enter the time as HH:mm.")] public string? StartTime { get; set; }
    [StringLength(500)] public string? Notes { get; set; }
}
public class ScheduleEventInput : ClubEventInput
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose an event type.")] public int EventTypeId { get; set; }
    /// <summary>Optional: also schedule the same event every 7 days up to and including this date.</summary>
    public DateOnly? RepeatWeeklyUntil { get; set; }
}
public class EventDutyInput
{
    [Required, StringLength(40)] public string Role { get; set; } = "";
    [Range(1, 20)] public int RequiredCount { get; set; } = 1;
    [StringLength(200)] public string? Notes { get; set; }
}

public class DutySlotInput
{
    [Required, StringLength(40)] public string Role { get; set; } = "";
    [Range(1, 20)] public int RequiredCount { get; set; } = 1;
    [StringLength(200)] public string? Notes { get; set; }
}

public record AssignRequest(int MemberId);
public record DutyStatusRequest(DutyStatus Status);

// ---- Member self-service
public record MyMembership(string Season, string Type, MembershipStatus Status);
public record MyBoat(int BoatId, string Name, string? SailNumber, string? BoatClass, int? BoatTypeId, string? BoatTypeName, decimal? StorageFee,
    string? InsurerName, string? InsurancePolicyNumber, DateOnly? InsuranceExpiresOn, string? StorageSpace);
/// <summary>How the signed-in member's membership stands, for the welcome on the home page.</summary>
public enum WelcomeStanding { Active, AwaitingPayment, Inactive }

/// <summary>
/// The home page welcome for a signed-in member. Type, Season and EndsOn describe the active membership, or the one awaiting
/// payment; they are null when Inactive. RenewalAwaitingPayment: active now, with next season's renewal not yet paid.
/// Boats: the member's own boats.
/// </summary>
public record MyWelcome(string FirstName, string LastName, WelcomeStanding Standing, string? MembershipType, string? Season,
    DateOnly? EndsOn, bool IsLeadMember, bool RenewalAwaitingPayment, List<WelcomeBoat> Boats);

/// <summary>A boat in the home page welcome. Space is its storage space this season, or null if none is allocated.</summary>
public record WelcomeBoat(int BoatId, string Name, string? SailNumber, string? BoatClass, DateOnly? InsuranceExpiresOn,
    InsuranceState Insurance, string? Space);

public record MyProfile(int MemberId, string FirstName, string LastName, string? Email, string? Phone, DateOnly? DateOfBirth,
    DateOnly JoinedOn, string? EmergencyContactName, string? EmergencyContactPhone, string? MedicalNotes,
    string? FamilyName, bool IsLeadMember, AddressDto? Address, List<MyMembership> Memberships, List<MyBoat> Boats);

public class MyBoatInput
{
    [Required, StringLength(80)] public string Name { get; set; } = "";
    [StringLength(20)] public string? SailNumber { get; set; }
    [StringLength(60)] public string? BoatClass { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose the boat type.")] public int BoatTypeId { get; set; }
    [StringLength(80)] public string? InsurerName { get; set; }
    [StringLength(40)] public string? InsurancePolicyNumber { get; set; }
    public DateOnly? InsuranceExpiresOn { get; set; }
}

public class MyProfileInput
{
    [StringLength(30)] public string? Phone { get; set; }
    [StringLength(100)] public string? EmergencyContactName { get; set; }
    [StringLength(30)] public string? EmergencyContactPhone { get; set; }
    [StringLength(1000)] public string? MedicalNotes { get; set; }
}

public record DutyView(int DutySlotId, DateOnly Date, string EventTitle, string Role, string? Notes, int Required, int Filled, DutyStatus? MyStatus);
public record CoverView(int DutySlotId, DateOnly Date, string EventTitle, string Role, string? Notes, int FromMemberId, string FromName);
public record MyDuties(List<DutyView> Mine, List<DutyView> Open, List<CoverView> NeedCover);
public record TakeRequest(int FromMemberId);

// ---- Family (lead member adds the rest of the family)
public record FamilyMemberView(int MemberId, string Name, bool IsLead, DateOnly? DateOfBirth, MembershipStatus? Status);
public record MyFamily(bool HasFamily, string? Name, bool IsLead, string? Address, string? LeadLastName, List<FamilyMemberView> Members,
    string? Notice = null);

public class FamilyMemberInput
{
    [Required, StringLength(80)] public string FirstName { get; set; } = "";
    [Required, StringLength(80)] public string LastName { get; set; } = "";
    public DateOnly? DateOfBirth { get; set; }
    [EmailAddress, StringLength(256)] public string? Email { get; set; }
    [StringLength(30)] public string? Phone { get; set; }
    [StringLength(100)] public string? EmergencyContactName { get; set; }
    [StringLength(30)] public string? EmergencyContactPhone { get; set; }
    [StringLength(1000)] public string? MedicalNotes { get; set; }
}

// ---- Public site: menus, pages and documents
/// <summary>A menu item as the public site shows it. Href is null for an item that only opens its sub-menu.</summary>
public record SiteMenuNode(int Id, string Label, string? Href, bool External, List<SiteMenuNode> Children);
public record SitePageDto(int Id, string Label, string Content);
/// <summary>A home page carousel picture as the public site shows it.</summary>
public record CarouselPictureDto(string Url, string Description);
public record SiteDto(List<SiteMenuNode> Top, List<SiteMenuNode> Left, SitePageDto? Home, List<CarouselPictureDto> Pictures);

public record SiteMenuItemDto(int Id, int? ParentId, string Label, int SortOrder, MenuPlacement Placement, bool IsVisible,
    MenuItemKind Kind, string? Url, int? SiteDocumentId, string? Content, bool ShowOnHomePage);

public class SiteMenuItemInput
{
    public int? ParentId { get; set; }
    [Required, StringLength(60)] public string Label { get; set; } = "";
    public MenuPlacement Placement { get; set; } = MenuPlacement.Top;
    public bool IsVisible { get; set; } = true;
    public MenuItemKind Kind { get; set; } = MenuItemKind.None;
    [StringLength(500)] public string? Url { get; set; }
    public int? SiteDocumentId { get; set; }
    [StringLength(20000)] public string? Content { get; set; }
    public bool ShowOnHomePage { get; set; }
}

public record MoveMenuItemRequest(bool Up);

public record SiteDocumentDto(int Id, string Title, string FileName, string ContentType, long Size, DateTime UploadedAt, string Url, int UsedBy);

// ---- Home page carousel pictures (Club office)
public record CarouselImageDto(int Id, string Description, string FileName, long Size, int SortOrder, bool IsVisible, DateTime UploadedAt, string Url);

public class CarouselImageInput
{
    [Required(ErrorMessage = "Describe what the picture shows."), StringLength(200)] public string Description { get; set; } = "";
    public bool IsVisible { get; set; } = true;
}

public record MoveCarouselImageRequest(bool Up);

// ---- Membership information page (#/signup)
/// <summary>The Club Office's part of the membership information page, as the public sees it. PictureUrl is null when there is no picture.</summary>
public record JoinPageDto(string Text, string? PictureUrl, string PictureDescription);

public record JoinPageAdminDto(string Text, string PictureDescription, string? PictureUrl, string? PictureFileName, long PictureSize, DateTime? UpdatedAt);

public class JoinPageInput
{
    [StringLength(4000, ErrorMessage = "Keep the text to 4000 characters.")] public string Text { get; set; } = "";
    [StringLength(200, ErrorMessage = "Keep the picture description to 200 characters.")] public string PictureDescription { get; set; } = "";
}
