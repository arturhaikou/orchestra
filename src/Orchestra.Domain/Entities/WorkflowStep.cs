using Orchestra.Domain.Enums;

namespace Orchestra.Domain.Entities;

public class WorkflowStep
{
    public Guid Id { get; private set; }
    public Guid WorkflowDefinitionId { get; private set; }
    public int Order { get; private set; }
    public Guid? AgentId { get; private set; }
    public string? ModelOverride { get; private set; }
    public string? ReasoningEffortOverride { get; private set; }
    public string? InstructionOverride { get; private set; }
    public bool PassPreviousOutput { get; private set; }
    public WorkflowStepType StepType { get; private set; } = WorkflowStepType.Agent;
    public string? Condition { get; private set; }
    public Guid? TrueNextStepId { get; private set; }
    public Guid? FalseNextStepId { get; private set; }
    public int? MaxRetries { get; private set; }
    public bool ForceFreshContextOnRetry { get; private set; }

    private WorkflowStep() { }

    public static WorkflowStep Create(
        Guid id,
        Guid workflowDefinitionId,
        int order,
        Guid? agentId,
        string? instructionOverride,
        bool passPreviousOutput,
        WorkflowStepType stepType = WorkflowStepType.Agent,
        string? condition = null,
        Guid? trueNextStepId = null,
        Guid? falseNextStepId = null,
        int? maxRetries = null,
        bool forceFreshContextOnRetry = false,
        string? modelOverride = null,
        string? reasoningEffortOverride = null)
    {
        if (workflowDefinitionId == Guid.Empty)
            throw new ArgumentException("WorkflowDefinition ID is required.", nameof(workflowDefinitionId));

        if (stepType == WorkflowStepType.Agent && (agentId == null || agentId == Guid.Empty))
            throw new ArgumentException("Agent ID is required for Agent steps.", nameof(agentId));

        if (stepType == WorkflowStepType.HumanApproval && agentId.HasValue && agentId != Guid.Empty)
            agentId = null;

        return new WorkflowStep
        {
            Id = id == Guid.Empty ? Guid.NewGuid() : id,
            WorkflowDefinitionId = workflowDefinitionId,
            Order = order,
            AgentId = agentId,
            ModelOverride = modelOverride,
            ReasoningEffortOverride = reasoningEffortOverride,
            InstructionOverride = instructionOverride,
            PassPreviousOutput = passPreviousOutput,
            StepType = stepType,
            Condition = condition,
            TrueNextStepId = trueNextStepId,
            FalseNextStepId = falseNextStepId,
            MaxRetries = maxRetries,
            ForceFreshContextOnRetry = forceFreshContextOnRetry
        };
    }

    public void Update(
        int order,
        Guid? agentId,
        string? instructionOverride,
        bool passPreviousOutput,
        WorkflowStepType stepType = WorkflowStepType.Agent,
        string? condition = null,
        Guid? trueNextStepId = null,
        Guid? falseNextStepId = null,
        int? maxRetries = null,
        bool forceFreshContextOnRetry = false,
        string? modelOverride = null,
        string? reasoningEffortOverride = null)
    {
        if (stepType == WorkflowStepType.Agent && (agentId == null || agentId == Guid.Empty))
            throw new ArgumentException("Agent ID is required for Agent steps.", nameof(agentId));

        if (stepType == WorkflowStepType.HumanApproval && agentId.HasValue && agentId != Guid.Empty)
            agentId = null;

        Order = order;
        AgentId = agentId;
        ModelOverride = modelOverride;
        ReasoningEffortOverride = reasoningEffortOverride;
        InstructionOverride = instructionOverride;
        PassPreviousOutput = passPreviousOutput;
        StepType = stepType;
        Condition = condition;
        TrueNextStepId = trueNextStepId;
        FalseNextStepId = falseNextStepId;
        MaxRetries = maxRetries;
        ForceFreshContextOnRetry = forceFreshContextOnRetry;
    }
}
