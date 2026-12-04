# Analyzer rules

TypedConfig reports four rules. Warnings still produce code; only TCG0002 suppresses generation.

## TCG0001 - Unsupported JSON value

The value cannot be represented by a generated property. This covers `null`, empty arrays, mixed
arrays, and arrays of objects. The key is generated as a raw JSON string property named
`<Property>Json`, so the rest of the document still compiles.

Fix: give the value a consistent scalar shape, or read the raw property and parse it yourself.

## TCG0002 - Invalid appsettings.json

The additional file is not valid UTF-8 JSON, or its root is not an object. No code is generated and
`GetAppConfig` will not exist.

Fix: correct the JSON and rebuild.

## TCG0003 - Multiple appsettings.json files

More than one `AdditionalFile` has that file name. Only the first one, in item order, is used.

Fix: list exactly one `appsettings.json` in the project file.

## TCG0004 - Keys differ only by case

Two keys that share a parent differ only in casing, for example `Service:Host` and `Service:host`.
`IConfiguration` is case-insensitive, so both generated properties read the same underlying value.

Fix: rename one key, usually to the casing the code already uses.

## Suppressing a rule

Rules are ordinary analyzer diagnostics, so the standard mechanisms work:

```xml
<NoWarn>$(NoWarn);TCG0001</NoWarn>
```
