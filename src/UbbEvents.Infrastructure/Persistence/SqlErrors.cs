using Microsoft.Data.SqlClient;

namespace UbbEvents.Infrastructure.Persistence;

public static class SqlErrors
{
    private const int DeadlockVictim = 1205;
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;
    private const int ConstraintConflict = 547;

    public static DbFailure Classify(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is SqlException sql)
            {
                return sql.Number switch
                {
                    DeadlockVictim => DbFailure.Deadlock,
                    UniqueIndexViolation or UniqueConstraintViolation => DbFailure.Duplicate,
                    ConstraintConflict when IsForeignKey(sql) => DbFailure.InUse,
                    _ => DbFailure.None,
                };
            }
        }

        return DbFailure.None;
    }

    public static bool IsImageLink(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is SqlException { Number: ConstraintConflict } sql)
            {
                return sql.Message.Contains("_StoredImages_ImageId\"", StringComparison.Ordinal);
            }
        }

        return false;
    }

    private static bool IsForeignKey(SqlException sql) => sql.Message.Contains("\"FK_", StringComparison.Ordinal);
}