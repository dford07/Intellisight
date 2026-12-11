using System;
using System.Collections.Concurrent;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.VisualStudio.LanguageServices;

namespace Intellisight.Services
{
    internal sealed class SourceLocation
    {
        public SourceLocation(string path, int line)
        {
            Path = path;
            Line = line;
        }

        public string Path { get; }

        /// <summary>0-based line.</summary>
        public int Line { get; }
    }

    /// <summary>Finds where a telemetry issue lives in the open solution, using Roslyn.</summary>
    [Export(typeof(SourceLocator))]
    [PartCreationPolicy(CreationPolicy.Shared)]
    internal sealed class SourceLocator
    {
        private static readonly SymbolDisplayFormat TypeFormat = new SymbolDisplayFormat(
            globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
            genericsOptions: SymbolDisplayGenericsOptions.None);

        private readonly VisualStudioWorkspace _workspace;
        private readonly ConcurrentDictionary<string, SourceLocation> _methodCache = new ConcurrentDictionary<string, SourceLocation>(StringComparer.Ordinal);

        [ImportingConstructor]
        public SourceLocator(VisualStudioWorkspace workspace)
        {
            _workspace = workspace;
            _workspace.WorkspaceChanged += (sender, e) => _methodCache.Clear();
        }

        /// <summary>
        /// Prefers the file and line from the stack trace (exact, but only present when symbols
        /// were deployed) and otherwise looks the method up by name.
        /// </summary>
        public async Task<SourceLocation> LocateAsync(string methodKey, string fileName, int line, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrEmpty(fileName) && line > 0)
            {
                var path = FindDocument(fileName);
                if (path != null) return new SourceLocation(path, line - 1);
            }

            if (string.IsNullOrEmpty(methodKey)) return null;

            if (_methodCache.TryGetValue(methodKey, out var cached)) return cached;

            var location = await FindMethodAsync(methodKey, cancellationToken).ConfigureAwait(false);
            if (location != null)
            {
                _methodCache[methodKey] = location;
            }
            return location;
        }

        /// <summary>
        /// Stack traces carry the path from the build machine, so match on the file name and
        /// pick the solution document that shares the longest run of trailing folders.
        /// </summary>
        private string FindDocument(string telemetryPath)
        {
            var wanted = SplitPath(telemetryPath);
            if (wanted.Length == 0) return null;

            string best = null;
            var bestScore = 0;

            foreach (var project in _workspace.CurrentSolution.Projects)
            {
                foreach (var document in project.Documents)
                {
                    if (document.FilePath == null) continue;

                    var candidate = SplitPath(document.FilePath);
                    var score = 0;
                    while (score < wanted.Length && score < candidate.Length &&
                           string.Equals(wanted[wanted.Length - 1 - score], candidate[candidate.Length - 1 - score], StringComparison.OrdinalIgnoreCase))
                    {
                        score++;
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = document.FilePath;
                    }
                }
            }

            return best;
        }

        private static string[] SplitPath(string path)
        {
            return (path ?? string.Empty).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private async Task<SourceLocation> FindMethodAsync(string methodKey, CancellationToken cancellationToken)
        {
            var isConstructor = methodKey.EndsWith("..ctor", StringComparison.Ordinal) || methodKey.EndsWith("..cctor", StringComparison.Ordinal);

            string typeName;
            string memberName;
            if (isConstructor)
            {
                typeName = methodKey.Substring(0, methodKey.LastIndexOf("..", StringComparison.Ordinal));
                var typeDot = typeName.LastIndexOf('.');
                memberName = typeDot >= 0 ? typeName.Substring(typeDot + 1) : typeName;
            }
            else
            {
                var dot = methodKey.LastIndexOf('.');
                if (dot <= 0) return null;
                typeName = methodKey.Substring(0, dot);
                memberName = methodKey.Substring(dot + 1);
            }

            foreach (var project in _workspace.CurrentSolution.Projects)
            {
                if (project.Language != LanguageNames.CSharp) continue;

                var filter = isConstructor ? SymbolFilter.Type : SymbolFilter.Member;
                var declarations = await SymbolFinder
                    .FindDeclarationsAsync(project, memberName, false, filter, cancellationToken)
                    .ConfigureAwait(false);

                foreach (var symbol in declarations)
                {
                    ISymbol match = null;

                    if (isConstructor)
                    {
                        if (symbol is INamedTypeSymbol type && type.ToDisplayString(TypeFormat) == typeName)
                        {
                            match = type.InstanceConstructors.FirstOrDefault(c => c.Locations.Any(l => l.IsInSource)) ?? (ISymbol)type;
                        }
                    }
                    else if (symbol.ContainingType != null && symbol.ContainingType.ToDisplayString(TypeFormat) == typeName)
                    {
                        match = symbol;
                    }

                    var location = match?.Locations.FirstOrDefault(l => l.IsInSource);
                    if (location == null) continue;

                    var span = location.GetLineSpan();
                    if (!string.IsNullOrEmpty(span.Path) && File.Exists(span.Path))
                    {
                        return new SourceLocation(span.Path, span.StartLinePosition.Line);
                    }
                }
            }

            return null;
        }
    }
}
