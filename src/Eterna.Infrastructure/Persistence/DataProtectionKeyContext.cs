using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Eterna.Infrastructure.Persistence;

public sealed class DataProtectionKeyContext : DbContext, IDataProtectionKeyContext
{
    public const string SchemaName = "data_protection";
    public const string TableName = "DataProtectionKeys";
    public const string MigrationsHistoryTableName = "__EFMigrationsHistory";

    public DataProtectionKeyContext(DbContextOptions<DataProtectionKeyContext> options)
        : base(options)
    {
    }

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<DataProtectionKey>(entity =>
        {
            entity.ToTable(TableName, SchemaName);
            entity.HasKey(key => key.Id);
            entity.Property(key => key.FriendlyName);
            entity.Property(key => key.Xml);
        });

        base.OnModelCreating(modelBuilder);
    }
}
