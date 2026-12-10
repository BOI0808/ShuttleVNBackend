using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ShuttleVNBackend.Infrastructure.Persistence;

/// <summary>
/// Stores the Data Protection key ring in PostgreSQL so keys survive container
/// recreation on hosts without persistent storage (Render, ephemeral containers).
/// Kept separate from <see cref="ShuttleVnDbContext"/> so the framework table is
/// not audited, not exposed through the domain model, and can be migrated alone.
/// </summary>
public sealed class DataProtectionDbContext(DbContextOptions<DataProtectionDbContext> options)
    : DbContext(options), IDataProtectionKeyContext
{
    // Kept apart from the domain migration history so the key ring table can be
    // migrated without touching application schema migrations.
    public const string MigrationsHistoryTable = "__DataProtectionMigrationsHistory";

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<DataProtectionKey>(entity =>
        {
            entity.ToTable("DataProtectionKeys");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.FriendlyName).HasMaxLength(256);
        });
    }
}
