using Npgsql;

namespace GreenCharge.Infrastructure.Persistence;

public static class ConnectionStringValidator
{
    /// <summary>
    /// Checks that the connection string is in the Npgsql key=value format (Host=...;Database=...).
    /// Npgsql's own error message contains the whole connection string, password included, so it must
    /// never reach the logs: the exception thrown here describes the problem without the value
    /// and deliberately has no inner exception.
    /// </summary>
    public static string EnsureNpgsqlFormat(string connectionString)
    {
        string name = DependencyInjection.ConnectionStringName;

        if (connectionString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
            || connectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Connection string '{name}' is a postgresql:// URI. Npgsql needs the key=value format: " +
                "Host=...;Database=...;Username=...;Password=...;SSL Mode=VerifyFull");
        }

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or KeyNotFoundException)
        {
            throw new InvalidOperationException(
                $"Connection string '{name}' is not in the Npgsql key=value format " +
                $"(Host=...;Database=...;Username=...;Password=...). Parser error: {ex.GetType().Name}.");
        }

        if (string.IsNullOrWhiteSpace(builder.Host))
        {
            throw new InvalidOperationException($"Connection string '{name}' has no Host.");
        }

        return connectionString;
    }
}
