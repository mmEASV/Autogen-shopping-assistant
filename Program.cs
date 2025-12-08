using System.Text;
using System.Text.Json;
using Autogen_research_paper_tool_calling_evaluation;
using Autogen_research_paper_tool_calling_evaluation.Agents;
using AutoGen.Core;
using AutoGen.Mistral;
using AutoGen.Mistral.Extension;

Console.WriteLine("\n========================================");
Console.WriteLine("Web Scraping Agent System");
Console.WriteLine("========================================\n");

var mistralClient = LLMConfiguration.GetMistralNemo();

// Create Web Scraping Agents
var orchestrator = WebScrapingAgents.CreateWebScrapingOrchestratorAgent(mistralClient);
var scraper = WebScrapingAgents.CreateWebScraperAgent(mistralClient);
var analyzer = WebScrapingAgents.CreateDataAnalyzerAgent(mistralClient);
var critique = WebScrapingAgents.CreateWebScrapingCritiqueAgent(mistralClient);

var task = "Extract when is event happening from webpage: https://hack-esbjerg.cod3rs.org/";

// Create Workflow with transitions
var orchestrator2ScraperTransition = Transition.Create(orchestrator, scraper);
var scraper2AnalyzerTransition = Transition.Create(scraper, analyzer);

// Analyzer routes based on data relevance
var analyzer2CritiqueTransition = Transition.Create(analyzer, critique, async (from, to, messages) =>
{
    var lastMessage = messages.Last();
    if (lastMessage.From != analyzer.Name)
        return false;

    var content = lastMessage.GetContent() ?? "";
    // Only proceed to critique if data IS relevant
    return !content.Contains("not_relevant");
});

// Analyzer → Orchestrator if data is NOT relevant
var analyzer2ManagerNotRelevantTransition = Transition.Create(analyzer, orchestrator, async (from, to, messages) =>
{
    var lastMessage = messages.Last();
    if (lastMessage.From != analyzer.Name)
        return false;

    var content = lastMessage.GetContent() ?? "";
    // Return to orchestrator if data is not relevant
    return content.Contains("not_relevant");
});
var critique2ManagerApprovedTransition = Transition.Create(critique, orchestrator, async (from, to, messages) =>
{
    var lastMessage = messages.Last();
    if (lastMessage.From != critique.Name)
        return false;

    var content = lastMessage.GetContent() ?? "";
    // End conversation if critique approves
    return content.Contains("APPROVED", StringComparison.OrdinalIgnoreCase);
});
var critique2FetcherRejectedTransition = Transition.Create(critique, scraper, async (from, to, messages) =>
{
    var lastMessage = messages.Last();
    if (lastMessage.From != critique.Name)
        return false;

    var content = lastMessage.GetContent() ?? "";
    // Go back to fetcher if critique rejects (needs new search)
    return content.Contains("REJECTED", StringComparison.OrdinalIgnoreCase) && !content.Contains("APPROVED", StringComparison.OrdinalIgnoreCase);
});

var workflow = new Graph([
    orchestrator2ScraperTransition,
    scraper2AnalyzerTransition,
    analyzer2CritiqueTransition,
    analyzer2ManagerNotRelevantTransition,
    critique2ManagerApprovedTransition,
    critique2FetcherRejectedTransition
]);

// Create GroupChat
var groupChat = new GroupChat(
    admin: orchestrator,
    workflow: workflow,
    members:
    [
        orchestrator,
        scraper,
        analyzer,
        critique
    ]
);

// Create initial message from manager
var taskMessage = new TextMessage(Role.User, task) { From = orchestrator.Name };

// Capture conversation messages for evaluation
var conversationMessages = new List<IMessage>();
var taskCompleted = false;

Console.WriteLine("\n" + new string('=', 60));
Console.WriteLine("STARTING MULTI-AGENT CONVERSATION");
Console.WriteLine(new string('=', 60) + "\n");

await foreach (var message in groupChat.SendAsync([taskMessage], maxRound: 10))
{
    conversationMessages.Add(message);
    if (message.From == "critique" && (message.GetContent()?.Contains("APPROVED") ?? false))
    {
        Console.WriteLine($"{message.GetContent()}");
        taskCompleted = true;
        break;
    }
}

