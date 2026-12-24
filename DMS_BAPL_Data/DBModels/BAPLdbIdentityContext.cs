using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.DBModels;

public class BAPLdbIdentityContext : IdentityDbContext<ApplicationUser>
{
    public BAPLdbIdentityContext(DbContextOptions<BAPLdbIdentityContext> options)
    : base(options)
    {

    }

    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<SupportTicketAttachment> SupportTicketAttachments => Set<SupportTicketAttachment>();
    public DbSet<SupportTicketHistory> SupportTicketHistory => Set<SupportTicketHistory>();
    public DbSet<SupportTicketReadState> SupportTicketReadStates => Set<SupportTicketReadState>();
    public DbSet<SupportTicketApprovalRequest> SupportTicketApprovalRequests => Set<SupportTicketApprovalRequest>();
    public DbSet<SupportTicketDealerChallanDetail> SupportTicketDealerChallanDetails => Set<SupportTicketDealerChallanDetail>();
    public DbSet<SupportTicketDealerChallanAccess> SupportTicketDealerChallanAccess => Set<SupportTicketDealerChallanAccess>();
    public DbSet<SupportTicketNumberSequence> SupportTicketNumberSequences => Set<SupportTicketNumberSequence>();
    public DbSet<SupportTicketEmailRoute> SupportTicketEmailRoutes => Set<SupportTicketEmailRoute>();
    public DbSet<SupportTicketCategoryMaster> SupportTicketCategories => Set<SupportTicketCategoryMaster>();
    public DbSet<SupportTicketSubcategoryMaster> SupportTicketSubcategories => Set<SupportTicketSubcategoryMaster>();
    public DbSet<DcInfoRequest> DcInfoRequests => Set<DcInfoRequest>();
    public DbSet<DcInfoApprovalStep> DcInfoApprovalSteps => Set<DcInfoApprovalStep>();
    public DbSet<DcInfoRequestPart> DcInfoRequestParts => Set<DcInfoRequestPart>();
    public DbSet<DcInfoRequestHistory> DcInfoRequestHistory => Set<DcInfoRequestHistory>();
    public DbSet<DcInfoChangeRequest> DcInfoChangeRequests => Set<DcInfoChangeRequest>();
    public DbSet<ApplicationPermissionRequest> ApplicationPermissionRequests => Set<ApplicationPermissionRequest>();
    public DbSet<ApplicationPermissionHistory> ApplicationPermissionHistory => Set<ApplicationPermissionHistory>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<SupportTicket>(entity =>
        {
            entity.ToTable("SupportTickets");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.DealerCode, x.TicketNumber }).IsUnique();
            entity.HasIndex(x => new { x.DealerCode, x.UpdatedAt });
            entity.HasIndex(x => new { x.Status, x.UpdatedAt });
            entity.Property(x => x.TicketNumber).HasMaxLength(120).IsRequired();
            entity.Property(x => x.DealerCode).HasMaxLength(100).IsRequired();
            entity.Property(x => x.DealerName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.DealerContactName).HasMaxLength(150).IsRequired();
            entity.Property(x => x.DealerPhone).HasMaxLength(50).IsRequired();
            entity.Property(x => x.DealerEmail).HasMaxLength(254).IsRequired();
            entity.Property(x => x.ContactPersonName).HasMaxLength(150).IsRequired();
            entity.Property(x => x.ContactPersonMobile).HasMaxLength(50).IsRequired();
            entity.Property(x => x.LocationCode).HasMaxLength(100);
            entity.Property(x => x.LocationName).HasMaxLength(200);
            entity.Property(x => x.Category).HasMaxLength(40).IsRequired();
            entity.Property(x => x.Subcategory).HasMaxLength(120).IsRequired();
            entity.Property(x => x.TeamName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.Priority).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
            entity.Property(x => x.CreatedByUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.AssignedSuperAdminUserId).HasMaxLength(450);
            entity.Property(x => x.EmailThreadProvider).HasMaxLength(20);
            entity.Property(x => x.EmailThreadRootId).HasMaxLength(1000);
            entity.Property(x => x.EmailThreadLatestId).HasMaxLength(1000);
            entity.Property(x => x.EmailThreadConversationId).HasMaxLength(1000);
            entity.Property(x => x.Remarks).HasColumnType("nvarchar(max)").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.Property(x => x.UpdatedAt).HasColumnType("datetimeoffset(7)");
        });

        builder.Entity<SupportTicketAttachment>(entity =>
        {
            entity.ToTable("SupportTicketAttachments");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.TicketId);
            entity.HasIndex(x => x.ActivityHistoryId);
            entity.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
            entity.Property(x => x.ContentType).HasMaxLength(150).IsRequired();
            entity.Property(x => x.StorageKey).HasMaxLength(300).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne<SupportTicket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<SupportTicketHistory>().WithMany()
                .HasForeignKey(x => x.ActivityHistoryId).OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<SupportTicketHistory>(entity =>
        {
            entity.ToTable("SupportTicketHistory");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.TicketId, x.CreatedAt });
            entity.Property(x => x.EventType).HasMaxLength(40).IsRequired();
            entity.Property(x => x.FromValue).HasMaxLength(500);
            entity.Property(x => x.ToValue).HasMaxLength(500);
            entity.Property(x => x.Note).HasMaxLength(2000);
            entity.Property(x => x.ChangedByUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.ChangedByDisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne<SupportTicket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SupportTicketReadState>(entity =>
        {
            entity.ToTable("SupportTicketReadStates");
            entity.HasKey(x => new { x.TicketId, x.UserId }).IsClustered(false);
            entity.HasIndex(x => x.TicketId)
                .IsClustered()
                .HasDatabaseName("CX_SupportTicketReadStates_TicketId");
            entity.Property(x => x.UserId).HasMaxLength(450);
            entity.Property(x => x.LastReadAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne<SupportTicket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SupportTicketApprovalRequest>(entity =>
        {
            entity.ToTable("SupportTicketApprovalRequests");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.TicketId).IsUnique().HasFilter("[Status] = N'Pending'");
            entity.HasIndex(x => new { x.CurrentApproverUserId, x.Status });
            entity.Property(x => x.RequestedByUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.RequestedByDisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.CurrentApproverUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.ResponseNote).HasMaxLength(2000);
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.Property(x => x.UpdatedAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne<SupportTicket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SupportTicketDealerChallanDetail>(entity =>
        {
            entity.ToTable("SupportTicketDealerChallanDetails");
            entity.HasKey(x => x.TicketId);
            entity.Property(x => x.SnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne<SupportTicket>().WithOne().HasForeignKey<SupportTicketDealerChallanDetail>(x => x.TicketId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SupportTicketDealerChallanAccess>(entity =>
        {
            entity.ToTable("SupportTicketDealerChallanAccess");
            entity.HasKey(x => new { x.TicketId, x.UserId }).IsClustered(false);
            entity.HasIndex(x => x.TicketId)
                .IsClustered()
                .HasDatabaseName("CX_SupportTicketDealerChallanAccess_TicketId");
            entity.HasIndex(x => x.UserId)
                .HasDatabaseName("IX_SupportTicketDealerChallanAccess_UserId");
            entity.Property(x => x.UserId).HasMaxLength(450);
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne<SupportTicket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SupportTicketNumberSequence>(entity =>
        {
            entity.ToTable("SupportTicketNumberSequences");
            entity.HasKey(x => x.DealerCode);
            entity.Property(x => x.DealerCode).HasMaxLength(100);
        });

        builder.Entity<SupportTicketEmailRoute>(entity =>
        {
            entity.ToTable("SupportTicketEmailRoutes");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.Category, x.TeamName, x.EmailAddress }).IsUnique();
            entity.Property(x => x.Category).HasMaxLength(40).IsRequired();
            entity.Property(x => x.TeamName).HasMaxLength(120).IsRequired();
            entity.Property(x => x.EmailAddress).HasMaxLength(254).IsRequired();
            entity.Property(x => x.UpdatedByUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.UpdatedAt).HasColumnType("datetimeoffset(7)");
        });

        builder.Entity<SupportTicketCategoryMaster>(entity =>
        {
            entity.ToTable("SupportTicketCategories");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.Name).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(40).IsRequired();
            entity.HasMany(x => x.Subcategories)
                .WithOne(x => x.Category)
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SupportTicketSubcategoryMaster>(entity =>
        {
            entity.ToTable("SupportTicketSubcategories");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.CategoryId, x.Name }).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.Property(x => x.TeamName).HasMaxLength(120).IsRequired();
        });

        builder.Entity<DcInfoRequest>(entity =>
        {
            entity.ToTable("DcInfoRequests");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.RequestNumber).IsUnique();
            entity.HasIndex(x => new { x.CreatedByUserId, x.CreatedAt });
            entity.HasIndex(x => new { x.CurrentApproverUserId, x.Status });
            entity.Property(x => x.RequestNumber).HasMaxLength(40).IsRequired();
            entity.Property(x => x.DealerCode).HasMaxLength(100).IsRequired();
            entity.Property(x => x.DealerName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ChassisNo).HasMaxLength(100).IsRequired();
            entity.Property(x => x.CustomerName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.CustomerMobile).HasMaxLength(50).IsRequired();
            entity.Property(x => x.SaleDate).HasColumnType("datetimeoffset(7)");
            entity.Property(x => x.VehicleSnapshotJson).HasColumnType("nvarchar(max)").IsRequired();
            entity.Property(x => x.PartCode).HasMaxLength(100).IsRequired();
            entity.Property(x => x.PartDescription).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Remarks).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.CreatedByUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CreatedByName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.CreatedByDesignation).HasMaxLength(150).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.CurrentApprovalRound).HasDefaultValue(1);
            entity.Property(x => x.AssignedSuperAdminUserId).HasMaxLength(450);
            entity.Property(x => x.AssignedSuperAdminName).HasMaxLength(200);
            entity.Property(x => x.SuperAdminRemarks).HasMaxLength(2000);
            entity.Property(x => x.CurrentApproverUserId).HasMaxLength(450);
            entity.Property(x => x.CurrentApproverName).HasMaxLength(200);
            entity.Property(x => x.CurrentApproverDesignation).HasMaxLength(150);
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.Property(x => x.UpdatedAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.CurrentApproverUserId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.AssignedSuperAdminUserId).OnDelete(DeleteBehavior.NoAction);
            entity.HasMany(x => x.Parts).WithOne(x => x.Request)
                .HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(x => x.History).WithOne()
                .HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DcInfoRequestPart>(entity =>
        {
            entity.ToTable("DcInfoRequestParts");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => x.RequestId);
            entity.Property(x => x.PartCode).HasMaxLength(100).IsRequired();
            entity.Property(x => x.PartDescription).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Quantity).HasDefaultValue(1);
            entity.Property(x => x.Rate).HasColumnType("decimal(18,2)");
            entity.Property(x => x.CgstPercent).HasColumnType("decimal(9,2)");
            entity.Property(x => x.CgstAmount).HasColumnType("decimal(18,2)");
            entity.Property(x => x.SgstPercent).HasColumnType("decimal(9,2)");
            entity.Property(x => x.SgstAmount).HasColumnType("decimal(18,2)");
            entity.Property(x => x.IgstPercent).HasColumnType("decimal(9,2)");
            entity.Property(x => x.IgstAmount).HasColumnType("decimal(18,2)");
            entity.Property(x => x.Amount).HasColumnType("decimal(18,2)");
            entity.Property(x => x.Mrp).HasColumnType("decimal(18,2)");
        });

        builder.Entity<DcInfoRequestHistory>(entity =>
        {
            entity.ToTable("DcInfoRequestHistory");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RequestId, x.CreatedAt });
            entity.Property(x => x.Action).HasMaxLength(50).IsRequired();
            entity.Property(x => x.PartCode).HasMaxLength(100);
            entity.Property(x => x.PreviousValue).HasColumnType("nvarchar(max)");
            entity.Property(x => x.NewValue).HasColumnType("nvarchar(max)");
            entity.Property(x => x.Remarks).HasMaxLength(2000);
            entity.Property(x => x.ActorUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.ActorName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
        });

        builder.Entity<DcInfoChangeRequest>(entity =>
        {
            entity.ToTable("DcInfoChangeRequests", table =>
            {
                table.HasCheckConstraint(
                    "CK_DcInfoChangeRequests_Scope",
                    "[Scope] IN (N'Record', N'Part')");
                table.HasCheckConstraint(
                    "CK_DcInfoChangeRequests_Action",
                    "[Action] IN (N'Edit', N'Delete')");
                table.HasCheckConstraint(
                    "CK_DcInfoChangeRequests_Status",
                    "[Status] IN (N'Pending', N'Approved', N'Rejected')");
            });
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.AssignedSuperAdminUserId, x.Status });
            entity.HasIndex(x => new { x.RequestId, x.Status, x.Scope, x.PartId });
            entity.HasIndex(x => x.RequestId)
                .HasDatabaseName("UX_DcInfoChangeRequests_PendingRecord")
                .IsUnique()
                .HasFilter("[Scope] = N'Record' AND [Status] = N'Pending'");
            entity.HasIndex(x => new { x.RequestId, x.PartId })
                .HasDatabaseName("UX_DcInfoChangeRequests_PendingPart")
                .IsUnique()
                .HasFilter("[Scope] = N'Part' AND [Status] = N'Pending'");
            entity.Property(x => x.Scope).HasMaxLength(10).IsRequired();
            entity.Property(x => x.PartCode).HasMaxLength(100);
            entity.Property(x => x.Action).HasMaxLength(10).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.RequestedByUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.RequestedByName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.RequestedByEmployeeCode).HasMaxLength(100);
            entity.Property(x => x.RequestedByDesignation).HasMaxLength(150).IsRequired();
            entity.Property(x => x.AssignedSuperAdminUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.AssignedSuperAdminName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ReviewedByUserId).HasMaxLength(450);
            entity.Property(x => x.ReviewedByName).HasMaxLength(200);
            entity.Property(x => x.ReviewRemarks).HasMaxLength(2000);
            entity.Property(x => x.RequestedAt).HasColumnType("datetimeoffset(7)");
            entity.Property(x => x.ReviewedAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne(x => x.Request).WithMany(x => x.ChangeRequests)
                .HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.RequestedByUserId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.AssignedSuperAdminUserId).OnDelete(DeleteBehavior.NoAction);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.ReviewedByUserId).OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<DcInfoApprovalStep>(entity =>
        {
            entity.ToTable("DcInfoApprovalSteps");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RequestId, x.ApprovalRound, x.StepOrder }).IsUnique();
            entity.HasIndex(x => new { x.ApproverUserId, x.Status });
            entity.Property(x => x.ApproverUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.ApproverName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.ApproverDesignation).HasMaxLength(150).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.ApprovalRound).HasDefaultValue(1);
            entity.Property(x => x.Remarks).HasMaxLength(2000);
            entity.Property(x => x.DecidedAt).HasColumnType("datetimeoffset(7)");
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.HasOne<DcInfoRequest>().WithMany(x => x.ApprovalSteps)
                .HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.ApproverUserId).OnDelete(DeleteBehavior.NoAction);
        });

        builder.Entity<ApplicationPermissionRequest>(entity =>
        {
            entity.ToTable("ApplicationPermissionRequests");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.EmployeeId, x.Status });
            entity.HasIndex(x => new { x.CurrentApproverUserId, x.Status });
            entity.Property(x => x.RequestedByUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.RequestedByDisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.LocationRoleId).HasMaxLength(450);
            entity.Property(x => x.PageName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Reason).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
            entity.Property(x => x.CurrentApproverUserId).HasMaxLength(450);
            entity.Property(x => x.ResponseNote).HasMaxLength(2000);
            entity.Property(x => x.DecidedByUserId).HasMaxLength(450);
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
            entity.Property(x => x.UpdatedAt).HasColumnType("datetimeoffset(7)");
        });

        builder.Entity<ApplicationPermissionHistory>(entity =>
        {
            entity.ToTable("ApplicationPermissionHistory");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.RequestId, x.CreatedAt });
            entity.Property(x => x.EventType).HasMaxLength(40).IsRequired();
            entity.Property(x => x.FromValue).HasMaxLength(500);
            entity.Property(x => x.ToValue).HasMaxLength(500);
            entity.Property(x => x.Note).HasMaxLength(2000);
            entity.Property(x => x.ChangedByUserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.ChangedByDisplayName).HasMaxLength(200).IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)");
        });
    }

}


