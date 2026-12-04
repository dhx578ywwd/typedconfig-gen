using System;
using System.Collections.Generic;

namespace TypedConfig.Generator;

internal enum ConfigKind
{
    String,
    Boolean,
    Integer,
    Double,
    Object,
    StringArray,
    BooleanArray,
    IntegerArray,
    DoubleArray,
    Raw,
}

/// <summary>A node of the parsed appsettings.json tree.</summary>
internal sealed class ConfigNode
{
    public ConfigNode(string key, string path)
    {
        Key = key;
        Path = path;
    }

    public string Key { get; }

    /// <summary>Colon-separated configuration path, used in generated error messages.</summary>
    public string Path { get; }

    public ConfigKind Kind { get; set; } = ConfigKind.String;

    public string TypeName { get; set; } = string.Empty;

    public string PropertyName { get; set; } = string.Empty;

    public Dictionary<string, ConfigNode>? Children { get; set; }
}

internal static class ConfigKinds
{
    public static bool IsScalar(this ConfigKind kind) => kind switch
    {
        ConfigKind.String or ConfigKind.Boolean or ConfigKind.Integer or ConfigKind.Double => true,
        _ => false,
    };

    public static string ElementType(this ConfigKind kind) => kind switch
    {
        ConfigKind.StringArray => "string",
        ConfigKind.BooleanArray => "bool",
        ConfigKind.IntegerArray => "int",
        ConfigKind.DoubleArray => "double",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static ConfigKind ToArrayKind(this ConfigKind kind) => kind switch
    {
        ConfigKind.String => ConfigKind.StringArray,
        ConfigKind.Boolean => ConfigKind.BooleanArray,
        ConfigKind.Integer => ConfigKind.IntegerArray,
        ConfigKind.Double => ConfigKind.DoubleArray,
        _ => ConfigKind.Raw,
    };

    public static ConfigKind ToElementKind(this ConfigKind kind) => kind switch
    {
        ConfigKind.StringArray => ConfigKind.String,
        ConfigKind.BooleanArray => ConfigKind.Boolean,
        ConfigKind.IntegerArray => ConfigKind.Integer,
        ConfigKind.DoubleArray => ConfigKind.Double,
        _ => ConfigKind.Raw,
    };
}
