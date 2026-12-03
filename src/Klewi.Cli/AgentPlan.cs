namespace Klewi.Cli;

internal sealed class AgentPlan
{
    public string Message { get; set; } = "I could not create a plan.";
    public List<AgentAction> Actions { get; set; } = [];
}

internal sealed class AgentAction
{
    public string Type { get; set; } = "";
    public string Target { get; set; } = "";
}
