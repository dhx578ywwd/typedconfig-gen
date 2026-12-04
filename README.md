# typedconfig-gen

An incremental source generator that reads `appsettings.json` at compile time and emits
`TypedConfig.AppConfig`, a strongly typed accessor for the same keys.

`IConfiguration["..."]` returns `string?`, so a typo in a key name or a missing value only shows up
at runtime, usually as a `NullReferenceException` far from the configuration. This generator moves
that failure to the property access and gives every key a real type (`string`, `bool`, `int`,
`double`, or a list of those). The generated code is plain C#, no reflection, and trims cleanly.

## Target frameworks

- The generator targets `netstandard2.0`, as required by the Roslyn compiler host.
- Generated code only needs `Microsoft.Extensions.Configuration.Abstractions`, so it works in
  `net8.0` and later web, worker, and console applications.

## Install

Reference the generator as an analyzer, not as a runtime library:

```xml
<ItemGroup>
  <ProjectReference Include="../src/TypedConfig.Generator/TypedConfig.Generator.csproj"
                    OutputItemType="Analyzer"
                    ReferenceOutputAssembly="false" />
  <AdditionalFiles Include="appsettings.json" />
</ItemGroup>
```

The file must be named `appsettings.json` and listed as an `AdditionalFile`.

## Usage

Given:

```json
{
  "Service": {
    "Name": "orders-api",
    "MaxConnections": 32
  },
  "Telemetry": {
    "Enabled": true,
    "Exporters": ["otlp"]
  }
}
```

the generator produces:

```csharp
var config = app.Configuration.GetAppConfig();

string name = config.Service.Name;                 // throws when Service:Name is missing
int max = config.Service.MaxConnections;           // throws when the value is not an int
IReadOnlyList<string> exporters = config.Telemetry.Exporters;
```

`GetAppConfig` is an extension method on `IConfiguration`; every property resolves its own key, so a
missing section only fails when a property below it is read.

## Analyzer rules

| Id | Severity | Meaning |
| --- | --- | --- |
| TCG0001 | warning | A value shape that cannot be typed (null, mixed array, array of objects) is exposed as raw JSON through a `<Name>Json` string property. |
| TCG0002 | error | The file is not valid JSON or its root is not an object; no code is generated. |
| TCG0003 | warning | More than one `appsettings.json` was supplied; only the first is used. |
| TCG0004 | warning | Two keys under the same parent differ only by case, which `IConfiguration` reads as one key. |

Full rule descriptions and suppression instructions are in [docs/rules.md](docs/rules.md).

## Layout

```
src/TypedConfig.Generator/
  ConfigGenerator.cs   incremental pipeline, JSON parser, diagnostics
  ConfigModel.cs       parsed node model and kind helpers
  ConfigEmitter.cs     C# emission for AppConfig, nested classes, and the accessor
  Diagnostics.cs       diagnostic descriptors and help text
docs/rules.md          every analyzer rule with a fix
samples/ApiSample/     minimal API using the generated accessor
```

## Limits

- Arrays must be homogeneous and contain scalars; arrays of objects fall back to raw JSON.
- Nesting is limited to 16 levels.
- Duplicate JSON keys keep the last value.
- Numbers are exposed as `int` or `double` only.

## License

MIT
