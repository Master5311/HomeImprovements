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

        builder.HasIndex(a => a.Name).IsUnique();

        builder.Property(a => a.Description).HasMaxLength(Activity.DescriptionMaxLength);
        builder.Property(a => a.Icon).HasMaxLength(Activity.IconMaxLength);
        builder.Property(a => a.Version).IsConcurrencyToken();
        // IsActive defaults to true in C# (no DB default, see ApplicationUserConfiguration).
    }
}
