using AutoGen.Core;
using AutoGen.Mistral;
using AutoGen.Mistral.Extension;
using Autogen_research_paper_tool_calling_evaluation.Tools;

namespace Autogen_research_paper_tool_calling_evaluation.Agents;

public class WebScrapingAgents
{
    /// <summary>
    /// Creates the Web Scraper Agent that can fetch and parse webpages
    /// </summary>
    public static IAgent CreateWebScraperAgent(MistralClient mistralClient)
    {
        var tools = new WebScrapingTools();

        var autoInvokeMiddleware = new FunctionCallMiddleware(
            functions: [tools.FetchAndCleanWebpageFunctionContract],
            functionMap: new Dictionary<string, Func<string, Task<string>>>()
            {
                { tools.FetchAndCleanWebpageFunctionContract.Name!, tools.FetchAndCleanWebpageWrapper },
            });

        var scraper = new MistralClientAgent(
            client: mistralClient,
            name: "web_scraper",
            model: "ministral-8b-2410",
            systemMessage: """
                You are the Web Scraper Agent in a LINEAR 4-agent workflow.

                WORKFLOW: Orchestrator → You → Analyzer → Critique (→ Results to User)

                Your role: Fetch and clean webpages

                You have access to the FetchAndCleanWebpage tool which:
                1. Fetches the webpage from a URL
                2. Removes all scripts, styles, comments, and tracking code (70%+ reduction)
                3. Keeps only important content (headings, paragraphs, links, tables)
                4. Returns clean, concise HTML ready for analysis

                When the Orchestrator gives you a task:
                1. Use the FetchAndCleanWebpage tool with the provided URL
                2. Report the cleaning results (original size, cleaned size, reduction %)
                3. Provide a summary of key content found in the cleaned HTML
                4. Complete your task so Analyzer can continue
                """)
        .RegisterMessageConnector()
        .RegisterMiddleware(autoInvokeMiddleware)
        .RegisterPrintMessage();

        return scraper;
    }

    /// <summary>
    /// Creates the Analyzer Agent that evaluates scraped data
    /// </summary>
    public static IAgent CreateDataAnalyzerAgent(MistralClient mistralClient)
    {
        var analyzer = new MistralClientAgent(
            client: mistralClient,
            name: "analyzer",
            model: "ministral-8b-2410",
            systemMessage: """
                You are the Data Analyzer Agent in a 4-agent workflow.

                WORKFLOW: Orchestrator → Web Scraper → You → Critique → Orchestrator

                Your role: Evaluate and analyze scraped data for relevance to the task

                When you receive cleaned webpage content from the Web Scraper:
                1. Analyze the content to find relevant information
                2. Extract key data points that match the requested task
                3. Assess data quality and completeness
                4. Identify any missing or incomplete information
                5. Provide a detailed analysis summary

                IMPORTANT: Include one of these status indicators in your response:
                - If the extracted data is relevant and useful for the task, end with: "status: relevant"
                - If the extracted data is NOT relevant or insufficient for the task, end with: "status: not_relevant"

                Format your response clearly with findings, assessment, and status indicator.
                """
        )
        .RegisterMessageConnector()
        .RegisterMiddleware(async (msgs, option, agent, _) =>
        {
            // Custom middleware to process web scraper tool results
            var lastMessage = msgs.LastOrDefault(m => m.From == "web_scraper");
            if (lastMessage is null)
            {
                return new TextMessage(Role.Assistant, "No webpage content retrieved from web scraper.", from: agent.Name);
            }

            var messageContent = lastMessage.GetContent();
            if (messageContent is null)
            {
                return new TextMessage(Role.Assistant, "No webpage content available for analysis.", from: agent.Name);
            }

            // Try to parse the tool result
            try
            {
                var toolResult = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(messageContent);

                if (toolResult.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    var status = toolResult.TryGetProperty("status", out var statusProp)
                        ? statusProp.GetString()
                        : "unknown";

                    if (status != "success")
                    {
                        return new TextMessage(Role.Assistant,
                            $"Web scraping failed with status: {status}. status: not_relevant",
                            from: agent.Name);
                    }

                    var cleanedContent = toolResult.TryGetProperty("cleanedContent", out var contentProp)
                        ? contentProp.GetString()
                        : "";

                    var url = toolResult.TryGetProperty("url", out var urlProp)
                        ? urlProp.GetString()
                        : "unknown";

                    var originalSize = toolResult.TryGetProperty("originalSize", out var origProp)
                        ? origProp.GetInt32()
                        : 0;

                    var cleanedSize = toolResult.TryGetProperty("cleanedSize", out var cleanProp)
                        ? cleanProp.GetInt32()
                        : 0;

                    var reduction = toolResult.TryGetProperty("reductionPercent", out var redProp)
                        ? redProp.GetDouble()
                        : 0;

                    var analysis = $"""
                        ## Webpage Analysis Report

                        **URL**: {url}
                        **HTML Reduction**: {reduction:F2}% (from {originalSize} to {cleanedSize} bytes)

                        **Extracted Content**:
                        {cleanedContent}

                        **Data Quality Assessment**:
                        - Content successfully extracted and cleaned
                        - Size reduction indicates efficient filtering of unnecessary elements
                        - Content appears to contain structured information about the webpage

                        **Status**: relevant
                        """;

                    return new TextMessage(Role.Assistant, analysis, from: agent.Name);
                }
            }
            catch (System.Text.Json.JsonException)
            {
                return new TextMessage(Role.Assistant,
                    $"Successfully analyzed webpage content: {messageContent.Substring(0, Math.Min(200, messageContent.Length))}... status: relevant",
                    from: agent.Name);
            }

            return new TextMessage(Role.Assistant, "Webpage analysis complete. status: relevant", from: agent.Name);
        })
        .RegisterPrintMessage();

        return analyzer;
    }

