using Npgsql;

namespace GreenCharge.Infrastructure.Persistence;

public static class PostgresErrors
{
    /// <summary>
    /// Whether the <c>ex_reservations_no_overlap</c> EXCLUDE constraint was violated (SQLSTATE 23P01).
    /// Walks the whole chain: EF wraps the <see cref="PostgresException"/> in a DbUpdateException,
    /// sometimes inside an InvalidOperationException from the execution strategy.
    /// </summary>
    public static bool IsExclusionViolation(this Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
            {
                return true;
            }
        }

        return false;
    }
}
