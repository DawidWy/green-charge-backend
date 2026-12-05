using GreenCharge.Domain.Chargers;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GreenCharge.Infrastructure.Persistence.Configurations;

internal sealed class ChargerConfiguration : IEntityTypeConfiguration<Charger>
{
    public void Configure(EntityTypeBuilder<Charger> builder)
    {
        builder.ToTable("chargers");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(100);
        builder.Property(c => c.Location).HasMaxLength(200);
        builder.Property(c => c.PowerKw).HasPrecision(5, 1);
        builder.Property(c => c.ConnectorType).HasMaxLength(20);

        builder.HasData(
            new Charger { Id = 1, Name = "Charger A1", Location = "Level -1, bay 12", PowerKw = 11m, ConnectorType = "Type 2" },
            new Charger { Id = 2, Name = "Charger A2", Location = "Level -1, bay 14", PowerKw = 11m, ConnectorType = "Type 2" },
            new Charger { Id = 3, Name = "Charger B1", Location = "Level -2, bay 3", PowerKw = 22m, ConnectorType = "Type 2" },
            new Charger { Id = 4, Name = "Fast charger C1", Location = "Ground floor, entrance", PowerKw = 50m, ConnectorType = "CCS" },
            new Charger { Id = 5, Name = "Fast charger C2", Location = "Ground floor, entrance", PowerKw = 150m, ConnectorType = "CCS" });
    }
}
