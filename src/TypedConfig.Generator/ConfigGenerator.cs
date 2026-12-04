using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace TypedConfig.Generator;

/// <summary>
/// Reads <c>appsettings.json</c> AdditionalFiles and emits <c>AppConfig</c>, a strongly typed
/// accessor over the same keys. Missing or malformed values fail at first access instead of
/// surfacing as <c>null</c> deep inside the application.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class ConfigGenerator : IIncrementalGenerator
{
    internal const string FileName = "appsettings.json";

    internal static readonly DiagnosticDescriptor UnsupportedValue = new(
        id: "TCG0001",
        title: "Unsupported JSON value",
        messageFormat: "Configuration key '{0}' in '{1}' uses a value shape that TypedConfig exposes as raw JSON: {2}",
        category: "TypedConfig",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    internal static readonly DiagnosticDescriptor InvalidDocument = new(
        id: "TCG0002",
        title: "Invalid appsettings.json",
        messageFormat: "Cannot generate typed configuration from '{0}': {1}",
        category: "TypedConfig",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor DuplicateDocument = new(
        id: "TCG0003",
        title: "Multiple appsettings.json files",
        messageFormat: "Only the first appsettings.json is used for code generation; '{0}' is ignored",
        category: "TypedConfig",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var input = context.AdditionalTextsProvider
            .Where(static file => string.Equals(Path.GetFileName(file.Path), FileName, StringComparison.OrdinalIgnoreCase))
            .Select(static (file, cancellationToken) => new ConfigFile(file.Path, file.GetText(cancellationToken)?.ToString()))
            .Collect()
            .Select(static (files, _) => Build(files));

        context.RegisterSourceOutput(input, static (production, emission) =>
        {
            foreach (var diagnostic in emission.Diagnostics)
            {
                production.ReportDiagnostic(diagnostic);
            }

            if (emission.Source is not null)
            {
                production.AddSource(emission.HintName, emission.Source);
            }
        });
    }

    private static Emission Build(ImmutableArray<ConfigFile> files)
    {
        if (files.Length == 0)
        {
            return Emission.Empty;
        }

        var diagnostics = new List<Diagnostic>();
        for (var i = 1; i < files.Length; i++)
        {
            diagnostics.Add(Diagnostic.Create(DuplicateDocument, Location.None, files[i].Path));
        }

        var file = files[0];
        if (file.Text is null)
        {
            diagnostics.Add(Diagnostic.Create(InvalidDocument, Location.None, file.Path, "the file is not valid UTF-8 text"));
            return new Emission(string.Empty, null, diagnostics.ToImmutableArray());
        }

        var root = JsonParser.Parse(file.Text, file.Path, diagnostics);
        if (root is null)
        {
            return new Emission(string.Empty, null, diagnostics.ToImmutableArray());
        }

        NameAllocator.Assign(root);
        var source = ConfigEmitter.Emit(root);
        return new Emission("appsettings.g.cs", source, diagnostics.ToImmutableArray());
    }

    internal sealed class ConfigFile
    {
        public ConfigFile(string path, string? text)
        {
            Path = path;
            Text = text;
        }

        public string Path { get; }

        public string? Text { get; }
    }

    private sealed class Emission
    {
        public static readonly Emission Empty = new(string.Empty, null, ImmutableArray<Diagnostic>.Empty);

        public Emission(string hintName, string? source, ImmutableArray<Diagnostic> diagnostics)
        {
            HintName = hintName;
            Source = source;
            Diagnostics = diagnostics;
        }

        public string HintName { get; }

        public string? Source { get; }

        public ImmutableArray<Diagnostic> Diagnostics { get; }
    }
}

internal static class JsonParser
{
    public static ConfigNode? Parse(string json, string filePath, List<Diagnostic> diagnostics)
    {
        var index = 0;
        try
        {
            SkipWhitespace(json, ref index);
            if (Peek(json, index) != '{')
            {
                throw new FormatException("the root value must be a JSON object");
            }

            var root = ParseObject(json, ref index, string.Empty, string.Empty, 0, filePath, diagnostics);
            SkipWhitespace(json, ref index);
            if (index != json.Length)
            {
                throw new FormatException($"unexpected content at offset {index}");
            }

            return root;
        }
        catch (FormatException error)
        {
            diagnostics.Add(Diagnostic.Create(
                ConfigGenerator.InvalidDocument,
                Location.None,
                filePath,
                error.Message));
            return null;
        }
    }

    private static ConfigNode ParseValue(
        string json,
        ref int index,
        string key,
        string path,
        int depth,
        string filePath,
        List<Diagnostic> diagnostics)
    {
        if (depth > 16)
        {
            throw new FormatException($"nesting under '{path}' is deeper than 16 levels");
        }

        SkipWhitespace(json, ref index);
        var node = new ConfigNode(key, path);
        switch (Peek(json, index))
        {
            case '{':
                return ParseObject(json, ref index, key, path, depth, filePath, diagnostics);
            case '[':
                return ParseArray(json, ref index, key, path, depth, filePath, diagnostics);
            case '"':
                index++;
                node.Kind = ConfigKind.String;
                node.TypeName = ParseString(json, ref index);
                return node;
            case 't':
                Expect(json, ref index, "true");
                node.Kind = ConfigKind.Boolean;
                return node;
            case 'f':
                Expect(json, ref index, "false");
                node.Kind = ConfigKind.Boolean;
                return node;
            case 'n':
                Expect(json, ref index, "null");
                node.Kind = ConfigKind.Raw;
                diagnostics.Add(Unsupported(filePath, path, "null"));
                return node;
            default:
                node.Kind = ParseNumber(json, ref index);
                return node;
        }
    }

    private static ConfigNode ParseObject(
        string json,
        ref int index,
        string key,
        string path,
        int depth,
        string filePath,
        List<Diagnostic> diagnostics)
    {
        var node = new ConfigNode(key, path)
        {
            Kind = ConfigKind.Object,
            Children = new Dictionary<string, ConfigNode>(StringComparer.Ordinal),
        };

        index++;
        SkipWhitespace(json, ref index);
        if (Peek(json, index) == '}')
        {
            index++;
            return node;
        }

        while (true)
        {
            SkipWhitespace(json, ref index);
            if (Peek(json, index) != '"')
            {
                throw new FormatException($"expected a property name at offset {index}");
            }

            index++;
            var name = ParseString(json, ref index);
            SkipWhitespace(json, ref index);
            if (Peek(json, index) != ':')
            {
                throw new FormatException($"expected ':' after property '{name}' at offset {index}");
            }

            index++;
            var childPath = path.Length == 0 ? name : path + ":" + name;
            node.Children[name] = ParseValue(json, ref index, name, childPath, depth + 1, filePath, diagnostics);

            SkipWhitespace(json, ref index);
            var separator = Peek(json, index);
            if (separator == ',')
            {
                index++;
                continue;
            }

            if (separator == '}')
            {
                index++;
                return node;
            }

            throw new FormatException($"expected ',' or '}}' at offset {index}");
        }
    }

    private static ConfigNode ParseArray(
        string json,
        ref int index,
        string key,
        string path,
        int depth,
        string filePath,
        List<Diagnostic> diagnostics)
    {
        var node = new ConfigNode(key, path) { Kind = ConfigKind.Raw };
        var elements = new List<ConfigNode>();

        index++;
        SkipWhitespace(json, ref index);
        if (Peek(json, index) == ']')
        {
            index++;
            diagnostics.Add(Unsupported(filePath, path, "empty array; element type cannot be inferred"));
            return node;
        }

        while (true)
        {
            elements.Add(ParseValue(json, ref index, key, path, depth + 1, filePath, diagnostics));
            SkipWhitespace(json, ref index);
            var separator = Peek(json, index);
            if (separator == ',')
            {
                index++;
                continue;
            }

            if (separator == ']')
            {
                index++;
                break;
            }

            throw new FormatException($"expected ',' or ']' at offset {index}");
        }

        var elementKind = elements[0].Kind;
        if (!elementKind.IsScalar() || elements.Any(element => !element.Kind.IsScalar() || element.Kind != elementKind))
        {
            diagnostics.Add(Unsupported(filePath, path, "mixed or non-scalar array"));
            return node;
        }

        node.Kind = elementKind.ToArrayKind();
        return node;
    }

    private static ConfigKind ParseNumber(string json, ref int index)
    {
        var start = index;
        while (index < json.Length && (char.IsDigit(json[index]) || json[index] is '-' or '+' or '.' or 'e' or 'E'))
        {
            index++;
        }

        var token = json.Substring(start, index - start);
        if (token.Length == 0)
        {
            throw new FormatException($"unexpected character '{Peek(json, index)}' at offset {index}");
        }

        if (int.TryParse(token, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _))
        {
            return ConfigKind.Integer;
        }

        if (double.TryParse(token, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
        {
            return ConfigKind.Double;
        }

        throw new FormatException($"'{token}' at offset {start} is not a number");
    }

    private static string ParseString(string json, ref int index)
    {
        var builder = new StringBuilder();
        while (true)
        {
            if (index >= json.Length)
            {
                throw new FormatException("unterminated string");
            }

            var character = json[index++];
            if (character == '"')
            {
                return builder.ToString();
            }

            if (character != '\\')
            {
                builder.Append(character);
                continue;
            }

            if (index >= json.Length)
            {
                throw new FormatException("unterminated escape sequence");
            }

            var escape = json[index++];
            switch (escape)
            {
                case '"': builder.Append('"'); break;
                case '\\': builder.Append('\\'); break;
                case '/': builder.Append('/'); break;
                case 'b': builder.Append('\b'); break;
                case 'f': builder.Append('\f'); break;
                case 'n': builder.Append('\n'); break;
                case 'r': builder.Append('\r'); break;
                case 't': builder.Append('\t'); break;
                case 'u':
                    if (index + 4 > json.Length ||
                        !ushort.TryParse(json.Substring(index, 4), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var code))
                    {
                        throw new FormatException($"invalid unicode escape at offset {index}");
                    }

                    builder.Append((char)code);
                    index += 4;
                    break;
                default:
                    throw new FormatException($"unknown escape '\\{escape}' at offset {index}");
            }
        }
    }

    private static void Expect(string json, ref int index, string literal)
    {
        if (string.CompareOrdinal(json, index, literal, 0, literal.Length) != 0)
        {
            throw new FormatException($"expected '{literal}' at offset {index}");
        }

        index += literal.Length;
    }

    private static void SkipWhitespace(string json, ref int index)
    {
        while (index < json.Length && json[index] is ' ' or '\t' or '\r' or '\n')
        {
            index++;
        }
    }

    private static char Peek(string json, int index) => index < json.Length ? json[index] : '\0';

    private static Diagnostic Unsupported(string filePath, string path, string reason) =>
        Diagnostic.Create(UnsupportedValue, Location.None, path, filePath, reason);
}

internal static class NameAllocator
{
    public static void Assign(ConfigNode root)
    {
        root.TypeName = "AppConfig";
        var typeNames = new HashSet<string>(StringComparer.Ordinal) { root.TypeName };
        AssignTypes(root, string.Empty, typeNames);
        AssignProperties(root);
    }

    private static void AssignTypes(ConfigNode node, string parentName, HashSet<string> used)
    {
        if (node.Children is null)
        {
            return;
        }

        foreach (var child in node.Children.Values)
        {
            if (child.Kind != ConfigKind.Object)
            {
                continue;
            }

            var stem = parentName + ToPascal(child.Key);
            var candidate = stem + "Config";
            var suffix = 2;
            while (!used.Add(candidate))
            {
                candidate = stem + suffix++ + "Config";
            }

            child.TypeName = candidate;
            AssignTypes(child, stem, used);
        }
    }

    private static void AssignProperties(ConfigNode node)
    {
        if (node.Children is null)
        {
            return;
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in node.Children.Values)
        {
            var stem = ToPascal(child.Key);
            var candidate = stem;
            var suffix = 2;
            while (!used.Add(candidate))
            {
                candidate = stem + suffix++;
            }

            child.PropertyName = candidate;
            AssignProperties(child);
        }
    }

    private static string ToPascal(string value)
    {
        var builder = new StringBuilder(value.Length);
        var upper = true;
        foreach (var character in value)
        {
            if (!char.IsLetterOrDigit(character))
            {
                upper = true;
                continue;
            }

            builder.Append(upper ? char.ToUpperInvariant(character) : character);
            upper = false;
        }

        if (builder.Length == 0)
        {
            return "Value";
        }

        if (char.IsDigit(builder[0]))
        {
            builder.Insert(0, 'K');
        }

        return builder.ToString();
    }
}
