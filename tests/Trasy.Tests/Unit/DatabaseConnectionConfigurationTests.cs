using Microsoft.Extensions.Configuration;
using Npgsql;
using Trasy.Api.Infrastructure.Persistence;

namespace Trasy.Tests.Unit;

public class DatabaseConnectionConfigurationTests
{
    [Fact]
    public void SeparatePassword_CannotInjectConnectionStringOptions()
    {
        const string password = "strong;Host=other;Password=\"quoted\"$value";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=db;Database=trasy;Username=trasy",
            ["DatabaseConnectionPassword"] = password,
        }).Build();
        var parsed = new NpgsqlConnectionStringBuilder(DatabaseInitializer.BuildConnectionString(configuration));
        Assert.Equal("db", parsed.Host);
        Assert.Equal("trasy", parsed.Database);
        Assert.Equal(password, parsed.Password);
    }

    [Fact]
    public void DevelopmentConnectionString_WorksWithoutSeparatePassword()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["ConnectionStrings:Default"] = "Host=localhost;Port=5433;Database=trasy;Username=trasy;Password=trasy" }).Build();
        var parsed = new NpgsqlConnectionStringBuilder(DatabaseInitializer.BuildConnectionString(configuration));
        Assert.Equal(5433, parsed.Port);
        Assert.Equal("trasy", parsed.Password);
    }
}
