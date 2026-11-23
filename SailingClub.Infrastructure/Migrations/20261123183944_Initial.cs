using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SailingClub.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261123183944_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Addresses",
            columns: table => new
            {
                AddressId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Line1 = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                Line2 = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                City = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                Postcode = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Addresses", x => x.AddressId);
            });

        migrationBuilder.CreateTable(
            name: "AspNetRoles",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                NormalizedName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoles", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUsers",
            columns: table => new
            {
                Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                NormalizedUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                EmailConfirmed = table.Column<bool>(type: "bit", nullable: false),
                PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                SecurityStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                PhoneNumber = table.Column<string>(type: "nvarchar(max)", nullable: true),
                PhoneNumberConfirmed = table.Column<bool>(type: "bit", nullable: false),
                TwoFactorEnabled = table.Column<bool>(type: "bit", nullable: false),
                LockoutEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LockoutEnabled = table.Column<bool>(type: "bit", nullable: false),
                AccessFailedCount = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUsers", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "BoatTypes",
            columns: table => new
            {
                BoatTypeId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                AnnualStorageFee = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BoatTypes", x => x.BoatTypeId);
            });

        migrationBuilder.CreateTable(
            name: "DiscountCategories",
            columns: table => new
            {
                DiscountCategoryId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                Kind = table.Column<byte>(type: "tinyint", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DiscountCategories", x => x.DiscountCategoryId);
            });

        migrationBuilder.CreateTable(
            name: "EventTypes",
            columns: table => new
            {
                EventTypeId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventTypes", x => x.EventTypeId);
            });

        migrationBuilder.CreateTable(
            name: "Households",
            columns: table => new
            {
                HouseholdId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Households", x => x.HouseholdId);
            });

        migrationBuilder.CreateTable(
            name: "MembershipTypes",
            columns: table => new
            {
                MembershipTypeId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                AnnualFee = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                MinAge = table.Column<byte>(type: "tinyint", nullable: true),
                MaxAge = table.Column<byte>(type: "tinyint", nullable: true),
                IsHousehold = table.Column<bool>(type: "bit", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MembershipTypes", x => x.MembershipTypeId);
            });

        migrationBuilder.CreateTable(
            name: "PendingSignups",
            columns: table => new
            {
                PendingSignupId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: false),
                PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                LastSentAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PendingSignups", x => x.PendingSignupId);
            });

        migrationBuilder.CreateTable(
            name: "Seasons",
            columns: table => new
            {
                SeasonId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                RenewalOpensOn = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Seasons", x => x.SeasonId);
            });

        migrationBuilder.CreateTable(
            name: "StorageSpaces",
            columns: table => new
            {
                StorageSpaceId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Area = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                IsActive = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StorageSpaces", x => x.StorageSpaceId);
            });

        migrationBuilder.CreateTable(
            name: "AspNetRoleClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                RoleId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserClaims",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                table.ForeignKey(
                    name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserLogins",
            columns: table => new
            {
                LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ProviderKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                table.ForeignKey(
                    name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserRoles",
            columns: table => new
            {
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                RoleId = table.Column<string>(type: "nvarchar(450)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                    column: x => x.RoleId,
                    principalTable: "AspNetRoles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AspNetUserTokens",
            columns: table => new
            {
                UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                table.ForeignKey(
                    name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ClubEvents",
            columns: table => new
            {
                ClubEventId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Date = table.Column<DateOnly>(type: "date", nullable: false),
                StartTime = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: true),
                Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                EventTypeId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClubEvents", x => x.ClubEventId);
                table.ForeignKey(
                    name: "FK_ClubEvents_EventTypes_EventTypeId",
                    column: x => x.EventTypeId,
                    principalTable: "EventTypes",
                    principalColumn: "EventTypeId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "EventTypeDuties",
            columns: table => new
            {
                EventTypeDutyId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                EventTypeId = table.Column<int>(type: "int", nullable: false),
                Role = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                RequiredCount = table.Column<int>(type: "int", nullable: false),
                Notes = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EventTypeDuties", x => x.EventTypeDutyId);
                table.ForeignKey(
                    name: "FK_EventTypeDuties_EventTypes_EventTypeId",
                    column: x => x.EventTypeId,
                    principalTable: "EventTypes",
                    principalColumn: "EventTypeId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Members",
            columns: table => new
            {
                MemberId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                HouseholdId = table.Column<int>(type: "int", nullable: true),
                AddressId = table.Column<int>(type: "int", nullable: true),
                IdentityUserId = table.Column<string>(type: "nvarchar(max)", nullable: true),
                FirstName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                LastName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                JoinedOn = table.Column<DateOnly>(type: "date", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                EmergencyContactName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                EmergencyContactPhone = table.Column<string>(type: "nvarchar(max)", nullable: true),
                MedicalNotes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                IsBillingContact = table.Column<bool>(type: "bit", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Members", x => x.MemberId);
                table.ForeignKey(
                    name: "FK_Members_Addresses_AddressId",
                    column: x => x.AddressId,
                    principalTable: "Addresses",
                    principalColumn: "AddressId");
                table.ForeignKey(
                    name: "FK_Members_Households_HouseholdId",
                    column: x => x.HouseholdId,
                    principalTable: "Households",
                    principalColumn: "HouseholdId");
            });

        migrationBuilder.CreateTable(
            name: "DutySlots",
            columns: table => new
            {
                DutySlotId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                ClubEventId = table.Column<int>(type: "int", nullable: false),
                Role = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                RequiredCount = table.Column<int>(type: "int", nullable: false),
                Notes = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DutySlots", x => x.DutySlotId);
                table.ForeignKey(
                    name: "FK_DutySlots_ClubEvents_ClubEventId",
                    column: x => x.ClubEventId,
                    principalTable: "ClubEvents",
                    principalColumn: "ClubEventId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Boats",
            columns: table => new
            {
                BoatId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                OwnerMemberId = table.Column<int>(type: "int", nullable: false),
                Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                SailNumber = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                BoatClass = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                BoatTypeId = table.Column<int>(type: "int", nullable: true),
                InsurerName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                InsurancePolicyNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                InsuranceExpiresOn = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Boats", x => x.BoatId);
                table.ForeignKey(
                    name: "FK_Boats_BoatTypes_BoatTypeId",
                    column: x => x.BoatTypeId,
                    principalTable: "BoatTypes",
                    principalColumn: "BoatTypeId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Boats_Members_OwnerMemberId",
                    column: x => x.OwnerMemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Invoices",
            columns: table => new
            {
                InvoiceId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                MemberId = table.Column<int>(type: "int", nullable: false),
                SeasonId = table.Column<int>(type: "int", nullable: true),
                IssuedOn = table.Column<DateOnly>(type: "date", nullable: false),
                DueOn = table.Column<DateOnly>(type: "date", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                VoidReason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                VoidedOn = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Invoices", x => x.InvoiceId);
                table.ForeignKey(
                    name: "FK_Invoices_Members_MemberId",
                    column: x => x.MemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "DutyAssignments",
            columns: table => new
            {
                DutySlotId = table.Column<int>(type: "int", nullable: false),
                MemberId = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DutyAssignments", x => new { x.DutySlotId, x.MemberId });
                table.ForeignKey(
                    name: "FK_DutyAssignments_DutySlots_DutySlotId",
                    column: x => x.DutySlotId,
                    principalTable: "DutySlots",
                    principalColumn: "DutySlotId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_DutyAssignments_Members_MemberId",
                    column: x => x.MemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "StorageAllocations",
            columns: table => new
            {
                StorageAllocationId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                StorageSpaceId = table.Column<int>(type: "int", nullable: false),
                BoatId = table.Column<int>(type: "int", nullable: false),
                SeasonId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StorageAllocations", x => x.StorageAllocationId);
                table.ForeignKey(
                    name: "FK_StorageAllocations_Boats_BoatId",
                    column: x => x.BoatId,
                    principalTable: "Boats",
                    principalColumn: "BoatId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_StorageAllocations_Seasons_SeasonId",
                    column: x => x.SeasonId,
                    principalTable: "Seasons",
                    principalColumn: "SeasonId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_StorageAllocations_StorageSpaces_StorageSpaceId",
                    column: x => x.StorageSpaceId,
                    principalTable: "StorageSpaces",
                    principalColumn: "StorageSpaceId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "InvoiceLines",
            columns: table => new
            {
                InvoiceLineId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                InvoiceId = table.Column<int>(type: "int", nullable: false),
                Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Amount = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InvoiceLines", x => x.InvoiceLineId);
                table.ForeignKey(
                    name: "FK_InvoiceLines_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "InvoiceId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Memberships",
            columns: table => new
            {
                MembershipId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                MemberId = table.Column<int>(type: "int", nullable: false),
                SeasonId = table.Column<int>(type: "int", nullable: false),
                MembershipTypeId = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                InvoiceId = table.Column<int>(type: "int", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Memberships", x => x.MembershipId);
                table.ForeignKey(
                    name: "FK_Memberships_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "InvoiceId");
                table.ForeignKey(
                    name: "FK_Memberships_Members_MemberId",
                    column: x => x.MemberId,
                    principalTable: "Members",
                    principalColumn: "MemberId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Memberships_MembershipTypes_MembershipTypeId",
                    column: x => x.MembershipTypeId,
                    principalTable: "MembershipTypes",
                    principalColumn: "MembershipTypeId",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Memberships_Seasons_SeasonId",
                    column: x => x.SeasonId,
                    principalTable: "Seasons",
                    principalColumn: "SeasonId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Payments",
            columns: table => new
            {
                PaymentId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                InvoiceId = table.Column<int>(type: "int", nullable: false),
                PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(9,2)", precision: 9, scale: 2, nullable: false),
                Method = table.Column<byte>(type: "tinyint", nullable: false),
                Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Payments", x => x.PaymentId);
                table.ForeignKey(
                    name: "FK_Payments_Invoices_InvoiceId",
                    column: x => x.InvoiceId,
                    principalTable: "Invoices",
                    principalColumn: "InvoiceId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "BoatStorageCharges",
            columns: table => new
            {
                BoatStorageChargeId = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                BoatId = table.Column<int>(type: "int", nullable: false),
                SeasonId = table.Column<int>(type: "int", nullable: false),
                InvoiceLineId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BoatStorageCharges", x => x.BoatStorageChargeId);
                table.ForeignKey(
                    name: "FK_BoatStorageCharges_Boats_BoatId",
                    column: x => x.BoatId,
                    principalTable: "Boats",
                    principalColumn: "BoatId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BoatStorageCharges_InvoiceLines_InvoiceLineId",
                    column: x => x.InvoiceLineId,
                    principalTable: "InvoiceLines",
                    principalColumn: "InvoiceLineId",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BoatStorageCharges_Seasons_SeasonId",
                    column: x => x.SeasonId,
                    principalTable: "Seasons",
                    principalColumn: "SeasonId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Addresses_Postcode",
            table: "Addresses",
            column: "Postcode");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetRoleClaims_RoleId",
            table: "AspNetRoleClaims",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "RoleNameIndex",
            table: "AspNetRoles",
            column: "NormalizedName",
            unique: true,
            filter: "[NormalizedName] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserClaims_UserId",
            table: "AspNetUserClaims",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserLogins_UserId",
            table: "AspNetUserLogins",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUserRoles_RoleId",
            table: "AspNetUserRoles",
            column: "RoleId");

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            table: "AspNetUsers",
            column: "NormalizedEmail");

        migrationBuilder.CreateIndex(
            name: "UserNameIndex",
            table: "AspNetUsers",
            column: "NormalizedUserName",
            unique: true,
            filter: "[NormalizedUserName] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Boats_BoatTypeId",
            table: "Boats",
            column: "BoatTypeId");

        migrationBuilder.CreateIndex(
            name: "IX_Boats_OwnerMemberId",
            table: "Boats",
            column: "OwnerMemberId");

        migrationBuilder.CreateIndex(
            name: "IX_BoatStorageCharges_BoatId_SeasonId",
            table: "BoatStorageCharges",
            columns: new[] { "BoatId", "SeasonId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BoatStorageCharges_InvoiceLineId",
            table: "BoatStorageCharges",
            column: "InvoiceLineId");

        migrationBuilder.CreateIndex(
            name: "IX_BoatStorageCharges_SeasonId",
            table: "BoatStorageCharges",
            column: "SeasonId");

        migrationBuilder.CreateIndex(
            name: "IX_BoatTypes_Name",
            table: "BoatTypes",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ClubEvents_Date",
            table: "ClubEvents",
            column: "Date");

        migrationBuilder.CreateIndex(
            name: "IX_ClubEvents_EventTypeId",
            table: "ClubEvents",
            column: "EventTypeId");

        migrationBuilder.CreateIndex(
            name: "IX_DutyAssignments_MemberId",
            table: "DutyAssignments",
            column: "MemberId");

        migrationBuilder.CreateIndex(
            name: "IX_DutySlots_ClubEventId_Role",
            table: "DutySlots",
            columns: new[] { "ClubEventId", "Role" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EventTypeDuties_EventTypeId_Role",
            table: "EventTypeDuties",
            columns: new[] { "EventTypeId", "Role" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EventTypes_Name",
            table: "EventTypes",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_InvoiceLines_InvoiceId",
            table: "InvoiceLines",
            column: "InvoiceId");

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_MemberId_Status",
            table: "Invoices",
            columns: new[] { "MemberId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_Members_AddressId",
            table: "Members",
            column: "AddressId");

        migrationBuilder.CreateIndex(
            name: "IX_Members_Email",
            table: "Members",
            column: "Email");

        migrationBuilder.CreateIndex(
            name: "IX_Members_HouseholdId",
            table: "Members",
            column: "HouseholdId");

        migrationBuilder.CreateIndex(
            name: "IX_Members_LastName_FirstName",
            table: "Members",
            columns: new[] { "LastName", "FirstName" });

        migrationBuilder.CreateIndex(
            name: "IX_Memberships_InvoiceId",
            table: "Memberships",
            column: "InvoiceId");

        migrationBuilder.CreateIndex(
            name: "IX_Memberships_MemberId_SeasonId",
            table: "Memberships",
            columns: new[] { "MemberId", "SeasonId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Memberships_MembershipTypeId",
            table: "Memberships",
            column: "MembershipTypeId");

        migrationBuilder.CreateIndex(
            name: "IX_Memberships_SeasonId",
            table: "Memberships",
            column: "SeasonId");

        migrationBuilder.CreateIndex(
            name: "IX_Payments_InvoiceId",
            table: "Payments",
            column: "InvoiceId");

        migrationBuilder.CreateIndex(
            name: "IX_PendingSignups_Email",
            table: "PendingSignups",
            column: "Email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PendingSignups_TokenHash",
            table: "PendingSignups",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Seasons_Name",
            table: "Seasons",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StorageAllocations_BoatId_SeasonId",
            table: "StorageAllocations",
            columns: new[] { "BoatId", "SeasonId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StorageAllocations_SeasonId",
            table: "StorageAllocations",
            column: "SeasonId");

        migrationBuilder.CreateIndex(
            name: "IX_StorageAllocations_StorageSpaceId_SeasonId",
            table: "StorageAllocations",
            columns: new[] { "StorageSpaceId", "SeasonId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StorageSpaces_Code",
            table: "StorageSpaces",
            column: "Code",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AspNetRoleClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserClaims");

        migrationBuilder.DropTable(
            name: "AspNetUserLogins");

        migrationBuilder.DropTable(
            name: "AspNetUserRoles");

        migrationBuilder.DropTable(
            name: "AspNetUserTokens");

        migrationBuilder.DropTable(
            name: "BoatStorageCharges");

        migrationBuilder.DropTable(
            name: "DiscountCategories");

        migrationBuilder.DropTable(
            name: "DutyAssignments");

        migrationBuilder.DropTable(
            name: "EventTypeDuties");

        migrationBuilder.DropTable(
            name: "Memberships");

        migrationBuilder.DropTable(
            name: "Payments");

        migrationBuilder.DropTable(
            name: "PendingSignups");

        migrationBuilder.DropTable(
            name: "StorageAllocations");

        migrationBuilder.DropTable(
            name: "AspNetRoles");

        migrationBuilder.DropTable(
            name: "AspNetUsers");

        migrationBuilder.DropTable(
            name: "InvoiceLines");

        migrationBuilder.DropTable(
            name: "DutySlots");

        migrationBuilder.DropTable(
            name: "MembershipTypes");

        migrationBuilder.DropTable(
            name: "Boats");

        migrationBuilder.DropTable(
            name: "Seasons");

        migrationBuilder.DropTable(
            name: "StorageSpaces");

        migrationBuilder.DropTable(
            name: "Invoices");

        migrationBuilder.DropTable(
            name: "ClubEvents");

        migrationBuilder.DropTable(
            name: "BoatTypes");

        migrationBuilder.DropTable(
            name: "Members");

        migrationBuilder.DropTable(
            name: "EventTypes");

        migrationBuilder.DropTable(
            name: "Addresses");

        migrationBuilder.DropTable(
            name: "Households");
    }
}