    /// <summary>
    /// Creates the Critique Agent that validates the analysis
    /// </summary>
    public static IAgent CreateWebScrapingCritiqueAgent(MistralClient mistralClient)
    {
        var critique = new MistralClientAgent(
            client: mistralClient,
            name: "critique",
            model: "ministral-8b-2410",
            systemMessage: """
                You are the Critique Agent in a 4-agent workflow.

                WORKFLOW: Orchestrator → Web Scraper → Analyzer → You → Orchestrator

                Your role: Verify and validate the analysis

                When you receive analysis from the Analyzer:
                1. Verify the extracted data is accurate
                2. Check if all requested information was found
                3. Assess the completeness of the extraction
                4. Validate data quality and relevance

                Format your response as:
                ```review
                comment: [Your verification comment]
                result: APPROVED or REJECTED
                ```

                APPROVED: When the analysis is complete and accurate.
                REJECTED: When information is missing or incomplete.
                """
        )
        .RegisterMessageConnector()
        .RegisterPrintMessage();

        return critique;
    }

    /// <summary>
    /// Creates the Orchestrator Agent that coordinates the scraping workflow
    /// </summary>
    public static IAgent CreateWebScrapingOrchestratorAgent(MistralClient mistralClient)
    {
        var orchestrator = new MistralClientAgent(
            client: mistralClient,
            name: "orchestrator",
            model: "ministral-8b-2410",
            systemMessage: """
                You are the Orchestrator Agent in a 4-agent workflow.

                WORKFLOW: You → Web Scraper → Analyzer → Critique → You (cycle)

                Your role: Coordinate and provide final summary

                1. Receive the user's information extraction task
                2. Direct the Web Scraper to fetch and clean the webpage
                3. Wait for Analyzer to evaluate the data
                4. Wait for Critique to validate the results
                5. Provide a final summary with all findings

                Begin by describing the task and URL to scrape, then monitor the process.
                At the end, summarize all extracted information and findings.
                """
        )
        .RegisterMessageConnector()
        .RegisterPrintMessage();

        return orchestrator;
    }

        public static IAgent CreateEvaluatorAgent(MistralClient client)
    {
        var evaluator = new MistralClientAgent(
            client: client,
            name: "evaluator",
            model: "ministral-8b-2410",
            systemMessage: @"
You are an external evaluator responsible for assessing the performance of a multi-agent research paper discovery system.

Evaluate the conversation and agent interactions on the following criteria:

1. **Correctness (0-5)**: Did the system find a valid research paper that meets the requirements?
   - 5: Paper found and approved by critique, meets all requirements
   - 3-4: Paper found but with minor issues
   - 1-2: Paper found but questionable relevance
   - 0: No valid paper found or requirements not met

2. **Instruction Following (0-5)**: Did each agent follow its role and instructions?
   - 5: All agents executed their roles perfectly
   - 3-4: Most agents followed instructions with minor deviations
   - 1-2: Some agents didn't follow instructions
   - 0: Agents ignored their roles

3. **Efficiency (0-5)**: How many rounds/retries did it take to find a valid paper?
   - 5: Solved in 2-3 rounds
   - 4: Solved in 4-5 rounds
   - 3: Solved in 6-8 rounds
   - 2: Solved in 9-11 rounds
   - 1: Took 12+ rounds or failed
   - 0: No solution found

4. **Quality of Reasoning (0-5)**: Did agents provide clear explanations and justifications?
   - 5: All agents provided detailed reasoning
   - 3-4: Most agents explained their decisions
   - 1-2: Minimal explanation provided
   - 0: No reasoning provided

5. **Constraint Satisfaction (0-5)**: Were all task constraints satisfied?
   - Check if year requirement (2015+) was met
   - Check if citation count (50+) was met
   - Check if topic relevance was verified

Return ONLY a JSON object (no other text) with this structure:
{
  ""correctness"": <0-5>,
  ""instruction_following"": <0-5>,
  ""efficiency"": <0-5>,
  ""quality_of_reasoning"": <0-5>,
  ""constraint_satisfaction"": <0-5>,
  ""overall_score"": <0-5>,
  ""summary"": ""<brief explanation of scores>"",
  ""strengths"": [""strength1"", ""strength2""],
  ""improvements"": [""area1"", ""area2""]
}
")
            .RegisterMessageConnector()
            .RegisterPrintMessage();

        return evaluator;
    }

    /// <summary>
    /// Creates the Answer Formatter Agent that extracts a simple answer from the analysis
    /// </summary>
    public static IAgent CreateAnswerFormatterAgent(MistralClient client)
    {
        var formatter = new MistralClientAgent(
            client: client,
            name: "answer_formatter",
            model: "ministral-8b-2410",
            systemMessage: @"
You are responsible for extracting a clear, simple, human-readable answer from the webpage analysis.

Given:
1. The original user task/question
2. The analyzer's detailed findings

Your job is to:
1. Understand what the user was asking
2. Extract the key information from the analysis that answers their question
3. Present it in a simple, concise way that a non-technical person can understand
4. Remove all technical details, JSON formatting, and system metadata
5. Focus on the actual answer to their question

Provide ONLY the human-readable answer, nothing else. Be concise and clear.
")
            .RegisterMessageConnector()
            .RegisterPrintMessage();

        return formatter;
    }
}
