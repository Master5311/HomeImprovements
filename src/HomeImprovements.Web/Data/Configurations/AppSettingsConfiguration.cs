using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HomeImprovements.Web.Data.Configurations;

public class AppSettingsConfiguration : IEntityTypeConfiguration<AppSettings>
{
    public void Configure(EntityTypeBuilder<AppSettings> builder)
    {
        builder.ToTable("AppSettings", t =>
        {
            t.HasCheckConstraint("CK_AppSettings_Singleton", $"[Id] = {AppSettings.SingletonId}");
            t.HasCheckConstraint("CK_AppSettings_WeeklyLimit", "[WeeklyLimitStoryPoints] > 0");
        });

        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.WeeklyLimitStoryPoints)
            .HasDefaultValue(AppSettings.DefaultWeeklyLimit);

        builder.Property(s => s.TimeZoneId)
            .IsRequired()
            .HasMaxLength(AppSettings.TimeZoneIdMaxLength)
            .HasDefaultValue(AppSettings.DefaultTimeZoneId);

        // The single settings row exists from the first migration on.
        builder.HasData(new AppSettings
        {
            Id = AppSettings.SingletonId,
            WeeklyLimitStoryPoints = AppSettings.DefaultWeeklyLimit,
            TimeZoneId = AppSettings.DefaultTimeZoneId,
        });
    }
}
