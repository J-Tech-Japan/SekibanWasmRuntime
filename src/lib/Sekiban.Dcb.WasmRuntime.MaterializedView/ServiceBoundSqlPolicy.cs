using System.Text.RegularExpressions;
using Sekiban.Dcb.MaterializedView;

namespace Sekiban.Dcb.WasmRuntime.Host.MaterializedView;

/// <summary>Restricts guest SQL to a small PostgreSQL grammar and host-derived physical table names.
/// Use separate databases and least-privilege roles per service. Do not trust guest-provided names.</summary>
public sealed class ServiceBoundSqlPolicy : IMvSqlStatementPolicy
{
    private readonly string _serviceId;
    private readonly Dictionary<(string, int), HashSet<string>> _tables = new();
    private readonly WasmMvSqlStatementPolicy _queryPolicy = new();

    public ServiceBoundSqlPolicy(string serviceId, IEnumerable<WasmMvApplyHostRegistration> registrations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        _serviceId = serviceId;
        var options = new MvOptions();
        foreach (var view in registrations)
        {
            var names = view.LogicalTables.Select(logical =>
                MvPhysicalName.Resolve(options, view.ViewName, view.ViewVersion, logical)).ToHashSet(StringComparer.Ordinal);
            if (names.Count != view.LogicalTables.Count || names.Count == 0 ||
                _tables.Values.Any(other => other.Overlaps(names)))
                throw new ArgumentException("Missing or ambiguous physical tables.", nameof(registrations));
            _tables.Add((view.ViewName, view.ViewVersion), names);
        }
    }

    public ValueTask<MvSqlPolicyDecision> EvaluateAsync(
        MvSqlStatementContext context, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (context.ServiceId != _serviceId ||
            !_tables.TryGetValue((context.ViewName, context.ViewVersion), out var names) ||
            context.Sql.Length > 65536 ||
            !new Statement(context, names).Allowed())
            return ValueTask.FromResult(MvSqlPolicyDecision.Reject("Outside the bound guest SQL subset.", "service-scope"));
        return context.Origin == MvSqlStatementOrigin.ProjectorQuery
            ? _queryPolicy.EvaluateAsync(context, cancellationToken)
            : ValueTask.FromResult(MvSqlPolicyDecision.Allow());
    }

    // Consume every token. No strings, comments, quoted or schema-qualified names, arbitrary
    // function calls, expressions, subqueries or additional statements. Data uses parameters.
    private sealed class Statement(MvSqlStatementContext context, HashSet<string> names)
    {
        private static readonly Regex Tokens = new(
            @"[a-zA-Z_][a-zA-Z0-9_]*|@[a-zA-Z_][a-zA-Z0-9_]*|[0-9]+|[^ \t\r\n]",
            RegexOptions.NonBacktracking);
        private readonly string[] _tokens = Tokens.Matches(context.Sql).Select(m => m.Value).ToArray();
        private int _i;
        private string Current => _i < _tokens.Length ? _tokens[_i] : "";
        private bool Take(string value)
        {
            if (!Current.Equals(value, StringComparison.OrdinalIgnoreCase)) return false;
            _i++;
            return true;
        }

        private bool Table()
        {
            var name = Current;
            return names.Contains(name) && context.Tables.Any(t => t.PhysicalName == name) && Take(name);
        }

        private bool Column() => Current.Length is > 0 and <= 63 &&
            (char.IsAsciiLetter(Current[0]) || Current[0] == '_') && Take(Current);

        private bool Value() =>
            (Current.StartsWith('@') && context.Parameters.Any(p => "@" + p.Name == Current) && Take(Current)) ||
            Take("TRUE") || Take("FALSE") || Take("NULL") || (Take("NOW") && Take("(") && Take(")"));

        private bool List(Func<bool> item)
        {
            do { if (!item()) return false; } while (Take(","));
            return true;
        }

        private bool Definition()
        {
            if (!Column() || !(Take("TEXT") || Take("INT") || Take("INTEGER") ||
                Take("BIGINT") || Take("BOOLEAN") || Take("TIMESTAMPTZ") || Take("UUID"))) return false;
            if (Take("PRIMARY")) return Take("KEY");
            if (Take("NOT") && !Take("NULL")) return false;
            Take("NULL");
            return !Take("DEFAULT") || Value();
        }

        private bool Filter(string table, bool conflict = false)
        {
            if (!Take("WHERE")) return false;
            do
            {
                if (conflict && (!Take(table) || !Take("."))) return false;
                if (!Column() || !(Take("=") || Take("<") || Take(">"))) return false;
                if (conflict)
                {
                    if (!Take("EXCLUDED") || !Take(".") || !Column()) return false;
                }
                else if (!Value()) return false;
            } while (Take("AND"));
            return true;
        }

        private bool Write()
        {
            if (Take("UPDATE"))
                return Table() && Take("SET") && List(() => Column() && Take("=") && Value()) && Filter("");
            if (Take("DELETE")) return Take("FROM") && Table() && Filter("");
            if (!Take("INSERT") || !Take("INTO")) return false;
            var table = Current;
            if (!Table() || !Take("(") || !List(Column) || !Take(")") ||
                !Take("VALUES") || !Take("(") || !List(Value) || !Take(")")) return false;
            if (!Take("ON")) return true;
            if (!Take("CONFLICT") || !Take("(") || !List(Column) || !Take(")") || !Take("DO")) return false;
            return Take("NOTHING") || (Take("UPDATE") && Take("SET") &&
                List(() => Column() && Take("=") &&
                    (Take("EXCLUDED") ? Take(".") && Column() : Value())) && Filter(table, true));
        }

        private bool Read()
        {
            if (!Take("SELECT") || !(Take("*") || List(Column)) || !Take("FROM") || !Table()) return false;
            if (Current.Equals("WHERE", StringComparison.OrdinalIgnoreCase) && !Filter("")) return false;
            return Take("LIMIT") && int.TryParse(Current, out var limit) &&
                limit is > 0 and <= WasmMvContract.MaxQueryRows && Take(Current);
        }

        public bool Allowed()
        {
            var accepted = (context.Origin, context.Phase) switch
            {
                (MvSqlStatementOrigin.ProjectorInitialize, MvSqlStatementPhase.Initialization) =>
                    Take("CREATE") && Take("TABLE") && Take("IF") && Take("NOT") && Take("EXISTS") &&
                    Table() && Take("(") && List(Definition) && Take(")"),
                (MvSqlStatementOrigin.ProjectorApply, MvSqlStatementPhase.Apply) => Write(),
                (MvSqlStatementOrigin.ProjectorQuery, MvSqlStatementPhase.Apply) => Read(),
                _ => false
            };
            Take(";");
            return accepted && _i == _tokens.Length;
        }
    }
}
