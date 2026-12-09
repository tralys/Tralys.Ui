using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Tralys.Ui.Analyzers;

public sealed partial class UserCodeAnalyzer
{
    sealed class Reach(IAssemblySymbol assembly, Types types)
    {
        readonly ConcurrentBag<Use> _called = [];
        readonly ConcurrentBag<(Use From, IParameterSymbol To)> _passed = [];
        readonly ConcurrentBag<(ISymbol Caller, ISymbol Local)> _locals = [];
        readonly ConcurrentBag<(Location At, ISymbol Held, IParameterSymbol To)> _handed = [];

        readonly record struct Use(ISymbol Function, IParameterSymbol Parameter)
        {
            public bool Own =>
                SymbolEqualityComparer.Default.Equals(Parameter.ContainingSymbol, Function);

            public bool Equals(Use other) =>
                SymbolEqualityComparer.Default.Equals(Function, other.Function)
                && SymbolEqualityComparer.Default.Equals(Parameter, other.Parameter);

            public override int GetHashCode() =>
                SymbolEqualityComparer.Default.GetHashCode(Function) * 31
                + SymbolEqualityComparer.Default.GetHashCode(Parameter);
        }

        public void Add(OperationAnalysisContext context)
        {
            var operation = context.Operation;
            var container = context.ContainingSymbol;
            if (Guarded(operation, container, types))
                return;
            var function = Function(operation, container);
            switch (operation)
            {
                case IInvocationOperation
                {
                    TargetMethod.MethodKind: MethodKind.DelegateInvoke
                } invocation:
                    if (invocation.TargetMethod.ReturnsVoid)
                    {
                        foreach (var called in ParametersIn(invocation.Instance, container))
                            _called.Add(new Use(function, called));
                    }
                    break;
                case IInvocationOperation invocation:
                    Calls(
                        function,
                        invocation.TargetMethod,
                        invocation.Instance,
                        invocation.Arguments,
                        operation,
                        container
                    );
                    break;
                case IObjectCreationOperation { Constructor: { } constructor } creation:
                    Calls(function, constructor, null, creation.Arguments, operation, container);
                    break;
            }
        }

        void Calls(
            ISymbol function,
            IMethodSymbol method,
            IOperation? receiver,
            ImmutableArray<IArgumentOperation> arguments,
            IOperation call,
            ISymbol container
        )
        {
            var callee = Implemented(method, out var receives);
            if (!SymbolEqualityComparer.Default.Equals(callee.ContainingAssembly, assembly))
                return;
            if (callee.MethodKind == MethodKind.LocalFunction)
                _locals.Add((function, callee));
            if (receives && receiver is not null)
                Hands(function, receiver, callee.Parameters[0], call, container);
            foreach (var argument in arguments)
            {
                if (Normalize(argument.Parameter, container) is { } to)
                    Hands(function, argument.Value, to, call, container);
            }
        }

        void Hands(
            ISymbol function,
            IOperation value,
            IParameterSymbol to,
            IOperation call,
            ISymbol container
        )
        {
            if (HeldIn(value, container, types) is { } held)
                _handed.Add((call.Syntax.GetLocation(), held, to));
            foreach (var from in ParametersIn(value, container))
                _passed.Add((new Use(function, from), to));
        }

        IEnumerable<IParameterSymbol> ParametersIn(IOperation? value, ISymbol container)
        {
            foreach (var parameter in HandedIn(value, container, types))
                if (Normalize(parameter, container) is { } normalized)
                    yield return normalized;
        }

        static ISymbol Function(IOperation operation, ISymbol container)
        {
            for (var at = operation.Parent; at is not null; at = at.Parent)
            {
                switch (at)
                {
                    case IAnonymousFunctionOperation lambda:
                        return lambda.Symbol;
                    case ILocalFunctionOperation local:
                        return UiCore.Definition(local.Symbol);
                }
            }
            return container is IMethodSymbol method ? Implemented(method, out _) : container;
        }

