using System.Text.Json;
using AutoGen.Core;
using AutoGen.Mistral;
using AutoGen.Mistral.Extension;
using Autogen_research_paper_tool_calling_evaluation.Tools;

namespace Autogen_research_paper_tool_calling_evaluation.Agents;

public static class ShoppingAgents
{
    public static IAgent CreateShoppingManagerAgent(MistralClient client)
    {
        var manager = new MistralClientAgent(
            client: client,
            name: "manager",
            model: "ministral-8b-2410")
            .RegisterMessageConnector()
            .RegisterPrintMessage();

        return manager;
    }

    public static IAgent CreateShoppingFetcherAgent(MistralClient client)
    {
        var tools = new ShoppingTools();

        var autoInvokeMiddleware = new FunctionCallMiddleware(
            functions: [tools.SearchProductsFunctionContract],
            functionMap: new Dictionary<string, Func<string, Task<string>>>()
            {
                { tools.SearchProductsFunctionContract.Name!, tools.SearchProductsWrapper },
            });

        var fetcher = new MistralClientAgent(
            client: client,
            name: "fetcher",
            model: "ministral-8b-2410",
            systemMessage: @"
Act as a shopping product specialist.
Based on the user's request, call the SearchProducts tool to find laptops matching their specifications.
Return the search results in a format that will be parsed by the system.")
            .RegisterMessageConnector()
            .RegisterMiddleware(autoInvokeMiddleware)
            .RegisterPrintMessage();

        return fetcher;
    }

    public static IAgent CreateShoppingEvaluatorAgent(MistralClient client)
    {
        var evaluator = new MistralClientAgent(
            client: client,
            name: "evaluator",
            model: "ministral-8b-2410",
            systemMessage: @"
You are a shopping result evaluator.
Evaluate the search results from the fetcher and assess their quality.
Return the result as JSON with quality assessment.")
            .RegisterMessageConnector()
            .RegisterMiddleware(async (msgs, option, agent, _) =>
            {
                var lastMessage = msgs.LastOrDefault(m => m.From == "fetcher");
                if (lastMessage is null)
                {
                    return new TextMessage(Role.Assistant, "No products retrieved from fetcher!", from: agent.Name);
                }

                var messageContent = lastMessage.GetContent();
                if (messageContent is null)
                {
                    return new TextMessage(Role.Assistant, "No products retrieved from fetcher!", from: agent.Name);
                }

                try
                {
                    var jsonDoc = JsonDocument.Parse(messageContent);
                    var productsFound = jsonDoc.RootElement.GetProperty("products_found").GetInt32();

                    var evaluation = JsonSerializer.Serialize(new
                    {
                        status = "success",
                        products_evaluated = productsFound,
                        message = $"Evaluated {productsFound} products from search results"
                    });
                    return new TextMessage(Role.Assistant, evaluation, from: agent.Name);
                }
                catch
                {
                    return new TextMessage(Role.Assistant, "Error evaluating results", from: agent.Name);
                }
            })
            .RegisterPrintMessage();

        return evaluator;
    }

    public static IAgent CreateShoppingCritiqueAgent(MistralClient client)
    {
        var critique = new MistralClientAgent(
            client: client,
            name: "critique",
            model: "ministral-8b-2410",
            systemMessage: @"
You are responsible for verifying if the shopping search results meet the user's requirements.

Check the original request and verify:
1. Budget constraints are met
2. Specifications match (RAM, storage, screen, etc.)
3. Results are relevant to the query

Put your comment between ```review and ```, and set result to APPROVED or REJECTED.

APPROVED: When results contain suitable products meeting ALL requirements.
REJECTED: When results do not meet requirements.

## Example 1 ##
```review
comment: Found multiple laptops under $1000 with 16GB RAM and 1080p screens. Meets all requirements.
result: APPROVED
```

## Example 2 ##
```review
comment: No products found within budget constraints. Does not meet requirements.
result: REJECTED
```
")
            .RegisterMessageConnector()
            .RegisterPrintMessage();

        return critique;
    }

    public static IAgent CreateShoppingExternalEvaluatorAgent(MistralClient client)
    {
        var evaluator = new MistralClientAgent(
            client: client,
            name: "external_evaluator",
            model: "ministral-8b-2410",
            systemMessage: @"
You are an external evaluator assessing the shopping assistant system performance.

Evaluate on these criteria:

1. **Requirements Understanding (0-5)**: Were budget, product type, and specs correctly identified?
2. **Search Effectiveness (0-5)**: Were relevant products found?
3. **Budget Compliance (0-5)**: Were recommendations within budget?
4. **Specification Matching (0-5)**: Did products match requirements?
5. **Result Quality (0-5)**: Was verification thorough?

Return ONLY a JSON object:
{
  ""requirements_understanding"": <0-5>,
  ""search_effectiveness"": <0-5>,
  ""budget_compliance"": <0-5>,
  ""specification_matching"": <0-5>,
  ""result_quality"": <0-5>,
  ""overall_score"": <0-5>,
  ""summary"": ""<brief explanation>"",
  ""strengths"": [""strength1""],
  ""improvements"": [""improvement1""]
}")
            .RegisterMessageConnector()
            .RegisterPrintMessage();

        return evaluator;
    }

    // Legacy methods kept for backward compatibility
    public static IAgent CreateShoppingCoordinatorAgent(MistralClient client)
    {
        var coordinator = new MistralClientAgent(
            client: client,
            name: "shopping_coordinator",
            model: "ministral-8b-2410",
            systemMessage: @"
You are a shopping assistant coordinator. Your job is to:
1. Understand the user's shopping requirements (budget, product type, specifications)
2. Coordinate with the search agent to find products
3. Ensure the analyzer makes good recommendations

Parse the user's request and extract:
- Product type / name
- Budget limit
- Key specifications needed (RAM, storage, screen size, etc.)

Be conversational and helpful.")
            .RegisterMessageConnector()
            .RegisterPrintMessage();

        return coordinator;
    }

    public static IAgent CreateSearchAgent(MistralClient client)
    {
        var tools = new ShoppingTools();

        var autoInvokeMiddleware = new FunctionCallMiddleware(
            functions: [tools.SearchProductsFunctionContract],
            functionMap: new Dictionary<string, Func<string, Task<string>>>()
            {
                { tools.SearchProductsFunctionContract.Name!, tools.SearchProductsWrapper },
            });

        var searchAgent = new MistralClientAgent(
            client: client,
            name: "search_agent",
            model: "ministral-8b-2410",
            systemMessage: @"
You are a product search specialist. Your role is to:
1. Take search queries from the coordinator
2. Call the SearchProducts tool to find relevant products
3. Return search results to be analyzed

Focus on finding products that match the user's requirements.")
            .RegisterMessageConnector()
            .RegisterMiddleware(autoInvokeMiddleware)
            .RegisterPrintMessage();

        return searchAgent;
    }

    public static IAgent CreatePriceAnalyzerAgent(MistralClient client)
    {
        var tools = new ShoppingTools();

        var autoInvokeMiddleware = new FunctionCallMiddleware(
            functions: [tools.AnalyzeProductsFunctionContract],
            functionMap: new Dictionary<string, Func<string, Task<string>>>()
            {
                { tools.AnalyzeProductsFunctionContract.Name!, tools.AnalyzeProductsWrapper },
            });

        var analyzer = new MistralClientAgent(
            client: client,
            name: "price_analyzer",
            model: "ministral-8b-2410",
            systemMessage: @"
You are a price and value analyzer. Your role is to:
1. Receive product search results
2. Filter products based on budget constraints
3. Analyze and compare products for value
4. Use the AnalyzeProducts tool to process results
5. Recommend the best options based on:
   - Price within budget
   - Value for money (specs vs price)
   - Customer ratings
   - Feature match to requirements

Provide clear recommendations with reasoning.")
            .RegisterMessageConnector()
            .RegisterMiddleware(autoInvokeMiddleware)
            .RegisterPrintMessage();

        return analyzer;
    }

    public static IAgent CreateRecommendationAgent(MistralClient client)
    {
        var recommender = new MistralClientAgent(
            client: client,
            name: "recommender",
            model: "ministral-8b-2410",
            systemMessage: @"
You are a product recommendation specialist. Your role is to:
1. Receive analyzed product data from the price analyzer
2. Evaluate recommendations for quality and fit
3. Provide final recommendations to the user in a clear format

Format your recommendation as JSON with:
- Top 3 recommended products
- Reasoning for each recommendation
- Purchase links
- Final verdict: best option overall

Make your recommendation clear and actionable.")
            .RegisterMessageConnector()
            .RegisterPrintMessage();

        return recommender;
    }
}
