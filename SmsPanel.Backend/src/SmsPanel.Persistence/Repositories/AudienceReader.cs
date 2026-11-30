using System.Data;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using SmsPanel.Application;

namespace SmsPanel.Persistence;

public sealed class AudienceReader(IConfiguration config)
{
    public async IAsyncEnumerable<Dictionary<string,object?>> Read(QueryInput input, int cap,
        [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Sql) || input.Sql.Length > 12000 || input.Parameters is null)
            throw new PanelException("InvalidQuery");
        using var source = new StringReader(input.Sql);
        var parsed = new TSql170Parser(true).Parse(source, out var errors);
        if (errors.Count != 0 || parsed is not TSqlScript { Batches.Count: 1 } script ||
            script.Batches[0].Statements is not [SelectStatement statement] || statement.Into is not null)
            throw new PanelException("InvalidQuery");
        var visitor = new QueryVisitor();
        statement.Accept(visitor);
        if (visitor.Rejected || !visitor.Names.SetEquals(input.Parameters.Keys))
            throw new PanelException("InvalidQuery");

        // Each department must have a dedicated least-privilege database login with SELECT on approved views.
        var connectionString = config.GetConnectionString($"Audience_{input.DepartmentId}")
            ?? throw new PanelException("AudienceConnectionMissing", 503);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new SqlCommand(input.Sql, connection) { CommandTimeout = 15 };
        foreach (var (key, value) in input.Parameters)
        {
            SqlParameter parameter = value.ValueKind switch
            {
                JsonValueKind.Number when value.TryGetInt64(out var number) => new("@" + key, SqlDbType.BigInt) { Value = number },
                JsonValueKind.Number => new("@" + key, SqlDbType.Decimal) { Value = value.GetDecimal() },
                JsonValueKind.True or JsonValueKind.False => new("@" + key, SqlDbType.Bit) { Value = value.GetBoolean() },
                JsonValueKind.String when value.GetString()!.Length <= 2000 =>
                    new("@" + key, SqlDbType.NVarChar, 2000) { Value = value.GetString()! },
                JsonValueKind.Null => new("@" + key, SqlDbType.NVarChar, 2000) { Value = DBNull.Value },
                _ => throw new PanelException("InvalidQuery")
            };
            command.Parameters.Add(parameter);
        }
        await using var data = await command.ExecuteReaderAsync(CommandBehavior.SingleResult, ct);
        if (data.FieldCount is 0 or > 64) throw new PanelException("InvalidQuery");
        var columns = Enumerable.Range(0, data.FieldCount).Select(data.GetName).ToArray();
        if (columns.Any(string.IsNullOrWhiteSpace) || columns.Distinct(StringComparer.OrdinalIgnoreCase).Count() != columns.Length)
            throw new PanelException("InvalidQuery");
        for (var count = 0; count < cap && await data.ReadAsync(ct); count++)
        {
            var row = new Dictionary<string,object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < columns.Length; i++)
                row.Add(columns[i], data.IsDBNull(i) ? null : data.GetValue(i));
            yield return row;
        }
    }

    private sealed class QueryVisitor : TSqlFragmentVisitor
    {
        public HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Rejected { get; private set; }
        public override void ExplicitVisit(VariableReference node) => Names.Add(node.Name.TrimStart('@'));
        public override void ExplicitVisit(OpenRowsetTableReference node) => Rejected = true;
        public override void ExplicitVisit(OpenQueryTableReference node) => Rejected = true;
        public override void ExplicitVisit(AdHocTableReference node) => Rejected = true;
        public override void ExplicitVisit(NextValueForExpression node) => Rejected = true;
        public override void ExplicitVisit(NamedTableReference node)
        {
            if (node.SchemaObject.Identifiers.Count > 2 || node.TableHints.Count > 0) Rejected = true;
            base.ExplicitVisit(node);
        }
    }
}
