using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// A conservative source-shape check, not a semantic proof. Only the selected
// entry point and simple in-type forwarding to unambiguous helpers are allowed.
internal static class PayloadOnly
{
    public static void Check(string path, string type, bool owned, bool tag = false)
    {
        var unit = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetCompilationUnitRoot();
        var types = unit.DescendantNodes().OfType<TypeDeclarationSyntax>()
            .Where(t => t.Identifier.ValueText == type).ToArray();
        if (unit.ContainsDiagnostics || types.Length != 1 || unit.DescendantTrivia().Any(t =>
            t.IsDirective && t.GetStructure() is ConditionalDirectiveTriviaSyntax))
            throw new InvalidOperationException($"Unsupported projection source in {path}");
        var methods = types[0].Members.OfType<MethodDeclarationSyntax>().ToArray();
        var entry = owned ? "ApplyOwned" : "Project";
        var target = Unique(entry);
        var parameters = target.ParameterList.Parameters;
        if (parameters.Count != (owned ? 1 : tag ? 2 : 5))
            throw new InvalidOperationException($"Unsupported {type}.{entry} signature");
        foreach (var context in parameters.Skip(2))
            if (References(target, context).Any())
                throw new InvalidOperationException($"{type}.{entry} reads unsupported context {context.Identifier}");
        var visited = new HashSet<ParameterSyntax>();
        Visit(target, owned ? 0 : 1);

        MethodDeclarationSyntax Unique(string name)
        {
            var matches = methods.Where(m => m.Identifier.ValueText == name).ToArray();
            if (matches.Length != 1 || matches[0].Body == null && matches[0].ExpressionBody == null)
                throw new InvalidOperationException($"Cannot verify payload-only method {type}.{name}");
            return matches[0];
        }

        void Visit(MethodDeclarationSyntax method, int index)
        {
            var args = method.ParameterList.Parameters;
            if (index < 0 || index >= args.Count ||
                args[index].Type?.ToString() is not ("Event" or "Sekiban.Dcb.Events.Event"))
                throw new InvalidOperationException($"Unsupported event forwarding in {type}.{method.Identifier}");
            if (!visited.Add(args[index])) return;
            foreach (var id in References(method, args[index]))
            {
                if (id.Parent is MemberAccessExpressionSyntax access &&
                    access.Expression == id && access.Name.Identifier.ValueText == "Payload") continue;
                if (id.Parent is ArgumentSyntax argument &&
                    argument.Parent is ArgumentListSyntax list &&
                    list.Parent is InvocationExpressionSyntax { Expression: IdentifierNameSyntax helper } &&
                    list.Arguments.Take(list.Arguments.IndexOf(argument) + 1).All(a => a.NameColon == null) &&
                    // Reject any competing declaration, including delegate locals,
                    // parameters, pattern variables and local functions.
                    !method.DescendantTokens().Any(t => t.ValueText == helper.Identifier.ValueText &&
                        t.Parent is not IdentifierNameSyntax))
                {
                    Visit(Unique(helper.Identifier.ValueText), list.Arguments.IndexOf(argument));
                    continue;
                }
                throw new InvalidOperationException($"{type}.{method.Identifier} requires event data beyond Payload");
            }
        }
    }

    private static IEnumerable<IdentifierNameSyntax> References(MethodDeclarationSyntax method, ParameterSyntax arg) =>
        method.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(n => n.Identifier.ValueText == arg.Identifier.ValueText);
}
