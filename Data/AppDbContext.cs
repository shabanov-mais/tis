using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TaskApi.Models.Entities;

namespace TaskApi.Data
{
    public class AppDbContext : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<TaskItem> Tasks => Set<TaskItem>();
        public DbSet<TaskAssignment> TaskAssignments => Set<TaskAssignment>();
        public DbSet<TaskComment> TaskComments => Set<TaskComment>();
        public DbSet<TaskCommentRead> TaskCommentReads => Set<TaskCommentRead>();
        public DbSet<TaskFile> TaskFiles => Set<TaskFile>();
        public DbSet<Announcement> Announcements => Set<Announcement>();
        public DbSet<AnnouncementRead> AnnouncementReads => Set<AnnouncementRead>();
        public DbSet<ActivityLogItem> ActivityLogs => Set<ActivityLogItem>();
        public DbSet<Muessise> Muessiseler => Set<Muessise>();
        public DbSet<Bolme> Bolmeler => Set<Bolme>();
        public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
        public DbSet<Note> Notes => Set<Note>();
        public DbSet<SubTask> SubTasks => Set<SubTask>();
        public DbSet<SubTaskAssignment> SubTaskAssignments => Set<SubTaskAssignment>();
        public DbSet<UserNotification> UserNotifications => Set<UserNotification>();
        public DbSet<UserRank> UserRanks => Set<UserRank>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<UserRank>()
                .HasIndex(r => r.Name)
                .IsUnique();

            // NoAction: Muessise silinəndə AppUser.MuessiseId-ni silməzdən əvvəl
            // kodda null etmək lazımdır (MSSQL çoxlu cascade yoluna icazə vermir)
            builder.Entity<AppUser>()
                .HasOne(u => u.Muessise)
                .WithMany(m => m.Users)
                .HasForeignKey(u => u.MuessiseId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<AppUser>()
                .HasOne(u => u.Bolme)
                .WithMany(b => b.Users)
                .HasForeignKey(u => u.BolmeId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<Bolme>()
                .HasOne(b => b.Muessise)
                .WithMany(m => m.Bolmeler)
                .HasForeignKey(b => b.MuessiseId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<TaskItem>()
                .HasOne(t => t.Creator)
                .WithMany(u => u.CreatedTasks)
                .HasForeignKey(t => t.CreatorId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<TaskAssignment>()
                .HasOne(ta => ta.Task)
                .WithMany(t => t.Assignments)
                .HasForeignKey(ta => ta.TaskId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<TaskAssignment>()
                .HasOne(ta => ta.Assignee)
                .WithMany(u => u.Assignments)
                .HasForeignKey(ta => ta.AssigneeId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<SubTask>()
                .HasOne(s => s.Assignee)
                .WithMany()
                .HasForeignKey(s => s.AssigneeId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<SubTask>()
                .HasOne(s => s.CompletedBy)
                .WithMany()
                .HasForeignKey(s => s.CompletedById)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<SubTaskAssignment>()
                .ToTable("SubTaskAssignments");

            builder.Entity<SubTaskAssignment>()
                .HasKey(a => new { a.SubTaskId, a.AssigneeId });

            builder.Entity<SubTaskAssignment>()
                .HasOne(a => a.SubTask)
                .WithMany(s => s.AssigneeAssignments)
                .HasForeignKey(a => a.SubTaskId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<SubTaskAssignment>()
                .HasOne(a => a.Assignee)
                .WithMany()
                .HasForeignKey(a => a.AssigneeId)
                .OnDelete(DeleteBehavior.NoAction);

            builder.Entity<UserNotification>()
                .ToTable("UserNotifications");

            builder.Entity<UserNotification>()
                .HasOne(n => n.User)
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<UserNotification>()
                .HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });

            builder.Entity<TaskCommentRead>()
                .ToTable("TaskCommentReads");

            builder.Entity<TaskCommentRead>()
                .HasKey(r => new { r.CommentId, r.UserId });

            builder.Entity<TaskCommentRead>()
                .HasOne(r => r.Comment)
                .WithMany(c => c.ReadReceipts)
                .HasForeignKey(r => r.CommentId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<TaskCommentRead>()
                .HasOne(r => r.User)
                .WithMany()
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.NoAction);
        }
    }
}
