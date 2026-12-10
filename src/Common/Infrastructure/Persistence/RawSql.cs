using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace OrderManagement.Common.Infrastructure.Persistence;

/// <summary>
/// Runs hand-written statements that must be atomic (<c>UPDATE ... WHERE ... RETURNING</c>) on the context's
/// connection and current transaction. Every interpolated value becomes a parameter; nothing is concatenated.
/// </summary>
public static class RawSql
{
    public static async Task<IReadOnlyList<T>> QueryRawAsync<T>(this DbContext db, FormattableString sql, Func<DbDataReader, T> map, CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            var arguments = sql.GetArguments();
            var placeholders = new object[arguments.Length];
            for (var i = 0; i < arguments.Length; i++)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = "p" + i.ToString(CultureInfo.InvariantCulture);
                parameter.Value = arguments[i] ?? DBNull.Value;
                command.Parameters.Add(parameter);
                placeholders[i] = "@" + parameter.ParameterName;
            }

#pragma warning disable CA2100 // The text is the constant format string; all values are bound as parameters above.
            command.CommandText = string.Format(CultureInfo.InvariantCulture, sql.Format, placeholders);
#pragma warning restore CA2100

            var rows = new List<T>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(map(reader));
            }

            return rows;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
