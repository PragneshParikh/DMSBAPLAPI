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
    public DbSet<SupportTicketNumberSequence> SupportTicketNumberSequences => Set<SupportTicketNumberSequence>();
    public DbSet<SupportTicketEmailRoute> SupportTicketEmailRoutes => Set<SupportTicketEmailRoute>();
    public DbSet<SupportTicketCategoryMaster> SupportTicketCategories => Set<SupportTicketCategoryMaster>();
    public DbSet<SupportTicketSubcategoryMaster> SupportTicketSubcategories => Set<SupportTicketSubcategoryMaster>();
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


