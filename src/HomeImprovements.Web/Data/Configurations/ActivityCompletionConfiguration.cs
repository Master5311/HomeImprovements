using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeImprovements.Web.Data.Configurations;

public class ActivityCompletionConfiguration : IEntityTypeConfiguration<ActivityCompletion>
{
    public void Configure(EntityTypeBuilder<ActivityCompletion> builder)
    {
        builder.ToTable("ActivityCompletions", t => t.HasCheckConstraint(
            "CK_ActivityCompletions_StoryPoints", "[StoryPoints] > 0"));

        // History must never disappear through cascading deletes.
        builder.HasOne(c => c.User)
            .WithMany(u => u.Completions)
            .HasForeignKey(c => c.UserId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.ModifiedByUser)
            .WithMany()
            .HasForeignKey(c => c.ModifiedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.Activity)
            .WithMany(a => a.Completions)
            .HasForeignKey(c => c.ActivityId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(c => c.Note).HasMaxLength(ActivityCompletion.NoteMaxLength);

        builder.Property(c => c.Version).IsConcurrencyToken();

        // Weekly range queries (overview) and per-user history.
        builder.HasIndex(c => c.CompletedAtUtc);
        builder.HasIndex(c => new { c.UserId, c.CompletedAtUtc });
    }
}
