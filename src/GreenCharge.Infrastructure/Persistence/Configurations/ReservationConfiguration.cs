using GreenCharge.Domain.Reservations;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GreenCharge.Infrastructure.Persistence.Configurations;

/// <summary>
/// Duration CHECKs and the no-overlap EXCLUDE constraint are not expressible in the EF model;
/// they are created with raw SQL in the Initial migration.
/// </summary>
internal sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("reservations");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);

        builder.Ignore(r => r.DurationHours);
        builder.Ignore(r => r.Range);

        builder.HasOne(r => r.Charger)
            .WithMany()
            .HasForeignKey(r => r.ChargerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.ClientId, r.StartUtc });
    }
}