// ==================== ANSWER TO USER QUESTION ====================
Console.WriteLine("\n" + new string('=', 60));
Console.WriteLine("TASK & ANSWER");
Console.WriteLine(new string('=', 60) + "\n");

// Display the task
Console.WriteLine($"TASK:\n{task}\n");

// Extract the analyzer's message and format it into a simple answer
var analyzerMessage = conversationMessages.LastOrDefault(m => m.From == "analyzer");
if (analyzerMessage != null)
{
    var analysisContent = analyzerMessage.GetContent();
    if (!string.IsNullOrEmpty(analysisContent))
    {
        // Create Answer Formatter agent
        var answerFormatter = WebScrapingAgents.CreateAnswerFormatterAgent(mistralClient);

        // Create a simple GroupChat for answer formatting
        var answerFormatterChat = new GroupChat(
            admin: answerFormatter,
            members: [answerFormatter]
        );

        // Prepare the prompt for the formatter
        var formatterPrompt = $"""
            User's Question: {task}

            Analysis from Web Scraper:
            {analysisContent}

            Please extract a simple, human-readable answer to the user's question.
            """;

        var formatterMessage = new TextMessage(Role.User, formatterPrompt)
        {
            From = "user"
        };

        Console.WriteLine("Formatting answer...\n");

        await foreach (var response in answerFormatterChat.SendAsync([formatterMessage], maxRound: 1))
        {
            if (response.From == "answer_formatter")
            {
                Console.WriteLine($"ANSWER:\n{response.GetContent()}");
                break;
            }
        }
    }
}
else
{
    Console.WriteLine("No analysis result found.");
}

// ==================== EXTERNAL EVALUATION ====================
Console.WriteLine("\n" + new string('=', 60));
Console.WriteLine("EXTERNAL EVALUATION - Assessing Agent Performance");
Console.WriteLine(new string('=', 60) + "\n");

// Build conversation summary for evaluator
var conversationSummary = new StringBuilder();
conversationSummary.AppendLine("=== CONVERSATION HISTORY ===");
conversationSummary.AppendLine($"Task: {task}");
conversationSummary.AppendLine($"Task Status: {(taskCompleted ? "COMPLETED" : "INCOMPLETE")}");
conversationSummary.AppendLine($"Total Rounds: {conversationMessages.Count}");
conversationSummary.AppendLine("\n=== DETAILED CONVERSATION ===\n");

foreach (var msg in conversationMessages)
{
    var content = msg.GetContent();
    if (!string.IsNullOrEmpty(content))
    {
        // Truncate very long messages for readability
        var displayContent = content.Length > 500 ? content.Substring(0, 500) + "..." : content;
        conversationSummary.AppendLine($"[{msg.From}]: {displayContent}");
        conversationSummary.AppendLine();
    }
}

// Create evaluator agent
var evaluator = WebScrapingAgents.CreateEvaluatorAgent(mistralClient);

// Create evaluation initiator agent
var evaluationInitiator = new MistralClientAgent(
    client: mistralClient,
    name: "eval_initiator",
    model: "ministral-8b-2410",
    systemMessage: @"You are responsible for initiating the evaluation process.
You will ask the evaluator to assess the multi-agent system's performance.")
    .RegisterMessageConnector()
    .RegisterPrintMessage();

// Create a simple GroupChat for evaluation
var evaluationGroupChat = new GroupChat(
    admin: evaluationInitiator,
    members: [evaluationInitiator, evaluator]
);

// Send conversation summary to evaluator
var evaluationPrompt = $"""
Please evaluate the performance of this multi-agent web scraper system based on the conversation history below.

Provide a detailed evaluation using the JSON format specified in your system message.

{conversationSummary}
""";

var evaluationMessage = new TextMessage(Role.User, evaluationPrompt)
{
    From = evaluationInitiator.Name
};

Console.WriteLine("Evaluating agent performance...\n");

await foreach (var response in evaluationGroupChat.SendAsync([evaluationMessage], maxRound: 2))
{
    if (response.From == "evaluator")
    {
        Console.WriteLine("\n=== EVALUATION RESULTS ===\n");
        Console.WriteLine(response.GetContent());
        Console.WriteLine("\n" + new string('=', 60));
        break;
    }
}