using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeImprovements.Web.Data.Configurations;

public class TaskImageConfiguration : IEntityTypeConfiguration<TaskImage>
{
    public void Configure(EntityTypeBuilder<TaskImage> builder)
    {
        builder.ToTable("TaskImages");

        // One picture per task, gone with the task.
        builder.HasOne(i => i.Activity)
            .WithOne(a => a.Image)
            .HasForeignKey<TaskImage>(i => i.ActivityId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(i => i.ActivityId).IsUnique();

        builder.Property(i => i.ContentType).IsRequired().HasMaxLength(TaskImage.ContentTypeMaxLength);
        builder.Property(i => i.FileName).IsRequired().HasMaxLength(TaskImage.FileNameMaxLength);
        builder.Property(i => i.Data).IsRequired();
    }
}
