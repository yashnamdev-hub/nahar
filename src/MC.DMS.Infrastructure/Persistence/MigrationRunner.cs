namespace MC.DMS.Infrastructure.Persistence;

/// <summary>
/// Database migration runner — disabled for MSSQL.
/// The MC_Ludhiyana_Db database and schema objects are created and managed externally.
/// </summary>
public static class MigrationRunner
{
    /// <summary>
    /// No-op migration runner. The database is managed externally (SQL Server Management Studio / scripts).
    /// Always returns true.
    /// </summary>
    /// <param name="connectionString">SQL Server connection string (unused).</param>
    /// <returns>Always true.</returns>
    public static bool Run(string connectionString)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("Database migrations skipped — MC_Ludhiyana_Db is managed externally.");
        Console.ResetColor();
        return true;
    }
}
