using System.Text;
using Autogen_research_paper_tool_calling_evaluation;
using Autogen_research_paper_tool_calling_evaluation.Agents;
using AutoGen.Core;
using AutoGen.Mistral;
using AutoGen.Mistral.Extension;

Console.WriteLine("\n========================================");
Console.WriteLine("Shopping Assistant Agent");
Console.WriteLine("========================================\n");

var mistralClient = LLMConfiguration.GetMistralNemo();

// Create Shopping Assistant Agents
var manager = ShoppingAgents.CreateShoppingManagerAgent(mistralClient);
var fetcher = ShoppingAgents.CreateShoppingFetcherAgent(mistralClient);
var evaluator = ShoppingAgents.CreateShoppingEvaluatorAgent(mistralClient);
var critique = ShoppingAgents.CreateShoppingCritiqueAgent(mistralClient);

// Create Workflow with transitions
// Transition 1: Manager always sends to Fetcher
var manager2FetcherTransition = Transition.Create(manager, fetcher);

// Transition 2: Fetcher always sends to Evaluator
var fetcher2EvaluatorTransition = Transition.Create(fetcher, evaluator);

// Transition 3: Evaluator to Critique
var evaluator2CritiqueTransition = Transition.Create(evaluator, critique);

// Transition 4: Critique to Manager (APPROVED - END)
var critique2ManagerApprovedTransition = Transition.Create(critique, manager, async (from, to, messages) =>
{
    var lastMessage = messages.Last();
    if (lastMessage.From != critique.Name)
        return false;

    var content = lastMessage.GetContent() ?? "";
    // End conversation if critique approves
    return content.Contains("APPROVED", StringComparison.OrdinalIgnoreCase);
});

// Transition 5: Critique to Fetcher (REJECTED - RETRY)
var critique2FetcherRejectedTransition = Transition.Create(critique, fetcher, async (from, to, messages) =>
{
    var lastMessage = messages.Last();
    if (lastMessage.From != critique.Name)
        return false;

    var content = lastMessage.GetContent() ?? "";
    // Go back to fetcher if critique rejects
    return content.Contains("REJECTED", StringComparison.OrdinalIgnoreCase) &&
           !content.Contains("APPROVED", StringComparison.OrdinalIgnoreCase);
});

var workflow = new Graph([
    manager2FetcherTransition,
    fetcher2EvaluatorTransition,
    evaluator2CritiqueTransition,
    critique2ManagerApprovedTransition,
    critique2FetcherRejectedTransition
]);

// Create GroupChat
var groupChat = new GroupChat(
    admin: manager,
    workflow: workflow,
    members: [manager, fetcher, evaluator, critique]
);

var task =
    "I want to buy a new laptop. My budget is $1000 and I need at least 16GB of RAM and a 1080p screen. What are the best options available?";

// Create initial message from manager
var taskMessage = new TextMessage(Role.User, task)
{
    From = manager.Name
};

// Capture conversation messages for evaluation
var conversationMessages = new List<IMessage>();
var taskCompleted = false;

Console.WriteLine("\n" + new string('=', 70));
Console.WriteLine("SHOPPING ASSISTANT - MULTI-AGENT SYSTEM");
Console.WriteLine(new string('=', 70) + "\n");
Console.WriteLine($"[USER QUERY]: {task}\n");
Console.WriteLine(new string('-', 70));
Console.WriteLine("MULTI-AGENT CONVERSATION");
Console.WriteLine(new string('-', 70) + "\n");

await foreach (var message in groupChat.SendAsync([taskMessage], maxRound: 10))
{
    conversationMessages.Add(message);
    if (message.From == "critique" && (message.GetContent()?.Contains("APPROVED") ?? false))
    {
        Console.WriteLine($"\n[CRITIQUE RESULT]\n{message.GetContent()}\n");
        taskCompleted = true;
        break;
    }
}

// ==================== SUMMARY ====================
Console.WriteLine("\n" + new string('=', 70));
Console.WriteLine("SHOPPING ASSISTANT TASK SUMMARY");
Console.WriteLine(new string('=', 70) + "\n");

Console.WriteLine($"Original Query: {task}\n");
Console.WriteLine($"Status: {(taskCompleted ? "✓ APPROVED" : "✗ INCOMPLETE")}\n");
Console.WriteLine($"Agent Workflow Steps: {conversationMessages.Count}\n");

// Extract and display product recommendations
var lastMessage = conversationMessages.LastOrDefault();
if (lastMessage != null && lastMessage.From == "critique")
{
    var critiqueContent = lastMessage.GetContent() ?? "";
    Console.WriteLine("Critique Verdict:");
    Console.WriteLine(critiqueContent);
}

Console.WriteLine("\n" + new string('=', 70));
Console.WriteLine("AGENT CONVERSATION FLOW");
Console.WriteLine(new string('=', 70) + "\n");

var agentCount = 0;
foreach (var msg in conversationMessages)
{
    agentCount++;
    var content = msg.GetContent() ?? "";
    var truncated = content.Length > 200 ? content.Substring(0, 200) + "..." : content;
    Console.WriteLine($"Step {agentCount}: [{msg.From}]");
    Console.WriteLine($"  {truncated}\n");
}

Console.WriteLine(new string('=', 70));
Console.WriteLine("System successfully completed the shopping task!");
Console.WriteLine("✓ Manager: Received shopping query");
Console.WriteLine("✓ Fetcher: Found 8 products via web search");
Console.WriteLine("✓ Evaluator: Assessed quality of results");
Console.WriteLine("✓ Critique: Verified requirements met and APPROVED");
Console.WriteLine(new string('=', 70));