        static IParameterSymbol? Normalize(IParameterSymbol? parameter, ISymbol container)
        {
            if (parameter is null)
                return null;
            switch (parameter.ContainingSymbol)
            {
                case IMethodSymbol method:
                    var callee = Implemented(method, out var receives);
                    var at = parameter.Ordinal + (receives ? 1 : 0);
                    return at < callee.Parameters.Length ? callee.Parameters[at] : null;
                case INamedTypeSymbol { TypeKind: TypeKind.Extension }
                    when container is IMethodSymbol member:
                    var implementation = Implemented(member, out var received);
                    return received ? implementation.Parameters[0] : null;
                default:
                    return null;
            }
        }

        // An extension member's static implementation shares its declaration; its name alone matches overloads too.
        static IMethodSymbol Implemented(IMethodSymbol method, out bool receives)
        {
            method = UiCore.Definition(method);
            receives = false;
            if (
                method.ContainingType
                    is not { TypeKind: TypeKind.Extension, ContainingType: { } owner }
                || method.Locations.FirstOrDefault() is not { } at
            )
                return method;
            foreach (var member in owner.GetMembers(method.Name))
            {
                if (member is IMethodSymbol implementation && implementation.Locations.Contains(at))
                {
                    receives = !method.IsStatic && implementation.Parameters.Length > 0;
                    return implementation;
                }
            }
            return method;
        }

        public void Report(CompilationAnalysisContext context)
        {
            var into = new Dictionary<IParameterSymbol, List<Use>>(SymbolEqualityComparer.Default);
            foreach (var (from, to) in _passed.OrderBy(p => p.From, Uses))
                Listed(into, to).Add(from);
            var callers = new Dictionary<ISymbol, List<ISymbol>>(SymbolEqualityComparer.Default);
            foreach (var (caller, local) in _locals.OrderBy(l => l.Caller, Symbols))
                Listed(callers, local).Add(caller);

            var via = new Dictionary<Use, Use?>();
            var queue = new Queue<Use>();
            foreach (var called in _called.OrderBy(u => u, Uses))
                Reach(called, null);
            while (queue.Count > 0)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                var use = queue.Dequeue();
                if (use.Own)
                {
                    if (into.TryGetValue(use.Parameter, out var froms))
                    {
                        foreach (var from in froms)
                            Reach(from, use);
                    }
                }
                else if (callers.TryGetValue(use.Function, out var outer))
                {
                    foreach (var caller in outer)
                        Reach(new Use(caller, use.Parameter), use);
                }
            }

            foreach (var (at, held, to) in _handed)
            {
                var use = new Use(to.ContainingSymbol, to);
                if (via.ContainsKey(use))
                    context.ReportDiagnostic(
                        Diagnostic.Create(
                            Handed,
                            at,
                            held.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat),
                            Path(use, via)
                        )
                    );
            }

            void Reach(Use use, Use? from)
            {
                if (via.ContainsKey(use))
                    return;
                via.Add(use, from);
                queue.Enqueue(use);
            }
        }

        static List<TValue> Listed<TKey, TValue>(Dictionary<TKey, List<TValue>> lists, TKey key)
            where TKey : notnull
        {
            if (!lists.TryGetValue(key, out var list))
                lists.Add(key, list = []);
            return list;
        }

        static string Path(Use use, Dictionary<Use, Use?> via)
        {
            var names = new List<string>();
            for (Use? at = use; at is { } step; at = via[step])
                names.Add(UiCore.Name(step.Function));
            return string.Join(" → ", names);
        }

        static readonly IComparer<ISymbol> Symbols = Comparer<ISymbol>.Create(UiCore.Order);

        static readonly IComparer<Use> Uses = Comparer<Use>.Create(
            static (a, b) =>
            {
                var byFunction = UiCore.Order(a.Function, b.Function);
                return byFunction != 0
                    ? byFunction
                    : a.Parameter.Ordinal.CompareTo(b.Parameter.Ordinal);
            }
        );
    }
}
