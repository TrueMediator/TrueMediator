using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using TrueMediator.Cli.Common.Analysis;

namespace TrueMediator.Cli.Features.Pipeline;

internal static class PipelineBehaviorFlowAnalyzer
{
    internal static PipelineBehaviorFlow Analyze(INamedTypeSymbol type, AnalysisProject[] projects, bool stream, CancellationToken token)
    {
        INamedTypeSymbol? contract = type.AllInterfaces.FirstOrDefault(i => AnalysisSymbols.Contract(i, stream ? "IStreamPipelineBehavior" : "IPipelineBehavior"));
        ISymbol? member = contract?.GetMembers("Handle").FirstOrDefault();
        IMethodSymbol? implementation = member == null ? null : type.FindImplementationForInterfaceMember(member) as IMethodSymbol;
        MethodDeclarationSyntax? method = implementation?.DeclaringSyntaxReferences.Select(r => r.GetSyntax(token)).OfType<MethodDeclarationSyntax>().FirstOrDefault();
        AnalysisProject? owner = method == null ? null : projects.FirstOrDefault(p => p.Compilation.SyntaxTrees.Contains(method.SyntaxTree));
        if (method == null || owner == null || method.Body == null && method.ExpressionBody == null)
            return new(false, PipelineContinuationUse.Unknown, null, null, [], [], "Handle source is unavailable (metadata-only, abstract, or unresolved). Conditional and exception flow cannot be determined.");
        SemanticModel model = owner.Compilation.GetSemanticModel(method.SyntaxTree);
        IMethodSymbol? declared = model.GetDeclaredSymbol(method, token);
        IParameterSymbol? continuation = declared?.Parameters.FirstOrDefault(p => p.Type is INamedTypeSymbol named &&
            (AnalysisSymbols.Contract(named, "RequestHandlerDelegate") || AnalysisSymbols.Contract(named, "StreamHandlerDelegate")));
        if (continuation == null)
            return new(true, PipelineContinuationUse.Unknown, null, null, [], [], "The continuation parameter could not be identified in Handle.");
        InvocationExpressionSyntax[] allCalls = method.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray();
        InvocationExpressionSyntax[] nextCalls = allCalls.Where(call => model.GetOperation(call, token) is IInvocationOperation operation &&
            operation.TargetMethod.MethodKind == MethodKind.DelegateInvoke && Parameter(operation.Instance)).ToArray();
        InvocationExpressionSyntax[] direct = nextCalls.Where(c => !Deferred(c)).ToArray();
        IdentifierNameSyntax[] references = method.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n =>
            SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(n, token).Symbol, continuation) &&
            !n.Ancestors().OfType<InvocationExpressionSyntax>().Any(c => AnalysisSymbols.CallName(c) == "nameof")).ToArray();
        bool forwarded = references.Any(n => !nextCalls.Any(c => c.Expression.Span.Contains(n.Span)));
        PipelineContinuationUse use = nextCalls.Any(Deferred) || forwarded ? PipelineContinuationUse.Delegated
            : direct.Length > 0 ? PipelineContinuationUse.Direct : PipelineContinuationUse.None;
        int first = direct.Length > 0 ? direct.Min(c => c.SpanStart) : int.MaxValue;
        SyntaxNode[] exits = method.DescendantNodes().Where(n => !Deferred(n) && (n is ReturnStatementSyntax or ThrowStatementSyntax or ThrowExpressionSyntax ||
            n.IsKind(SyntaxKind.YieldBreakStatement))).ToArray();
        var conditions = new List<PipelineCondition>();
        var guardedCalls = new HashSet<InvocationExpressionSyntax>();
        foreach (SyntaxNode node in method.DescendantNodes().Where(n => !Deferred(n)))
        {
            token.ThrowIfCancellationRequested();
            (string Kind, string? Expression) condition = node switch
            {
                IfStatementSyntax branch => ("if", Text(branch.Condition)),
                ConditionalExpressionSyntax branch => ("conditional", Text(branch.Condition)),
                SwitchStatementSyntax branch => ("switch", Text(branch.Expression)),
                SwitchExpressionSyntax branch => ("switch-expression", Text(branch.GoverningExpression)),
                WhileStatementSyntax loop => ("while", Text(loop.Condition)),
                DoStatementSyntax loop => ("do", Text(loop.Condition)),
                ForStatementSyntax loop => ("for", Text(loop.Condition)),
                ForEachStatementSyntax loop => ("foreach", Text(loop.Expression)),
                ForEachVariableStatementSyntax loop => ("foreach", Text(loop.Expression)),
                CatchClauseSyntax clause when clause.Filter != null || nextCalls.Any(c => clause.Span.Contains(c.Span)) => ("catch", Text(clause.Filter?.FilterExpression ?? (SyntaxNode?)clause.Declaration?.Type)),
                ConditionalAccessExpressionSyntax conditional when nextCalls.Any(c => conditional.Span.Contains(c.Span)) || references.Any(r => conditional.Expression.Span.Contains(r.Span)) => ("null-conditional", Text(conditional.Expression)),
                BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression) || binary.IsKind(SyntaxKind.CoalesceExpression)
                    => nextCalls.Any(c => binary.Span.Contains(c.Span)) ? ("short-circuit-expression", Text(binary)) : ("", null),
                _ => ("", null)
            };
            if (condition.Kind.Length == 0) continue;
            InvocationExpressionSyntax[] guarded = nextCalls.Where(c => Guards(node, c)).ToArray();
            guardedCalls.UnionWith(guarded);
            bool guards = guarded.Length > 0 || node is ConditionalAccessExpressionSyntax access && references.Any(r => access.Expression.Span.Contains(r.Span));
            bool early = exits.Any(exit => node.Span.Contains(exit.Span) && exit.SpanStart < first && !direct.Any(c => exit.Span.Contains(c.Span)));
            conditions.Add(new PipelineCondition(condition.Kind, condition.Expression ?? "(runtime condition)", guards, early, FindingLocations.From(node.GetLocation())));
        }
        bool earlyExit = direct.Length > 0 && exits.Any(e => e.SpanStart < first && !direct.Any(c => e.Span.Contains(c.Span)));
        bool? shortCircuit = use == PipelineContinuationUse.None || earlyExit || conditions.Any(c => c.PotentialEarlyExit || c.Kind == "null-conditional" && c.GuardsContinuation)
            || direct.Length > 0 && direct.All(guardedCalls.Contains) ? true
            : use == PipelineContinuationUse.Delegated ? null : false;
        var exceptions = new List<PipelineExceptionRelationship>();
        foreach (TryStatementSyntax guarded in method.DescendantNodes().OfType<TryStatementSyntax>().Where(t => !Deferred(t)))
        {
            PipelineExceptionCoverage coverage = Coverage(guarded);
            foreach (CatchClauseSyntax clause in guarded.Catches)
            {
                string? exceptionType = clause.Declaration?.Type == null ? null : model.GetTypeInfo(clause.Declaration.Type, token).Type is { } symbol
                    ? AnalysisSymbols.Display(symbol) : clause.Declaration.Type.ToString();
                var actions = new HashSet<string>(StringComparer.Ordinal);
                foreach (SyntaxNode node in clause.Block.DescendantNodes().Where(n => !Deferred(n)))
                {
                    if (node is ThrowStatementSyntax thrown) actions.Add(thrown.Expression == null ? "rethrow" : "throw replacement");
                    if (node is ThrowExpressionSyntax) actions.Add("throw replacement");
                    if (node is ReturnStatementSyntax) actions.Add("return from catch (possible fallback)");
                }
                if (actions.Count == 0) actions.Add("catch body may handle, suppress, or delegate the exception");
                exceptions.Add(new PipelineExceptionRelationship("catch", exceptionType ?? "(all exceptions)", Text(clause.Filter?.FilterExpression),
                    coverage, actions.Order(StringComparer.Ordinal).ToArray(), guarded.Finally != null, FindingLocations.From(clause.GetLocation())));
            }
            if (guarded.Finally != null)
                exceptions.Add(new PipelineExceptionRelationship("finally", null, null, coverage, ["execute finally cleanup"], true, FindingLocations.From(guarded.Finally.GetLocation())));
        }
        return new(true, use, conditions.Count > 0 ? true : use == PipelineContinuationUse.Delegated ? null : false, shortCircuit,
            conditions.Distinct().ToArray(), exceptions, use switch
            {
                PipelineContinuationUse.Delegated => "Continuation use is deferred or forwarded. Helper/lambda execution and async exception coverage are not fully resolved.",
                PipelineContinuationUse.None => "Handle does not reference its continuation parameter; no direct next step was found.",
                _ => "Source-visible control flow only. Conditions may affect pre/post work rather than whether next runs; helper effects and runtime branches are not verified."
            });

        bool Parameter(IOperation? operation)
        {
            while (operation is IConversionOperation conversion) operation = conversion.Operand;
            return operation is IParameterReferenceOperation parameter && SymbolEqualityComparer.Default.Equals(parameter.Parameter, continuation);
        }
        bool Deferred(SyntaxNode node) => node.Ancestors().TakeWhile(a => a != method)
            .Any(a => a is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
        PipelineExceptionCoverage Coverage(TryStatementSyntax guarded)
        {
            InvocationExpressionSyntax[] protectedCalls = nextCalls.Where(c => guarded.Block.Span.Contains(c.Span)).ToArray();
            if (protectedCalls.Any(Deferred)) return PipelineExceptionCoverage.DeferredOrUnknown;
            if (protectedCalls.Length == 0)
            {
                bool passesContinuation = guarded.Block.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(n, token).Symbol, continuation));
                return passesContinuation || use == PipelineContinuationUse.Delegated ? PipelineExceptionCoverage.DeferredOrUnknown : PipelineExceptionCoverage.NoContinuationProtected;
            }
            if (protectedCalls.All(c => c.Ancestors().TakeWhile(a => a != guarded).Any(a => a is AwaitExpressionSyntax)))
                return PipelineExceptionCoverage.AwaitedCompletion;
            if (protectedCalls.All(c => c.Ancestors().TakeWhile(a => a != guarded).Any(a => a is ForEachStatementSyntax loop && loop.AwaitKeyword.RawKind != 0 ||
                a is ForEachVariableStatementSyntax variableLoop && variableLoop.AwaitKeyword.RawKind != 0)))
                return PipelineExceptionCoverage.AsyncEnumeration;
            return PipelineExceptionCoverage.UnawaitedContinuation;
        }
    }

    private static bool Guards(SyntaxNode node, SyntaxNode call) => node switch
    {
        IfStatementSyntax branch => branch.Statement.Span.Contains(call.Span) || branch.Else?.Statement.Span.Contains(call.Span) == true,
        ConditionalExpressionSyntax branch => branch.WhenTrue.Span.Contains(call.Span) || branch.WhenFalse.Span.Contains(call.Span),
        SwitchStatementSyntax branch => branch.Sections.Any(section => section.Span.Contains(call.Span)),
        SwitchExpressionSyntax branch => branch.Arms.Any(arm => arm.Span.Contains(call.Span)),
        WhileStatementSyntax loop => loop.Statement.Span.Contains(call.Span),
        ForStatementSyntax loop => loop.Statement.Span.Contains(call.Span) || loop.Incrementors.Any(i => i.Span.Contains(call.Span)),
        ForEachStatementSyntax loop => loop.Statement.Span.Contains(call.Span),
        ForEachVariableStatementSyntax loop => loop.Statement.Span.Contains(call.Span),
        BinaryExpressionSyntax binary => binary.Right.Span.Contains(call.Span),
        CatchClauseSyntax clause => clause.Span.Contains(call.Span),
        _ => false
    };

    private static string? Text(SyntaxNode? syntax)
    {
        if (syntax == null) return null;
        string text = Regex.Replace(syntax.ToString(), @"\s+", " ").Trim();
        return text.Length <= 180 ? text : text[..177] + "...";
    }
}
