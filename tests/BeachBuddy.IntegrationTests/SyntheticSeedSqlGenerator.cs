using BeachBuddy.Enums;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Update;

namespace BeachBuddy.IntegrationTests;

// Scoped to one migration context. Substitute before SQL generation, including keys in
// old deletes and updates, so the real migration ordering and relationships are exercised.
internal sealed class SyntheticSeedSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies, ICommandBatchPreparer batchPreparer)
    : SqlServerMigrationsSqlGenerator(dependencies, batchPreparer)
{
    private readonly Dictionary<(string Column, object Value), int> aliases = [];

    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations, IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default)
    {
        foreach (var operation in operations)
        {
            switch (operation)
            {
                case InsertDataOperation insert:
                    Substitute(insert.Columns, insert.Values);
                    break;
                case UpdateDataOperation update:
                    Substitute(update.KeyColumns, update.KeyValues);
                    Substitute(update.Columns, update.Values);
                    break;
                case DeleteDataOperation delete:
                    Substitute(delete.KeyColumns, delete.KeyValues);
                    break;
                // EF creates its own migrations history table through a raw statement.
                case SqlOperation sql when !sql.Sql.Contains("[__EFMigrationsHistory]", StringComparison.Ordinal):
                    throw new InvalidOperationException("Review raw migration SQL before running it on the test host.");
            }
        }

        return base.Generate(operations, model, options);
    }

    private void Substitute(string[] columns, object?[,] values)
    {
        for (var row = 0; row < values.GetLength(0); row++)
        {
            for (var col = 0; col < values.GetLength(1); col++)
                values[row, col] = SyntheticValue(columns[col], values[row, col]);
        }
    }

    // Share aliases between PKs and FKs. Keep distinct text and numbers distinct within
    // each field so that a missing or misdirected update differs from the expected seed.
    internal object? SyntheticValue(string column, object? value)
    {
        if (value is null) return null;
        if (value is Guid) column = "Id";
        if (value is SkinType skin) value = (int)skin;

        if (!aliases.TryGetValue((column, value), out var number))
        {
            number = 1 + aliases.Keys.Count(key => key.Column == column);
            aliases.Add((column, value), number);
        }

        return value switch
        {
            Guid => new Guid(number, 0, 0, new byte[8]),
            string => $"Synthetic {column} {number}",
            int => number,
            _ => throw new InvalidOperationException("Unexpected seed type. Define a synthetic equivalent first.")
        };
    }
}
