using Microsoft.CodeAnalysis;

namespace SharpFlare.SourceGenerator;

internal static class DiagnosticDescriptors
{
    private const string Category = "SharpFlare";

    public static readonly DiagnosticDescriptor MultipleWorkers = new(
        id: "SF0001",
        title: "Multiple [Worker] classes found",
        messageFormat: "Multiple classes are decorated with [Worker]: '{0}'. Only one [Worker] entrypoint is allowed per Worker assembly.",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidWorkerBaseType = new(
        id: "SF0002",
        title: "Invalid [Worker] base class",
        messageFormat: "[Worker] class '{0}' must inherit from SharpFlare.WorkerEntrypoint",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidDurableObjectBaseType = new(
        id: "SF0003",
        title: "Invalid [DurableObject] base class",
        messageFormat: "[DurableObject] class '{0}' must inherit from SharpFlare.DurableObjectBase",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NonInstantiableEntrypoint = new(
        id: "SF0004",
        title: "Entrypoint class cannot be instantiated",
        messageFormat: "Class '{0}' marked with [{1}] cannot be abstract or generic and must declare an accessible parameterless constructor",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidDurableObjectExportName = new(
        id: "SF0005",
        title: "Invalid or duplicate [DurableObject] export name",
        messageFormat: "[DurableObject] export name '{0}' on '{1}' must be a unique, valid JavaScript identifier",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NonOverridingHandlerMethod = new(
        id: "SF0006",
        title: "Handler method does not override base handler",
        messageFormat: "Method '{0}' on '{1}' matches a {2} handler name but is not marked 'override' with the expected signature, so it will not be invoked",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor DurableObjectMissingFromWranglerConfig = new(
        id: "SF0007",
        title: "Durable Object not listed in wrangler config",
        messageFormat: "[DurableObject] class '{0}' (export name '{1}') is not listed in wrangler config 'durable_objects.bindings'",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);
}
