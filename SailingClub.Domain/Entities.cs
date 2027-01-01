using System.ComponentModel.DataAnnotations;
namespace SailingClub.Domain;

public enum MemberStatus : byte { Active = 1, Lapsed = 2, Resigned = 3 }
/// <summary>As the member chose to give it. A member with none recorded has a null Gender.</summary>
public enum Gender : byte { Female = 1, Male = 2, PreferNotToSay = 3 }
/// <summary>
/// AwaitingBoatSpace: a new member asked for a boat space when joining. No invoice yet: it is issued when the boat park
/// manager allocates a space (or, if there is no space, when the applicant chooses to join without one).
/// </summary>
public enum MembershipStatus : byte { Pending = 1, Active = 2, Expired = 3, Cancelled = 4, AwaitingBoatSpace = 5 }
/// <summary>
/// Stored: kept at the club, and charged storage each season. Requested: waiting for the boat park manager to allocate a space
/// (not charged). Declined: the boat park had no space. Removed: the owner took it away; not charged again.
/// </summary>
public enum BoatStatus : byte { Stored = 1, Requested = 2, Declined = 3, Removed = 4 }
public enum InvoiceStatus : byte { Draft = 1, Issued = 2, PartPaid = 3, Paid = 4, Void = 5 }
public enum PaymentMethod : byte { Cash = 1, Bacs = 2, Card = 3, Cheque = 4, GoCardless = 5 }
/// <summary>
/// Started: the member was sent to GoCardless. Submitted: they approved it and GoCardless is collecting it.
/// Collected: the money arrived and a Payment was recorded. ChargedBack: collected, then reversed (the Payment was removed).
/// </summary>
public enum GoCardlessPaymentStatus : byte { Started = 1, Submitted = 2, Collected = 3, Failed = 4, Cancelled = 5, ChargedBack = 6 }
public enum DutyStatus : byte { Assigned = 1, Offered = 2, Completed = 3, NoShow = 4 }
public enum DiscountKind : byte { Fixed = 1, Percent = 2 }

public class Household
{
    public int HouseholdId { get; set; }
    public string Name { get; set; } = "";
    public List<Member> Members { get; set; } = [];
}

/// <summary>A place people live. Shared: several members (flatmates, a family, a couple on separate memberships) can point at one row.</summary>
public class Address
{
    public int AddressId { get; set; }
    public string Line1 { get; set; } = "";
    public string? Line2 { get; set; }
    public string? City { get; set; }
    public string? Postcode { get; set; }
    public List<Member> Members { get; set; } = [];
}

