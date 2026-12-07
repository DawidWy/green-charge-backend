using GreenCharge.Api.IntegrationTests.Support;
using GreenCharge.Infrastructure.Persistence;

using Shouldly;

namespace GreenCharge.Api.IntegrationTests.Persistence;

public class ConnectionStringValidatorTests
{
    private const string Password = "npg_S3cretValue";

    [Fact]
    public void Npgsql_format_is_accepted()
    {
        string connectionString = $"Host=ep-x-pooler.neon.tech;Database=neondb;Username=owner;Password={Password};SSL Mode=VerifyFull;Channel Binding=Require";

        ConnectionStringValidator.EnsureNpgsqlFormat(connectionString).ShouldBe(connectionString);
    }

    [Theory]
    [InlineData($"postgresql://owner:{Password}@ep-x-pooler.neon.tech/neondb?sslmode=require")]
    [InlineData($"postgres://owner:{Password}@ep-x-pooler.neon.tech/neondb")]
    [InlineData($"Hots=ep-x.neon.tech;Password={Password}")]
    [InlineData($"Database=neondb;Password={Password}")]
    public void Invalid_format_is_rejected_without_revealing_the_password(string connectionString)
    {
        InvalidOperationException ex = Should.Throw<InvalidOperationException>(
            () => ConnectionStringValidator.EnsureNpgsqlFormat(connectionString));

        ex.Message.ShouldNotContain(Password);
        ex.InnerException.ShouldBeNull();
    }

    [Fact]
    public void Api_does_not_start_with_a_uri_connection_string()
    {
        using ApiFactory factory = new($"postgresql://owner:{Password}@ep-x-pooler.neon.tech/neondb?sslmode=require");

        InvalidOperationException ex = Should.Throw<InvalidOperationException>(() => factory.CreateClient());

        ex.Message.ShouldContain("URI");
        ex.Message.ShouldNotContain(Password);
    }
}
