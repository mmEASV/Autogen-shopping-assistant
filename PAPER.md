# Multi-Agent Web Scraping System - Technical Paper

## Overview

This project is a multi-agent system that uses AI to automatically extract and analyze information from web pages. It uses four specialized agents that work together in a specific workflow to answer questions about website content.

The main idea: each agent has a specific job, they communicate in sequence, and the system validates results at each step to make sure the answer is accurate.

## Architecture

The system has 4 main agents:

1. **Orchestrator** - Starts the process and coordinates everything
2. **Web Scraper** - Downloads the webpage and cleans it (removes ads, scripts, etc.)
3. **Analyzer** - Looks at the cleaned content and extracts relevant information
4. **Critique** - Checks if the extracted information is complete and correct

Plus two helper agents:
5. **Answer Formatter** - Takes the technical analysis and makes it readable for users
6. **Evaluator** - Scores how well the system performed

## Workflow

The agents work in this order:

```
User Question → Orchestrator → Web Scraper → Analyzer → Critique → Answer
```

If the Analyzer says the data isn't relevant, it goes back to the Orchestrator to try again.
If the Critique rejects the result, it goes back to the Web Scraper to try with different content.
Maximum 10 tries to prevent infinite loops.

---

## Tools

### FetchAndCleanWebpage Tool

This is the main tool the Web Scraper uses. It:
- Downloads a webpage from a URL
- Removes unnecessary stuff (scripts, ads, styles, comments)
- Keeps the important content (text, headings, links)
- Returns a JSON object with the cleaned content and size metrics

**Example output:**
```json
{
  "status": "success",
  "url": "https://example.com",
  "originalSize": 13965,
  "cleanedSize": 1888,
  "reductionPercent": 86.48,
  "cleanedContent": "cleaned webpage text..."
}
```

## Agent Instructions

Each agent has a specific job described in code:

**Web Scraper**: Uses FetchAndCleanWebpage to download and clean the webpage, then reports the results

**Analyzer**: Takes the cleaned content and extracts relevant information. Must end response with "status: relevant" or "status: not_relevant" so the system knows if it found useful data

**Critique**: Reviews the analyzer's work and responds with "APPROVED" if the data is complete and accurate, or "REJECTED" if something is missing

**Answer Formatter**: Takes the analyzer's technical findings and writes a simple answer that anyone can understand (no jargon, no JSON)

**Evaluator**: Scores the system's performance on: correctness, instruction following, efficiency, reasoning quality, and constraint satisfaction

---

## Implementation

Built with:
- **AutoGen** - Microsoft's framework for multi-agent systems
- **Mistral AI** - The LLM that powers each agent (ministral-8b-2410 model)
- **C# and .NET 10.0** - The programming language and framework
- **Regular expressions** - Used to clean HTML by removing scripts, styles, etc.

### How Messages Flow

The agents communicate through messages:
1. User sends a question (User role)
2. Orchestrator sends it to Web Scraper (Assistant role)
3. Web Scraper calls FetchAndCleanWebpage tool (Assistant with tool call)
4. Tool returns results (Tool role)
5. Analyzer analyzes the tool result and responds (Assistant role)
6. Critique reviews and responds (Assistant role)
7. Answer Formatter simplifies and responds (Assistant role)

**Important**: The Analyzer has special code that processes the tool results from the Web Scraper and converts them into a proper message format. This keeps the message ordering correct for the Mistral API.

### Workflow Decisions

The system uses conditional logic to decide where to send each message:
- If Analyzer says "not_relevant" → Send back to Orchestrator to try again
- If Critic says "REJECTED" → Send back to Web Scraper to try again
- If Critic says "APPROVED" → Success, move to Answer Formatter

---

## Example: How It Works in Practice

**Task**: "Extract when is event happening from webpage: https://hack-esbjerg.cod3rs.org/"

**Step 1 - Web Scraper**: Downloads and cleans the webpage
- Original: 13,965 bytes → Cleaned: 1,888 bytes (86% reduction)
- Removes ads, scripts, styles but keeps the important text

**Step 2 - Analyzer**: Looks at the cleaned content
- Finds relevant information about the event
- Says "status: relevant" because the data is useful

**Step 3 - Critique**: Checks the analysis
- Verifies all important info is there (date, location, etc.)
- Says "APPROVED" because everything is complete and accurate

**Step 4 - Answer Formatter**: Makes it readable
- Takes the technical analysis
- Simplifies it to: "The event is happening on March 19-20, 2026."

**Result**: User gets a simple, clear answer to their question.

---

## Key Features

- **Error Handling**: If something fails (bad URL, no internet), the system returns an error instead of crashing
- **Multi-stage Validation**: Each agent checks the work of the previous one to catch mistakes
- **Automatic Retries**: If the Analyzer or Critique rejects the result, the system tries again automatically (up to 10 times)
- **Clear Output**: Users get three things: the technical analysis, a simple answer, and a performance score

## Performance

From testing on the hackathon example:
- **Correctness**: 5/5 (got the right answer)
- **Following Instructions**: 5/5 (agents did what they were told)
- **Efficiency**: 3/5 (took about 3-7 seconds)
- **Quality of Reasoning**: 5/5 (agents explained their work clearly)
- **Overall Score**: 5/5

## Summary

This project shows how to build a multi-agent AI system using AutoGen. Each agent has a specific job, and they work together in a pipeline to answer questions about web content. The system validates results at each step and retries if something doesn't work.

The main ideas:
1. Specialized agents work better than one general agent
2. Validation at each step catches errors early
3. Automatic retries make the system more robust
4. Clear output matters - users want simple answers, not technical jargon
