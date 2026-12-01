using System.Text.Json;
using System.Text.Json.Serialization;

namespace ServerLifecycleManager.Application.Workflows;

public sealed record WorkflowExchangeDocument
{
	public required int Version { get; init; }
	public required string Name { get; init; }
	public required string Description { get; init; }
	public required string MachineType { get; init; }
	public required bool IsActive { get; init; }
	public required List<WorkflowExchangeStep> Steps { get; init; }
}

public sealed record WorkflowExchangeStep
{
	public required string Name { get; init; }
	public required string Description { get; init; }
	public required string Mode { get; init; }
	public required bool IsRequired { get; init; }
	public required string ResponsibleRole { get; init; }
}

public static class WorkflowExchange
{
	public const int MaxFileBytes = 131_072;
	private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
	{
		WriteIndented = true,
		MaxDepth = 8,
		UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
	};

	public static string Export(WorkflowInfo workflow) => JsonSerializer.Serialize(new WorkflowExchangeDocument
	{
		Version = 1,
		Name = workflow.Name,
		Description = workflow.Description,
		MachineType = workflow.MachineType,
		IsActive = workflow.IsActive,
		Steps = workflow.Steps.OrderBy(step => step.Order).Select(step => new WorkflowExchangeStep
		{
			Name = step.Name,
			Description = step.Description,
			Mode = step.Mode,
			IsRequired = step.IsRequired,
			ResponsibleRole = step.ResponsibleRole
		}).ToList()
	}, Options);

	public static WorkflowExchangeDocument Import(string json)
	{
		var document = JsonSerializer.Deserialize<WorkflowExchangeDocument>(json, Options)
			?? throw new JsonException("Le fichier ne contient pas de workflow.");
		if (document.Version != 1)
			throw new JsonException("La version du fichier n’est pas prise en charge.");
		if (string.IsNullOrWhiteSpace(document.Name) || document.Name.Trim().Length > 150
			|| document.Description is null || document.Description.Length > 1000
			|| !WorkflowMachineTypes.All.Contains(document.MachineType)
			|| document.Steps is null || document.Steps.Count is < 1 or > 30)
			throw new JsonException("Les propriétés du workflow sont invalides.");
		foreach (var step in document.Steps)
		{
			if (step is null || string.IsNullOrWhiteSpace(step.Name) || step.Name.Trim().Length > 150
				|| step.Description is null || step.Description.Length > 500
				|| !WorkflowStepModes.All.Contains(step.Mode)
				|| string.IsNullOrWhiteSpace(step.ResponsibleRole) || step.ResponsibleRole.Length > 50)
				throw new JsonException("Une étape du workflow est invalide.");
		}
		return document;
	}
}