public class Member
{
    public int MemberId { get; set; }
    public int? HouseholdId { get; set; }
    public Household? Household { get; set; }
    public int? AddressId { get; set; }
    public Address? Address { get; set; }
    public string? IdentityUserId { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    /// <summary>Null: not recorded.</summary>
    public Gender? Gender { get; set; }
    public DateOnly JoinedOn { get; set; }
    public MemberStatus Status { get; set; } = MemberStatus.Active;
    public string? EmergencyContactName { get; set; }
    public string? EmergencyContactPhone { get; set; }
    public string? MedicalNotes { get; set; }
    // One per household: the person invoiced for household memberships.
    public bool IsBillingContact { get; set; }
    /// <summary>
    /// Honorary member: the renewal run charges nothing for their membership when it is their own (an individual type).
    /// A family membership is charged as usual. Boat storage is always charged. Only an Admin may change it.
    /// </summary>
    public bool IsHonorary { get; set; }
    /// <summary>
    /// Toddbrook member: the renewal run charges nothing for their own membership, or for their family's when they are the
    /// lead member who is billed. Boat storage is always charged. Only an Admin may change it.
    /// </summary>
    public bool IsToddbrook { get; set; }
    /// <summary>
    /// In full-time education: may stay on a type that allows students (Junior) past its top age. Ticked on the join form or by
    /// staff on the member's record; staff untick it when the member leaves education.
    /// </summary>
    public bool InFullTimeEducation { get; set; }
    [Timestamp] public byte[] RowVersion { get; set; } = [];
    public List<Membership> Memberships { get; set; } = [];
    /// <summary>The qualifications the member holds. Members keep the list themselves, on Account.</summary>
    public List<MemberQualification> Qualifications { get; set; } = [];
    /// <summary>The club groups the member belongs to, such as the Sailing Committee. Staff keep them on the Groups screen.</summary>
    public List<GroupMember> Groups { get; set; } = [];
}

/// <summary>
/// A qualification a member can hold, such as RYA Powerboat Level 2 or First Aid. The Admin keeps the list. A duty may need
/// one, and then only members who hold it can be put on that duty. A retired one (IsActive false) cannot be newly chosen.
/// </summary>
public class Qualification
{
    public int QualificationId { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

/// <summary>A qualification a member holds.</summary>
public class MemberQualification
{
    public int MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public int QualificationId { get; set; }
    public Qualification Qualification { get; set; } = null!;
}

/// <summary>
/// A group of members, such as the Sailing Committee or the Social Committee. Admin and Secretary keep the groups and who is in
/// them on the Groups screen; members see theirs on Account.
/// </summary>
public class ClubGroup
{
    public int ClubGroupId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<GroupMember> Members { get; set; } = [];
}

/// <summary>A member in a group. Position: their role in it, such as Chair or Treasurer, or null.</summary>
public class GroupMember
{
    public int ClubGroupId { get; set; }
    public ClubGroup Group { get; set; } = null!;
    public int MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public string? Position { get; set; }
}

public class MembershipType
{
    public int MembershipTypeId { get; set; }
    public string Name { get; set; } = "";
    public decimal AnnualFee { get; set; }
    public byte? MinAge { get; set; }
    public byte? MaxAge { get; set; }
    /// <summary>
    /// For retired people: the lower age limit is reaching UK State Pension age (see <see cref="StatePensionAge"/>), which
    /// depends on the date of birth. MinAge is then not used (and kept null).
    /// </summary>
    public bool FromStatePensionAge { get; set; }
    /// <summary>
    /// Older members in full-time education may have it too (the constitution's Junior: "under 18, or in full-time education"):
    /// MaxAge is then not checked for a member with <see cref="Member.InFullTimeEducation"/>.
    /// </summary>
    public bool AllowsStudents { get; set; }
    public bool IsHousehold { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Whether the type has any age limit, so needs a date of birth.</summary>
    public bool HasAgeLimit => MinAge is not null || MaxAge is not null || FromStatePensionAge;

    /// <summary>
    /// The day ages are counted on for a membership year: 1 January of the year it starts in, as the constitution's membership
    /// categories say ("over 18 on 1 January"), so a member keeps their category for the whole year.
    /// </summary>
    public static DateOnly AgeDay(DateOnly seasonStart) => new(seasonStart.Year, 1, 1);

    /// <summary>
    /// Whether someone born on <paramref name="dateOfBirth"/> fits the type's age limits for the membership year starting
    /// <paramref name="seasonStart"/>. MinAge and MaxAge are checked on <see cref="AgeDay"/>; State Pension age (a bye-law, not a
    /// category) on <paramref name="on"/>, the joining day or the start of the year. A student is not held to MaxAge if the type allows it.
    /// </summary>
    public bool AgeFits(DateOnly dateOfBirth, DateOnly seasonStart, DateOnly on, bool student = false)
    {
        var age = PricingRules.AgeOn(dateOfBirth, AgeDay(seasonStart));
        if (FromStatePensionAge ? !StatePensionAge.HasReached(dateOfBirth, on) : MinAge is not null && age < MinAge) return false;
        return MaxAge is null || age <= MaxAge || (student && AllowsStudents);
    }

    /// <summary>
    /// Optional words on who the type is for, set on the Membership types screen. Shown on the membership information page
    /// (instead of the wording made from the ages and family setting) and as a tooltip on the join form's list of types.
    /// </summary>
    public string? Description { get; set; }
}

public class Season
{
    public int SeasonId { get; set; }
    public string Name { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public DateOnly? RenewalOpensOn { get; set; }
}

public class Membership
{
    public int MembershipId { get; set; }
    public int MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public int SeasonId { get; set; }
    public Season Season { get; set; } = null!;
    public int MembershipTypeId { get; set; }
    public MembershipType MembershipType { get; set; } = null!;
    public MembershipStatus Status { get; set; }
    // The invoice that bills this membership (shared by everyone on a household membership).
    public int? InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
}

public class Invoice
{
    public int InvoiceId { get; set; }
    public int MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public int? SeasonId { get; set; }
    public DateOnly IssuedOn { get; set; }
    public DateOnly DueOn { get; set; }
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Issued;
    public string? VoidReason { get; set; }
    public DateOnly? VoidedOn { get; set; }
    public List<InvoiceLine> Lines { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];
    // Computed, never stored: avoids drift between lines, payments and balance.
    public decimal Total => Lines.Sum(l => l.Amount);
    public decimal Paid => Payments.Sum(p => p.Amount);
    public decimal Balance => Total - Paid;
}

public class InvoiceLine
{
    public int InvoiceLineId { get; set; }
    public int InvoiceId { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
}

public class Payment
{
    public int PaymentId { get; set; }
    public int InvoiceId { get; set; }
    public DateOnly PaidOn { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public string? Reference { get; set; }
    /// <summary>The payment provider's ID (e.g. GoCardless "PM..."). Unique, so a repeated webhook cannot record the same payment twice.</summary>
    public string? ExternalId { get; set; }
}

/// <summary>One attempt to pay an invoice online through GoCardless (a billing request, then the payment it creates).</summary>
public class GoCardlessPayment
{
    public int GoCardlessPaymentId { get; set; }
    public int InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public decimal Amount { get; set; }
    public GoCardlessPaymentStatus Status { get; set; } = GoCardlessPaymentStatus.Started;
    public string? BillingRequestId { get; set; }
    public string? PaymentId { get; set; }
    public DateTime CreatedAt { get; set; }   // UTC
    public DateTime UpdatedAt { get; set; }   // UTC
}

/// <summary>A webhook event already handled. Providers may deliver the same event more than once.</summary>
public class ProcessedWebhookEvent
{
    public string EventId { get; set; } = "";
    public string ResourceType { get; set; } = "";
    public string Action { get; set; } = "";
    public DateTime ProcessedAt { get; set; } // UTC
}

public class DiscountCategory
{
    public int DiscountCategoryId { get; set; }
    public string Name { get; set; } = "";
    public DiscountKind Kind { get; set; }
    /// <summary>Pounds when Fixed, percent (0-100) when Percent.</summary>
    public decimal Amount { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Sailing dinghy, paddleboard, kayak, canoe, skull. Each type carries the yearly storage fee charged for a boat of that type.</summary>
public class BoatType
{
    public int BoatTypeId { get; set; }
    public string Name { get; set; } = "";
    public decimal AnnualStorageFee { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Boat
{
    public int BoatId { get; set; }
    public int OwnerMemberId { get; set; }
    public Member Owner { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? SailNumber { get; set; }
    public string? BoatClass { get; set; }
    /// <summary>Null only for boats that existed before types were introduced; staff are asked to set it.</summary>
    public int? BoatTypeId { get; set; }
    public BoatType? BoatType { get; set; }
    // Each boat carries its own insurance.
    public string? InsurerName { get; set; }
    public string? InsurancePolicyNumber { get; set; }
    public DateOnly? InsuranceExpiresOn { get; set; }
    /// <summary>Only Stored boats are charged storage (see BoatCharges and the renewal run).</summary>
    public BoatStatus Status { get; set; } = BoatStatus.Stored;
    /// <summary>When the owner asked for a space (members and people joining). Null for boats staff added.</summary>
    public DateOnly? RequestedOn { get; set; }
    /// <summary>The boat park manager's reason, when there was no space.</summary>
    public string? DeclineReason { get; set; }
    public DateOnly? RemovedOn { get; set; }
}

/// <summary>Records that a boat's storage fee for a season is on an invoice line, so it is never billed twice.</summary>
public class BoatStorageCharge
{
    public int BoatStorageChargeId { get; set; }
    public int BoatId { get; set; }
    public Boat Boat { get; set; } = null!;
    public int SeasonId { get; set; }
    public Season Season { get; set; } = null!;
    public int InvoiceLineId { get; set; }
    public InvoiceLine InvoiceLine { get; set; } = null!;
}

public class StorageSpace
{
    public int StorageSpaceId { get; set; }
    public string Code { get; set; } = "";
    public string? Area { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>
    /// A rack (Rack 1, 2 and 3 on the boat park map) holds a list of boats, any number of them in a season, rather than one.
    /// Set from the map ("rack": true) by "Match spaces to the map".
    /// </summary>
    public bool IsRack { get; set; }
}

public class StorageAllocation
{
    public int StorageAllocationId { get; set; }
    public int StorageSpaceId { get; set; }
    public StorageSpace Space { get; set; } = null!;
    public int BoatId { get; set; }
    public Boat Boat { get; set; } = null!;
    public int SeasonId { get; set; }
    public Season Season { get; set; } = null!;
}

/// <summary>A kind of event (club race day, work party, social...) with the duties it normally needs.</summary>
public class EventType
{
    public int EventTypeId { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public List<EventTypeDuty> DefaultDuties { get; set; } = [];
}

/// <summary>A duty an event type needs by default. Copied onto each event when it is scheduled; later changes here do not touch existing events.</summary>
public class EventTypeDuty
{
    public int EventTypeDutyId { get; set; }
    public int EventTypeId { get; set; }
    public EventType EventType { get; set; } = null!;
    public string Role { get; set; } = "";
    public int RequiredCount { get; set; } = 1;
    public string? Notes { get; set; }
    /// <summary>The qualification needed to do this duty, if any. Copied onto events with the duty.</summary>
    public int? QualificationId { get; set; }
    public Qualification? Qualification { get; set; }
}

/// <summary>An event on the club calendar, on one day. Its Duties start as a copy of the event type's defaults and can then be changed freely.</summary>
public class ClubEvent
{
    public int ClubEventId { get; set; }
    public string Title { get; set; } = "";
    public DateOnly Date { get; set; }
    /// <summary>Optional start time as HH:mm.</summary>
    public string? StartTime { get; set; }
    public string? Notes { get; set; }
    public int EventTypeId { get; set; }
    public EventType EventType { get; set; } = null!;
    public List<DutySlot> Duties { get; set; } = [];
}

/// <summary>A duty needed at one event.</summary>
public class DutySlot
{
    public int DutySlotId { get; set; }
    public int ClubEventId { get; set; }
    public ClubEvent ClubEvent { get; set; } = null!;
    public string Role { get; set; } = "";
    public int RequiredCount { get; set; } = 1;
    public string? Notes { get; set; }
    /// <summary>The qualification needed to be on this duty, if any. Only members who hold it can be put on it.</summary>
    public int? QualificationId { get; set; }
    public Qualification? Qualification { get; set; }
    public List<DutyAssignment> Assignments { get; set; } = [];
}

public class DutyAssignment
{
    public int DutySlotId { get; set; }
    public DutySlot Slot { get; set; } = null!;
    public int MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public DutyStatus Status { get; set; } = DutyStatus.Assigned;
    /// <summary>Members willing to swap one of their duties for this one, while it is Offered (a swap has been requested).</summary>
    public List<DutySwapOffer> SwapOffers { get; set; } = [];
}

/// <summary>
/// A member who has accepted a swap request (DutySlotId and MemberId: the duty and who asked). Nothing moves until the member
/// who asked chooses one of OfferedBy's duties in exchange.
/// </summary>
public class DutySwapOffer
{
    public int DutySlotId { get; set; }
    public int MemberId { get; set; }
    public DutyAssignment Assignment { get; set; } = null!;
    public int OfferedByMemberId { get; set; }
    public Member OfferedBy { get; set; } = null!;
}

/// <summary>A sign-up waiting for its email address to be confirmed. Nothing else is created until the link is used.</summary>
public class PendingSignup
{
    public int PendingSignupId { get; set; }
    public string Email { get; set; } = "";
    /// <summary>SHA-256 of the emailed token; the token itself is never stored.</summary>
    public string TokenHash { get; set; } = "";
    /// <summary>
    /// The hashed password from the public sign-up form. Null when staff signed the person up: the new member then chooses
    /// a password when they open the emailed link.
    /// </summary>
    public string? PasswordHash { get; set; }
    /// <summary>
    /// SHA-256 of the short code sent alongside the link (online sign-ups only), so the person can confirm in the tab they
    /// signed up in. Null when there is no code, or it was used up by too many wrong tries.
    /// </summary>
    public string? CodeHash { get; set; }
    /// <summary>Wrong (or any) tries at the current code. Reset when a new code is sent.</summary>
    public int CodeAttempts { get; set; }
    /// <summary>The sign-up form (without the password) as JSON.</summary>
    public string PayloadJson { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime LastSentAtUtc { get; set; }
}

/// <summary>
/// A club key on deposit. Ordered: the deposit is (or will be) on an invoice, the key not yet handed over. HandedOver: the
/// member has it. Returned: brought back, deposit still to refund. Refunded: deposit paid back. Cancelled: never handed
/// over and nothing paid (the order was cancelled or its invoice voided).
/// </summary>
public enum KeyStatus : byte { Ordered = 1, HandedOver = 2, Returned = 3, Refunded = 4, Cancelled = 5 }

/// <summary>One key ordered by (and lent to) a member. Its deposit is billed to the family's lead member like other charges.</summary>
public class KeyRequest
{
    public int KeyRequestId { get; set; }
    public int MemberId { get; set; }
    public Member Member { get; set; } = null!;
    /// <summary>The deposit charged when it was ordered, so the refund matches even if the club's deposit changes.</summary>
    public decimal Deposit { get; set; }
    public KeyStatus Status { get; set; } = KeyStatus.Ordered;
    public DateOnly OrderedOn { get; set; }
    /// <summary>The deposit's invoice line. Null while a new member's invoice waits for the boat park's decision.</summary>
    public int? InvoiceLineId { get; set; }
    public InvoiceLine? InvoiceLine { get; set; }
    /// <summary>Which key was handed over (the number stamped on it), if the club numbers them.</summary>
    public string? KeyNumber { get; set; }
    public DateOnly? HandedOverOn { get; set; }
    public DateOnly? ReturnedOn { get; set; }
    public DateOnly? RefundedOn { get; set; }
    public PaymentMethod? RefundMethod { get; set; }
    public string? RefundReference { get; set; }
    /// <summary>The GoCardless refund ("RF..."), when the deposit went back through GoCardless.</summary>
    public string? GoCardlessRefundId { get; set; }
    /// <summary>GoCardless refunds tried so far: part of each attempt's idempotency key, so a retry after a failed refund is a new refund.</summary>
    public int RefundAttempts { get; set; }
    /// <summary>Anything worth knowing, e.g. that a GoCardless refund failed.</summary>
    public string? Notes { get; set; }
}

/// <summary>
/// A donation to the club, made by a member on the join form (it goes on the joining invoice) or from My details (its own
/// invoice). Billed to the donor themselves, never to the family's lead member, because a Gift Aid declaration is the
/// donor's own. Whether it is paid comes from its invoice.
/// </summary>
public class Donation
{
    public int DonationId { get; set; }
    public int MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public decimal Amount { get; set; }
    public DateOnly MadeOn { get; set; }
    /// <summary>The donor declared they are a UK taxpayer and asked the club to claim Gift Aid on this donation.</summary>
    public bool GiftAid { get; set; }
    /// <summary>
    /// The donor's name and home address when the Gift Aid declaration was made: HMRC needs them for the claim, and the
    /// member's address can change later. Null without Gift Aid.
    /// </summary>
    public string? GiftAidFirstName { get; set; }
    public string? GiftAidLastName { get; set; }
    /// <summary>HMRC's "house name or number": the number that starts the first address line, or else that whole line.</summary>
    public string? GiftAidHouse { get; set; }
    public string? GiftAidAddress { get; set; }
    public string? GiftAidPostcode { get; set; }
    /// <summary>The donation's invoice line. Null while a new member's invoice waits for the boat park's decision.</summary>
    public int? InvoiceLineId { get; set; }
    public InvoiceLine? InvoiceLine { get; set; }
}

/// <summary>Club-wide settings an admin can change. One row; when there is none yet the defaults apply.</summary>
public class ClubSettings
{
    public int ClubSettingsId { get; set; }
    public decimal KeyDeposit { get; set; } = DefaultKeyDeposit;
    public const decimal DefaultKeyDeposit = 40m;
}
