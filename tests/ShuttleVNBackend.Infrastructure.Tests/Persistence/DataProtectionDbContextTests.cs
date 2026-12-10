using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ShuttleVNBackend.Infrastructure.Persistence;

namespace ShuttleVNBackend.Infrastructure.Tests.Persistence;

public class DataProtectionDbContextTests
{
    private static DataProtectionDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<DataProtectionDbContext>()
            .UseNpgsql("Host=localhost;Database=unused")
            .Options;

        return new DataProtectionDbContext(options);
    }

    [Fact]
    public void Context_ExposesKeyRingContract()
    {
        using var context = CreateContext();

        Assert.IsAssignableFrom<IDataProtectionKeyContext>(context);
    }

    [Fact]
    public void Model_MapsKeysToDedicatedTable()
    {
        using var context = CreateContext();

        var entityType = context.Model.FindEntityType(typeof(DataProtectionKey));

        Assert.NotNull(entityType);
        Assert.Equal("DataProtectionKeys", entityType.GetTableName());
        Assert.Equal("Id", entityType.FindPrimaryKey()!.Properties.Single().Name);
    }

    [Fact]
    public void MigrationsHistoryTable_IsSeparateFromDomainSchema()
    {
        Assert.Equal("__DataProtectionMigrationsHistory", DataProtectionDbContext.MigrationsHistoryTable);
        Assert.NotEqual("__EFMigrationsHistory", DataProtectionDbContext.MigrationsHistoryTable);
    }
}
