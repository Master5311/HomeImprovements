using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeImprovements.Web.Data.Configurations;

public class ActivityConfiguration : IEntityTypeConfiguration<Activity>
{
    public void Configure(EntityTypeBuilder<Activity> builder)
    {
        builder.ToTable("Activities", t => t.HasCheckConstraint(
            "CK_Activities_StoryPoints",
            $"[StoryPoints] BETWEEN {Activity.MinStoryPoints} AND {Activity.MaxStoryPoints}"));

        builder.Property(a => a.Name)
            .IsRequired()
            .HasMaxLength(Activity.NameMaxLength);

        // Names are unique among the regular activities; one-off tasks may repeat a name.
        builder.HasIndex(a => a.Name).IsUnique().HasFilter("[AssignedUserId] IS NULL");

        builder.HasOne(a => a.AssignedUser)
            .WithMany()
            .HasForeignKey(a => a.AssignedUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.CreatedByUser)
            .WithMany()
            .HasForeignKey(a => a.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(a => a.Description).HasMaxLength(Activity.DescriptionMaxLength);
        builder.Property(a => a.Icon).HasMaxLength(Activity.IconMaxLength);
        builder.Property(a => a.Version).IsConcurrencyToken();
        // IsActive defaults to true in C# (no DB default, see ApplicationUserConfiguration).
    }
}
