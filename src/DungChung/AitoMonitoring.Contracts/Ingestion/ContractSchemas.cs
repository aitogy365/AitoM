using System.Reflection;
using System.Text.Json;
using Json.Schema;

namespace AitoMonitoring.Contracts.Ingestion;

/// <summary>
/// Kiểm tra bản tin theo đúng tệp JSON Schema của ICD-R01 (nhúng nguyên văn trong dự án).
/// Bật kiểm tra "format" (uuid, date-time) vì schema dùng format làm ràng buộc.
/// </summary>
public static class ContractSchemas
{
    private static readonly Lazy<JsonSchema> BatchSchemaLazy = new(() => Load("canonical-reading-batch.schema.json"));
    private static readonly Lazy<JsonSchema> ReceiptSchemaLazy = new(() => Load("batch-receipt.schema.json"));

    public static JsonSchema BatchSchema => BatchSchemaLazy.Value;
    public static JsonSchema ReceiptSchema => ReceiptSchemaLazy.Value;

    public static SchemaCheck ValidateBatch(JsonElement payload) => Validate(BatchSchema, payload);
    public static SchemaCheck ValidateReceipt(JsonElement payload) => Validate(ReceiptSchema, payload);

    private static SchemaCheck Validate(JsonSchema schema, JsonElement payload)
    {
        var result = schema.Evaluate(payload, new EvaluationOptions
        {
            OutputFormat = OutputFormat.List,
            RequireFormatValidation = true,
        });
        if (result.IsValid) return SchemaCheck.Ok;

        var violations = (result.Details ?? [])
            .Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}"))
            .Distinct()
            .Take(50)
            .ToList();
        if (violations.Count == 0) violations.Add("Bản tin không khớp schema.");
        return new SchemaCheck(false, violations);
    }

    private static JsonSchema Load(string name)
    {
        using var stream = typeof(ContractSchemas).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Thiếu tài nguyên schema {name}.");
        using var reader = new StreamReader(stream);
        return JsonSchema.FromText(reader.ReadToEnd());
    }
}

public sealed record SchemaCheck(bool IsValid, IReadOnlyList<string> Violations)
{
    public static readonly SchemaCheck Ok = new(true, []);
}
