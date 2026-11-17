using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeImprovements.Web.Data.Configurations;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(u => u.DisplayName)
            .IsRequired()
            .HasMaxLength(ApplicationUser.DisplayNameMaxLength);

        // IsActive defaults to true in C#. No database default: EF would treat
        // 'false' as "not set" and let a DB default of 'true' overwrite it.
    }
}
