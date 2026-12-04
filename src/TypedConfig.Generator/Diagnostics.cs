using Microsoft.CodeAnalysis;

namespace TypedConfig.Generator;

/// <summary>All diagnostics reported by TypedConfig.</summary>
internal static class Diagnostics
{
    public static readonly DiagnosticDescriptor UnsupportedValue = new(
        id: "TCG0001",
        title: "Unsupported JSON value",
        messageFormat: "Configuration key '{0}' in '{1}' uses a value shape that TypedConfig exposes as raw JSON: {2}",
        category: "TypedConfig",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Only strings, booleans, numbers, objects, and homogeneous scalar arrays can be typed.");

    public static readonly DiagnosticDescriptor InvalidDocument = new(
        id: "TCG0002",
        title: "Invalid appsettings.json",
        messageFormat: "Cannot generate typed configuration from '{0}': {1}",
        category: "TypedConfig",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The additional file must be UTF-8 JSON whose root is an object.");

    public static readonly DiagnosticDescriptor DuplicateDocument = new(
        id: "TCG0003",
        title: "Multiple appsettings.json files",
        messageFormat: "Only the first appsettings.json is used for code generation; '{0}' is ignored",
        category: "TypedConfig",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Add exactly one appsettings.json as an AdditionalFile.");

    public static readonly DiagnosticDescriptor CaseMismatch = new(
        id: "TCG0004",
        title: "Keys differ only by case",
        messageFormat: "Configuration keys '{0}' and '{1}' differ only by case and IConfiguration reads them case-insensitively",
        category: "TypedConfig",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Rename one of the keys so the generated property cannot pick up the other value.");
}
