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
/// <summary>
/// Waiting: for an Active member with no paid membership for this season or a later one, why their membership is not
/// active yet: Pending (invoice not paid) or AwaitingBoatSpace (joined with a boat; no invoice until the boat park decides). Otherwise null.
/// </summary>
public record MemberListItem(int MemberId, string FirstName, string LastName, string? Email, MemberStatus Status,
    string? MembershipType, int? AddressId, string? AddressLine1, string? AddressPostcode, MembershipStatus? Waiting);

public record MemberDetail(int MemberId, string FirstName, string LastName, string? Email, string? Phone,
    DateOnly? DateOfBirth, DateOnly JoinedOn, MemberStatus Status, string? EmergencyContactName,
    string? EmergencyContactPhone, string? MedicalNotes, string RowVersion, int? HouseholdId, string? HouseholdName,
    AddressDto? Address, bool HasLogin, Gender? Gender, bool IsHonorary, bool IsToddbrook, bool InFullTimeEducation);

public class MemberInput
{
    [Required, StringLength(80)] public string FirstName { get; set; } = "";
    [Required, StringLength(80)] public string LastName { get; set; } = "";
    [EmailAddress, StringLength(256)] public string? Email { get; set; }
    [StringLength(30)] public string? Phone { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    /// <summary>Null: not recorded.</summary>
    public Gender? Gender { get; set; }
    public DateOnly? JoinedOn { get; set; }
    public MemberStatus Status { get; set; } = MemberStatus.Active;
    [StringLength(100)] public string? EmergencyContactName { get; set; }
    [StringLength(30)] public string? EmergencyContactPhone { get; set; }
    [StringLength(1000)] public string? MedicalNotes { get; set; }
    /// <summary>In full-time education: may stay on a type that allows students (Junior) past its top age.</summary>
    public bool InFullTimeEducation { get; set; }
    /// <summary>Honorary and Toddbrook (free membership renewal): only an Admin may change them. Null leaves them as they are.</summary>
    public bool? IsHonorary { get; set; }
    public bool? IsToddbrook { get; set; }
    public string? RowVersion { get; set; }
    /// <summary>Live at an existing address (shared with whoever already lives there).</summary>
    public int? AddressId { get; set; }
    /// <summary>Live at a new address. Wins over AddressId. Neither set means "no address".</summary>
    public AddressInput? NewAddress { get; set; }
}

public record LoginCreated(string Email, string TemporaryPassword);
/// <summary>The club office roles a member's login has: Admin, Secretary, Treasurer. IsMe: it is the signed-in user's own login.</summary>
public record StaffRolesDto(List<string> Roles, bool IsMe);
public class StaffRolesInput { [Required] public List<string> Roles { get; set; } = []; }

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

// ---- Qualifications
/// <summary>A qualification on the Qualifications screen. Members: how many hold it. Duties: event types and events whose duties need it.</summary>
public record QualificationDto(int QualificationId, string Name, bool IsActive, int Members, int Duties);
public class QualificationInput
{
    [Required, StringLength(60)] public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
/// <summary>A qualification to choose from: the active ones, plus any retired one already chosen.</summary>
public record QualificationOption(int QualificationId, string Name, bool IsActive);
/// <summary>The Qualifications section on Account. Held: the ids the member holds. Options: what can be ticked.</summary>
public record MyQualifications(List<int> Held, List<QualificationOption> Options);
public class MyQualificationsInput { [MaxLength(50)] public List<int> QualificationIds { get; set; } = []; }

// ---- Groups
/// <summary>A group on the Groups screen. Members: how many are in it.</summary>
public record ClubGroupDto(int ClubGroupId, string Name, string? Description, int Members);
public class ClubGroupInput
{
    [Required, StringLength(60)] public string Name { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
}
/// <summary>Someone in a group. Status: their member status, so lapsed members stand out.</summary>
public record GroupMemberDto(int MemberId, string FirstName, string LastName, string? Email, MemberStatus Status, string? Position);
public record ClubGroupDetail(int ClubGroupId, string Name, string? Description, List<GroupMemberDto> Members);
public class GroupMemberInput
{
    public int MemberId { get; set; }
    [StringLength(40)] public string? Position { get; set; }
}
public class GroupPositionInput { [StringLength(40)] public string? Position { get; set; } }
/// <summary>A group the member is in, for Account.</summary>
public record MyGroup(string Name, string? Description, string? Position);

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
/// <summary>
/// A membership type as the Membership types screen shows it. Memberships: how many memberships (any season) use it.
/// FromStatePensionAge: the lower limit is UK State Pension age; StatePensionAge then says what it is today (e.g. "66 years and 4 months").
/// </summary>
public record MembershipTypeDto(int MembershipTypeId, string Name, decimal AnnualFee, byte? MinAge, byte? MaxAge,
    bool FromStatePensionAge, string? StatePensionAge, bool AllowsStudents, bool IsHousehold,
    bool IsActive, int Memberships, string? Description);

public class MembershipTypeInput
{
    [Required(ErrorMessage = "Give the membership type a name."), StringLength(40, ErrorMessage = "Keep the name to 40 characters.")]
    public string Name { get; set; } = "";
    [Range(0, 100000, ErrorMessage = "The annual fee must be between £0 and £100,000.")] public decimal AnnualFee { get; set; }
    [Range(0, 120, ErrorMessage = "Ages must be between 0 and 120.")] public byte? MinAge { get; set; }
    [Range(0, 120, ErrorMessage = "Ages must be between 0 and 120.")] public byte? MaxAge { get; set; }
    /// <summary>The lower limit is UK State Pension age (for retired people); MinAge is then ignored.</summary>
    public bool FromStatePensionAge { get; set; }
    /// <summary>Older members in full-time education may have it too (MaxAge is not checked for them).</summary>
    public bool AllowsStudents { get; set; }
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
    string? InsurerName, string? InsurancePolicyNumber, DateOnly? InsuranceExpiresOn, BoatStatus Status,
    string? Space);   // its storage space's code for the season asked about (boats list ?seasonId=), else null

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

public record StorageSpaceItem(int StorageSpaceId, string Code, string? Area, bool IsActive, bool IsRack,
    int? AllocationId, int? BoatId, string? BoatName, string? OwnerName);

public class StorageSpaceInput
{
    [Required, StringLength(20)] public string Code { get; set; } = "";
    [StringLength(40)] public string? Area { get; set; }
    public bool IsActive { get; set; } = true;
}

public record AllocationRequest(int StorageSpaceId, int BoatId, int SeasonId);
/// <summary>Sets a boat's space for a season from the Boats page: a space to allocate or move it to, or null to release it.</summary>
public record BoatSpaceRequest(int SeasonId, int? StorageSpaceId);
public record BoatSpaceResult(string? Space);

// ---- Weather (see EcowittWind)
/// <summary>
/// The wind at Combs. Direction: degrees the wind comes from (0 = north), Compass its 16-point name. Speed and Gust in Unit
/// ("kn", knots). ObservedAt: when the station took the reading.
/// </summary>
public record WindReading(decimal Speed, decimal? Gust, int Direction, string Compass, string Unit, DateTimeOffset ObservedAt);

/// <summary>The 7-day forecast (see OpenMeteoForecast). FetchedAt: when Open-Meteo was last asked.</summary>
public record WeatherForecast(DateTimeOffset FetchedAt, List<ForecastDay> Days);
/// <summary>
/// One day, summed up over its daylight hours. Winds in knots, temperatures in °C, LowestVisibility in metres, Sunset and
/// Dusk "HH:mm" UK time. Hours: every hour still to come for today and tomorrow, the daylight hours for later days. Direction: degrees the wind mainly comes from, Compass its 16-point name.
/// </summary>
public record ForecastDay(DateOnly Date, string Sunset, string? Dusk, int LowSpeed, int HighSpeed, int MaxGust, int Direction, string Compass,
    int LowTemperature, int HighTemperature, int? LowestVisibility, List<ForecastHour> Hours);
public record ForecastHour(string Time, int Speed, int Gust, int Direction, string Compass, int Temperature, int? Visibility);

// ---- The boat park map (see BoatParkMap)
/// <summary>Missing: codes on the plan with no storage space. Extra: spaces not on the plan. Changed: spaces whose area differs or that are inactive.</summary>
public record MapCheck(List<string> Missing, List<MapCheckExtra> Extra, int Changed);
/// <summary>Allocations: how many boats this space holds or has held, in any season (deleting the space removes them).</summary>
public record MapCheckExtra(int StorageSpaceId, string Code, string? Area, int Allocations);
public record MapMatchResult(int Added, int Updated, int Deleted, int AllocationsRemoved);
public record MapSeason(int SeasonId, string Name);
/// <summary>The map page's data for one season: every storage space, with the boat in it if it is taken.</summary>
public record BoatParkMapData(List<MapSeason> Seasons, int? SeasonId, List<MapSpace> Spaces);
/// <summary>
/// One storage space. Mine: the boat belongs to the signed-in member or their family. Insurance: for staff only (null for members).
/// </summary>
public record MapSpace(string Code, bool Active, string? BoatName, string? SailNumber, string? BoatClass, string? Owner, bool Mine,
    InsuranceState? Insurance, bool Rack = false, List<MapRackBoat>? Boats = null);
/// <summary>A boat on a rack (a space with Rack set lists its boats here instead of in BoatName and the rest).</summary>
public record MapRackBoat(string Name, string? SailNumber, string? BoatClass, string Owner, bool Mine, InsuranceState? Insurance);

// ---- Boat park requests (Admin, Secretary)
/// <summary>
/// A boat waiting for a space. JoiningAs: the membership type applied for, when the owner is joining the club (their
/// invoice waits for this decision); null for an existing member.
/// </summary>
public record BoatRequestItem(int BoatId, string Name, string? SailNumber, string? BoatClass, string? BoatTypeName, decimal? StorageFee,
    string? InsurerName, string? InsurancePolicyNumber, DateOnly? InsuranceExpiresOn, DateOnly? RequestedOn,
    int OwnerMemberId, string OwnerName, string? OwnerEmail, string? OwnerPhone, string? JoiningAs);
public record FreeSpace(int StorageSpaceId, string Code, string? Area);
/// <summary>The requests and the spaces still free in the season spaces are allocated for (the one covering tomorrow).</summary>
public record BoatRequests(int? SeasonId, string? SeasonName, List<BoatRequestItem> Requests, List<FreeSpace> FreeSpaces);
public record AllocateSpaceInput(int StorageSpaceId);
public class DeclineInput { [StringLength(300, ErrorMessage = "Keep the reason to 300 characters.")] public string? Reason { get; set; } }

// ---- Sign-up (public)
/// <summary>A membership type offered on the join form. Description: the Club Office's own words on who it is for (optional).</summary>
public record MembershipTypeOption(int MembershipTypeId, string Name, decimal AnnualFee, byte? MinAge, byte? MaxAge, bool FromStatePensionAge, string? StatePensionAge,
    bool AllowsStudents,
    bool IsHousehold, decimal FeeToday, int DaysToGo, string? Description = null);
public record SignupOptions(bool Open, string? Message, string? SeasonName, DateOnly? SeasonEnds,
    List<MembershipTypeOption> MembershipTypes, List<BoatTypeDto> BoatTypes, decimal KeyDeposit);

/// <summary>Step 1 of joining online: a login only. The membership application comes after the email is confirmed.</summary>
public class AccountInput
{
    [Required, StringLength(80)] public string FirstName { get; set; } = "";
    [Required, StringLength(80)] public string LastName { get; set; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    /// <summary>Never stored in the parked payload (cleared before it is saved).</summary>
    [StringLength(100)] public string? Password { get; set; }
}

/// <summary>A membership application: what the join form and the club's "Add a member" form both ask for.</summary>
public class JoinDetails
{
    [Required, StringLength(80)] public string FirstName { get; set; } = "";
    [Required, StringLength(80)] public string LastName { get; set; } = "";
    [Required, StringLength(30)] public string Phone { get; set; } = "";
    public DateOnly? DateOfBirth { get; set; }
    /// <summary>In full-time education: lets an older student join a type that allows students (Junior).</summary>
    public bool InFullTimeEducation { get; set; }
    [Required(ErrorMessage = "Choose a gender, or Prefer not to say.")] public Gender? Gender { get; set; }
    [Required, StringLength(150)] public string AddressLine1 { get; set; } = "";
    [StringLength(150)] public string? AddressLine2 { get; set; }
    [Required, StringLength(80)] public string City { get; set; } = "";
    [Required, StringLength(12)] public string Postcode { get; set; } = "";
    [StringLength(100)] public string? EmergencyContactName { get; set; }
    [StringLength(30)] public string? EmergencyContactPhone { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Choose a membership type.")] public int MembershipTypeId { get; set; }
    /// <summary>Order a club key: its deposit goes on the joining invoice.</summary>
    public bool OrderKey { get; set; }
}

/// <summary>Staff signing someone up (Add a member). The member chooses a password from the emailed link.</summary>
public class SignupInput : JoinDetails
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
}

/// <summary>
/// The signed-in applicant's membership application. With Boats, it asks the boat park manager for a space for each, and
/// the invoice waits until the request is decided. Without, the invoice is issued straight away.
/// </summary>
public class JoinInput : JoinDetails
{
    [MaxLength(10, ErrorMessage = "Ask for up to 10 boats here; contact the boat park manager about more.")]
    public List<MyBoatInput> Boats { get; set; } = [];
    /// <summary>
    /// An optional donation, added to the joining invoice. Only on the applicant's own form (not staff "Add a member"),
    /// because the Gift Aid declaration must be the donor's own.
    /// </summary>
    [Range(typeof(decimal), "0", "10000", ErrorMessage = Donations.AmountMessage)] public decimal? Donation { get; set; }
    public bool GiftAid { get; set; }
}

/// <summary>
/// Where a login stands with joining. Choose: no application yet. AwaitingBoatSpace: applied, waiting for the boat park
/// manager. BoatSpaceDeclined: no space, so the applicant chooses to join without one or cancel. Joined: has an invoice.
/// </summary>
public enum JoinStage { Choose, AwaitingBoatSpace, BoatSpaceDeclined, Joined }
public record JoinStatus(string FirstName, string LastName, string Email, JoinStage Stage);
public record JoinResult(bool AwaitingBoatSpace, int? InvoiceId, decimal? Total);
/// <summary>
/// For a staff login becoming a member: the member record(s) that already have its email address. Count above 1 means
/// they cannot be told apart (no name given); HasLogin means the one match already has a login of its own.
/// </summary>
public record ExistingMemberDto(string? FirstName, string? LastName, bool HasLogin, int Count);

public record SignupPending(string Email);
public class VerifyRequest
{
    [Required, StringLength(200)] public string Token { get; set; } = "";
    /// <summary>Only when staff signed the person up (see <see cref="VerifyInfo.NeedsPassword"/>).</summary>
    [StringLength(100)] public string? Password { get; set; }
}
public record VerifyInfo(string Email, string FirstName, bool NeedsPassword);
/// <summary>A six-digit code from an email, typed instead of opening its link: online sign-up, or "Forgot your password?".</summary>
public class VerifyCodeRequest
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Required, StringLength(20)] public string Code { get; set; } = "";
}
/// <summary>From the "set your password" link a new login is emailed (family members added with an email address).</summary>
public class SetPasswordRequest
{
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Required, StringLength(1000)] public string Token { get; set; } = "";
    [Required, StringLength(100)] public string Password { get; set; } = "";
}
public class ResendRequest { [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = ""; }
/// <summary>"Forgot your password?" on the sign-in page.</summary>
public class ForgotPasswordRequest { [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = ""; }
/// <summary>
/// After the emailed link. HasMember false: someone joining online, who now fills in the membership application (no invoice
/// yet). HasMember true: someone the club signed up, whose membership and invoice now exist.
/// </summary>
public record SignupResult(string Email, List<string> Roles, bool HasMember, int? InvoiceId, decimal? Total);

// ---- Events and duties
/// <summary>Someone on a duty. Qualified: false when the duty needs a qualification they do not hold (it was added after they went on).</summary>
public record DutyAssignmentDto(int MemberId, string Name, DutyStatus Status, bool Qualified);
/// <summary>A duty on an event. QualificationId and QualificationName: what someone needs to be on it, or null.</summary>
public record EventDutyDto(int DutySlotId, string Role, int RequiredCount, string? Notes, int? QualificationId, string? QualificationName,
    List<DutyAssignmentDto> Assignments);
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
    /// <summary>The qualification someone needs to do the duty, or null.</summary>
    public int? QualificationId { get; set; }
}
public record DefaultDutyDto(string Role, int RequiredCount, string? Notes, int? QualificationId, string? QualificationName);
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
    public int? QualificationId { get; set; }
}

public class DutySlotInput
{
    [Required, StringLength(40)] public string Role { get; set; } = "";
    [Range(1, 20)] public int RequiredCount { get; set; } = 1;
    [StringLength(200)] public string? Notes { get; set; }
    public int? QualificationId { get; set; }
}

public record AssignRequest(int MemberId);
public record DutyStatusRequest(DutyStatus Status);

// ---- Member self-service
public record MyMembership(string Season, string Type, MembershipStatus Status);
/// <summary>A boat on the My boats page (removed boats are not listed). StorageSpace: its latest space and season.</summary>
public record MyBoat(int BoatId, string Name, string? SailNumber, string? BoatClass, int? BoatTypeId, string? BoatTypeName, decimal? StorageFee,
    string? InsurerName, string? InsurancePolicyNumber, DateOnly? InsuranceExpiresOn, string? StorageSpace,
    BoatStatus Status, DateOnly? RequestedOn, string? DeclineReason);
/// <summary>The My boats page. Applying: the member's application to join is waiting for the boat park manager.</summary>
public record MyBoats(List<MyBoat> Boats, List<BoatTypeDto> BoatTypes, bool Applying);
/// <summary>
/// How the signed-in member's membership stands, for the welcome on the home page. NotJoined: a login with no application yet.
/// AwaitingBoatSpace and BoatSpaceDeclined: applied to join with a boat (see <see cref="JoinStage"/>).
/// </summary>
public enum WelcomeStanding { Active, AwaitingPayment, Inactive, NotJoined, AwaitingBoatSpace, BoatSpaceDeclined }

/// <summary>
/// The home page welcome for a signed-in member. Type, Season and EndsOn describe the active membership, or the one awaiting
/// payment or a boat space; they are null when Inactive or NotJoined. RenewalAwaitingPayment: active now, with next season's
/// renewal not yet paid. UnpaidInvoices and AmountOwed: invoices on My invoices with something left to pay. Boats: the member's own boats that are kept at the club or waiting for a space (and, for an
/// applicant, any the boat park could not take).
/// </summary>
public record MyWelcome(string FirstName, string LastName, WelcomeStanding Standing, string? MembershipType, string? Season,
    DateOnly? EndsOn, bool IsLeadMember, bool RenewalAwaitingPayment, List<WelcomeBoat> Boats, int UnpaidInvoices, decimal AmountOwed);

/// <summary>A boat in the home page welcome. Space is its storage space this season, or null if none is allocated.</summary>
public record WelcomeBoat(int BoatId, string Name, string? SailNumber, string? BoatClass, DateOnly? InsuranceExpiresOn,
    InsuranceState Insurance, string? Space, BoatStatus Status, string? DeclineReason);

public record MyProfile(int MemberId, string FirstName, string LastName, string? Email, string? Phone, DateOnly? DateOfBirth,
    DateOnly JoinedOn, string? EmergencyContactName, string? EmergencyContactPhone, string? MedicalNotes,
    string? FamilyName, bool IsLeadMember, AddressDto? Address, List<MyMembership> Memberships,
    int UnpaidInvoices, decimal AmountOwed);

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

/// <summary>
/// A duty on the member's Duties page. Qualification: what it needs, or null. Qualified: the member holds it (or none is needed).
/// SwapOffers: for their own duty with a swap requested, who has accepted.
/// </summary>
public record DutyView(int DutySlotId, DateOnly Date, string EventTitle, string Role, string? Notes, int Required, int Filled, DutyStatus? MyStatus,
    string? Qualification, bool Qualified, List<SwapOfferView> SwapOffers);
/// <summary>A member who has accepted a swap, and which of their duties can be taken in exchange.</summary>
public record SwapOfferView(int MemberId, string Name, List<SwapChoice> Duties);
public record SwapChoice(int DutySlotId, DateOnly Date, string EventTitle, string Role, string? Notes);
/// <summary>
/// Another member's duty with a swap requested. Accepted: this member has accepted and is waiting for the other to choose.
/// HasDutyToSwap: this member has a duty the other could take in exchange.
/// </summary>
public record SwapWantedView(int DutySlotId, DateOnly Date, string EventTitle, string Role, string? Notes, int FromMemberId, string FromName,
    string? Qualification, bool Qualified, bool Accepted, bool HasDutyToSwap);
public record MyDuties(List<DutyView> Mine, List<DutyView> Open, List<SwapWantedView> SwapsWanted);
public record SwapRequest(int FromMemberId);
/// <summary>The duty to take in exchange: one of WithMemberId's.</summary>
public record ChooseSwapRequest(int WithMemberId, int TheirDutySlotId);

// ---- Family (lead member adds the rest of the family)
public record FamilyMemberView(int MemberId, string Name, bool IsLead, DateOnly? DateOfBirth, MembershipStatus? Status);
public record MyFamily(bool HasFamily, string? Name, bool IsLead, string? Address, string? LeadLastName, List<FamilyMemberView> Members,
    string? Notice = null);

public class FamilyMemberInput
{
    [Required, StringLength(80)] public string FirstName { get; set; } = "";
    [Required, StringLength(80)] public string LastName { get; set; } = "";
    public DateOnly? DateOfBirth { get; set; }
    [Required(ErrorMessage = "Choose a gender, or Prefer not to say.")] public Gender? Gender { get; set; }
    [EmailAddress, StringLength(256)] public string? Email { get; set; }
    [StringLength(30)] public string? Phone { get; set; }
    [StringLength(100)] public string? EmergencyContactName { get; set; }
    [StringLength(30)] public string? EmergencyContactPhone { get; set; }
    [StringLength(1000)] public string? MedicalNotes { get; set; }
}

// ---- Club keys
/// <summary>Whether a key's deposit is paid: on no invoice yet (a new member waiting for the boat park), unpaid, paid, or its invoice was voided.</summary>
public enum KeyPayment { NotInvoiced, Unpaid, Paid, Void }

/// <summary>A key as its member sees it on My details.</summary>
public record KeyView(int KeyRequestId, string Holder, decimal Deposit, KeyStatus Status, KeyPayment Payment, int? InvoiceId,
    DateOnly OrderedOn, string? KeyNumber, DateOnly? HandedOverOn, DateOnly? ReturnedOn, DateOnly? RefundedOn);

/// <summary>The member's keys, and whether they can order another (with the reason when not).</summary>
public record MyKeys(decimal Deposit, bool CanOrder, string? CannotOrder, List<KeyView> Keys);

/// <summary>A key on the office Keys page. CanRefundOnline: the deposit was paid through GoCardless, which can refund it.</summary>
public record KeyRow(int KeyRequestId, int MemberId, string Holder, string? BilledTo, decimal Deposit, KeyStatus Status,
    KeyPayment Payment, int? InvoiceId, DateOnly OrderedOn, string? KeyNumber, DateOnly? HandedOverOn, DateOnly? ReturnedOn,
    DateOnly? RefundedOn, PaymentMethod? RefundMethod, string? RefundReference, string? Notes, bool CanRefundOnline);

public class HandOverKeyInput
{
    [StringLength(30)] public string? KeyNumber { get; set; }
    public DateOnly? On { get; set; }
}
public class ReturnKeyInput { public DateOnly? On { get; set; } }
/// <summary>A deposit paid back outside the app (bank transfer, cash or cheque).</summary>
public class ManualRefundInput
{
    public PaymentMethod Method { get; set; } = PaymentMethod.Bacs;
    public DateOnly? On { get; set; }
    [StringLength(100)] public string? Reference { get; set; }
}
// ---- Donations
/// <summary>A donation as its donor sees it on My details. Payment comes from its invoice, as for a key deposit.</summary>
public record DonationView(int DonationId, decimal Amount, DateOnly MadeOn, bool GiftAid, KeyPayment Payment, int? InvoiceId);
/// <summary>The member's donations. HasAddress: Gift Aid can be declared (HMRC needs the donor's home address).</summary>
public record MyDonations(bool HasAddress, List<DonationView> Donations);
public class DonationInput
{
    [Range(typeof(decimal), "1", "10000", ErrorMessage = Donations.AmountMessage)] public decimal Amount { get; set; }
    /// <summary>The donor declares they are a UK taxpayer and want the club to claim Gift Aid on this donation.</summary>
    public bool GiftAid { get; set; }
}

/// <summary>Which donations the office Donations page lists. GiftAid: paid with Gift Aid declared, the ones to claim.</summary>
public enum DonationFilter { All, Paid, GiftAid }
/// <summary>
/// A donation on the office Donations page. Date: when it was paid, or when it was made if not paid yet. The Gift Aid name
/// and address are as the donor declared them.
/// </summary>
public record DonationRow(int DonationId, int MemberId, string Donor, DateOnly MadeOn, DateOnly? PaidOn, DateOnly Date, decimal Amount,
    bool GiftAid, decimal GiftAidAmount, KeyPayment Payment, int? InvoiceId, string? GiftAidFirstName, string? GiftAidLastName,
    string? GiftAidHouse, string? GiftAidAddress, string? GiftAidPostcode);
/// <summary>Totals cover the donations listed. GiftAidToClaim: 25% of those paid with Gift Aid.</summary>
public record DonationReport(DateOnly From, DateOnly To, List<DonationRow> Donations, decimal Total, decimal PaidTotal,
    decimal GiftAidDonated, decimal GiftAidToClaim);

public record KeySettings(decimal KeyDeposit);
public class KeySettingsInput
{
    [Range(0, 1000, ErrorMessage = "Enter a deposit between £0 and £1,000.")] public decimal KeyDeposit { get; set; }
}

// ---- Public site: menus, pages and documents
/// <summary>A menu item as the public site shows it. Href is null for an item that only opens its sub-menu.</summary>
public record SiteMenuNode(int Id, string Label, string? Href, bool External, List<SiteMenuNode> Children);
public record SitePageDto(int Id, string Label, string Content);
/// <summary>A home page carousel picture as the public site shows it.</summary>
public record CarouselPictureDto(string Url, string Description);
public record SiteDto(List<SiteMenuNode> Top, List<SiteMenuNode> Left, SitePageDto? Home, List<CarouselPictureDto> Pictures);

public record SiteMenuItemDto(int Id, int? ParentId, string Label, int SortOrder, MenuPlacement Placement, bool IsVisible,
    MenuItemKind Kind, string? Url, int? SiteDocumentId, int? ArticleId, string? Content, bool ShowOnHomePage, bool MembersOnly);

public class SiteMenuItemInput
{
    public int? ParentId { get; set; }
    [Required, StringLength(60)] public string Label { get; set; } = "";
    public MenuPlacement Placement { get; set; } = MenuPlacement.Top;
    public bool IsVisible { get; set; } = true;
    public MenuItemKind Kind { get; set; } = MenuItemKind.None;
    [StringLength(500)] public string? Url { get; set; }
    public int? SiteDocumentId { get; set; }
    public int? ArticleId { get; set; }
    [StringLength(20000)] public string? Content { get; set; }
    public bool ShowOnHomePage { get; set; }
    /// <summary>Shown, with its sub-items, only to current members and staff.</summary>
    public bool MembersOnly { get; set; }
}

public record MoveMenuItemRequest(bool Up);

// ---- Articles (documents written in the app, in sections)
/// <summary>One row on the Articles screen. UsedBy counts the menu items that show it.</summary>
public record ArticleSummaryDto(int Id, string Title, ArticleLayout Layout, int Sections, int UsedBy, DateTime UpdatedAt);
public record ArticleSectionDto(int Id, string Subtitle, string Body, string? PictureUrl, string PictureDescription, string? PictureFileName, long PictureSize);
public record ArticleDto(int Id, string Title, ArticleLayout Layout, List<ArticleSectionDto> Sections, int UsedBy, DateTime UpdatedAt);
/// <summary>An article as the public site shows it. Heading is the title, or the menu item's name when it has none.</summary>
public record SiteArticleDto(string Heading, ArticleLayout Layout, List<SiteArticleSectionDto> Sections);
public record SiteArticleSectionDto(string Subtitle, string Body, string? PictureUrl, string PictureDescription);

public class ArticleInput
{
    [StringLength(120, ErrorMessage = "Keep the title to 120 characters.")] public string Title { get; set; } = "";
    public ArticleLayout Layout { get; set; } = ArticleLayout.Expanded;
    /// <summary>Every section, in order. Sections left out are deleted (with their pictures); ones without an Id are new.</summary>
    [MaxLength(100, ErrorMessage = "An article can have at most 100 sections.")]
    public List<ArticleSectionInput> Sections { get; set; } = [];
}
public class ArticleSectionInput
{
    public int? Id { get; set; }
    [StringLength(150, ErrorMessage = "Keep each sub-title to 150 characters.")] public string Subtitle { get; set; } = "";
    [StringLength(20000, ErrorMessage = "Keep each section's text to 20000 characters.")] public string Body { get; set; } = "";
    [StringLength(200, ErrorMessage = "Keep each picture description to 200 characters.")] public string PictureDescription { get; set; } = "";
}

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
