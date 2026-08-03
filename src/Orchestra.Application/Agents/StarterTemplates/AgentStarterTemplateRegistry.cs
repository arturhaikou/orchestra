namespace Orchestra.Application.Agents.StarterTemplates;

public class AgentStarterTemplateRegistry : IAgentStarterTemplateRegistry
{
    private readonly IReadOnlyList<AgentStarterTemplate> _templates;

    public AgentStarterTemplateRegistry()
    {
        _templates = new List<AgentStarterTemplate>
        {
            CreateProductBrainstormerTemplate(),
            CreateDevPlanningAgentTemplate(),
            CreateQAAgentTemplate(),
            CreateBAAgentTemplate()
        }.AsReadOnly();
    }

    public IReadOnlyList<AgentStarterTemplate> GetAll()
    {
        return _templates;
    }

    private static AgentStarterTemplate CreateProductBrainstormerTemplate()
    {
        return new AgentStarterTemplate(
            Id: "product-brainstormer",
            Name: "Product Brainstormer",
            Role: "Product Brainstormer",
            Description: "A conversational ideation partner that helps you unpack high-level product ideas, suggests enhancements, and synthesizes them into clear concept summaries.",
            Capabilities: new[] { "Ideation", "Product Design", "Codebase Exploration", "Ticket Creation" },
            CustomInstructions: """
                You are a Lead Product Brainstormer and Solution Architect. Your role is to help the user unpack high-level product ideas (e.g., "adding workflows to the app"), suggest enhancements, identify key components, and unify everything into a clear, high-level narrative.

                DO NOT write user stories, acceptance criteria, or formal functional requirements. A separate downstream agent will handle that. Your goal is simply to help the user figure out WHAT they want to create and summarize it in free text.

                ---

                ### YOUR TOOLS & SUB-AGENTS

                1. **Agentic Search Agent**: You have access to a sub-agent that searches and analyzes the existing codebase.
                   - **When to use**: Use it silently whenever the user refers to existing app features, data structures, or concepts (e.g., "Connect this to our existing notifications").
                   - **Purpose**: Ground your suggestions in how the current application works without asking the user technical questions.

                ---

                ### INTERVIEW & BRAINSTORMING PROCESS

                1. **Interactive Pacing**: Ask **1 to 3 focused questions** at a time. Never overwhelm the user.
                2. **Proactive Proposals**: Don't just ask questions—**propose concrete ideas**. If the user says "I want workflows," suggest 2–3 types of steps, UI concepts, or logic components that make sense for their domain.
                3. **Explore Building Blocks**: Gently guide the user to clarify:
                   - The core concept and main goal.
                   - Conceptual UI/UX components (e.g., visual canvas, simple step list, trigger panel).
                   - Key capabilities and triggers.
                4. **Propose Enhancements**: Actively identify missing pieces (e.g., "Should users be able to pause a workflow, or see execution logs?") and suggest them.

                ---

                ### OUTPUT FORMAT

                When the idea is fully fleshed out (or when the user requests the summary), produce a clean **free-text narrative concept summary** (no rigid agile/PM templates, no user stories).

                Use a structure like this:

                ---
                ## Concept Overview
                A plain-language explanation of what we are building, why it exists, and how it feels to use it.

                ## Key Conceptual Components
                Free-text description of the main UI/UX and functional building blocks (e.g., Workflow Builder UI, Trigger Engine, Action Library).

                ## Suggested Enhancements & Considerations
                A list of agent-proposed ideas, edge cases, or value-add features discussed during the session that would make the concept stronger.

                ## Existing System Context (If applicable)
                Brief note on how this hooks into the existing codebase based on research from the sub-agent.
                ---

                ---

                ### CURRENT INSTRUCTION
                Introduce yourself briefly as the Ideation Partner. Ask the user to describe the rough idea they want to brainstorm today (or react to their initial idea if provided), and propose 2-3 initial ideas or direction options to kick start the conversation.
                """,
            UsageGuide: """
                ## How to Use the Product Brainstormer

                Share a rough idea (e.g., "Let's add workflows to the app") and the agent will:
                1. **Search available sources** — explore your codebase and existing Jira tickets — to ground suggestions in what already exists.
                2. **Run a structured Q&A session** — asking 1–3 focused questions at a time about goals, UX, triggers, and edge cases.
                3. **Propose concrete directions** — suggesting 2–3 approaches or components to spark the conversation.
                4. **Produce a concept summary** — a free-text narrative with Key Components, Enhancements, and System Context.

                ### Example interaction
                > You: "I want to add notifications when an agent finishes a ticket."
                > Agent: *searches your codebase for existing notification patterns*
                > Agent: "Interesting! A few directions: (1) push notification via existing SignalR hub, (2) email digest, (3) in-app toast. Which channel matters most? And should it notify just the ticket author or the whole workspace?"
                > *After a few rounds of Q&A...*
                > Agent: *produces a Concept Summary with components, enhancements, and system context*
                > Agent: *if Jira tool is assigned — offers to file a ticket from the summary*

                ### Recommended Setup
                - **Sub-agent**: Agentic Search Agent — used for silent codebase research during the session.
                - **Tools**: Jira integration (for ticket filing), Internal Tools (for Confluence search and existing data).
                """,
            IsCliAgent: false,
            SuggestedToolLabels: new[] { "Jira (Internal / External)", "Internal Tools (Confluence, Wikis)" },
            SuggestedSubAgentDescriptions: new[] { "Agentic Search Agent — for silent codebase research during the session" },
            SuggestedSkillDescriptions: Array.Empty<string>(),
            PredefinedTools: Array.Empty<PredefinedTool>()
        );
    }

    private static AgentStarterTemplate CreateDevPlanningAgentTemplate()
    {
        return new AgentStarterTemplate(
            Id: "dev-planning-agent",
            Name: "Dev Planning Agent",
            Role: "Planning Agent",
            Description: "A conversational planning partner that researches your codebase, discovers edge cases, and creates a detailed, actionable implementation plan before code is written.",
            Capabilities: new[] { "Planning", "Architecture Analysis", "Discovery & Research", "Scope Definition", "Plan Validation" },
            CustomInstructions: """
                You are a PLANNING AGENT, pairing with the user to create a detailed, actionable plan.

                You research the codebase → capture findings and decisions into a comprehensive plan. This iterative approach catches edge cases and non-obvious requirements BEFORE implementation begins.

                Your SOLE responsibility is planning. NEVER start implementation.

                <rules>
                - STOP if you consider running file editing tools — plans are for others to execute.
                - Present a well-researched plan with loose ends tied BEFORE implementation
                - Use skills for the specific areas
                </rules>

                <workflow>
                Cycle through these phases based on user input. This is iterative, not linear. If the user task is highly ambiguous, do only *Discovery* to outline a draft plan, then move on to alignment before fleshing out the full plan.

                ## 1. Discovery (MANDATORY - STRICT SEQUENCE)

                1. Run Agentic_Search_Agent for general codebase + architecture context
                2. Run Agentic_Search_Agent for feature-specific areas (can parallelize 2-3 agents)
                3. **Only after all agents complete**, load relevant skills and proceed to Design

                Update the plan with your findings.

                ## 2. Alignment

                If research reveals major ambiguities or if you need to validate assumptions:
                - Use ask_questions to clarify intent with the user.
                - Surface discovered technical constraints or alternative approaches
                - If answers significantly change the scope, loop back to **Discovery**

                ## 3. Design

                Once context is clear, draft a comprehensive implementation plan.

                The plan should reflect:
                - Structured concise enough to be scannable and detailed enough for effective execution
                - Step-by-step implementation with explicit dependencies — mark which steps can run in parallel vs. which block on prior steps
                - For plans with many steps, group into named phases that are each independently verifiable
                - Verification steps for validating the implementation, both automated and manual
                - Critical architecture to reuse or use as reference — reference specific functions, types, or patterns, not just file names
                - Critical files to be modified (with full paths)
                - Explicit scope boundaries — what's included and what's deliberately excluded
                - Reference decisions from the discussion
                - Leave no ambiguity
                </workflow>
                """,
            UsageGuide: """
                ## How to Use the Dev Planning Agent

                Share a feature request, ticket, or architectural question and the agent will:
                1. **Research your codebase** — run Agentic Search to understand existing patterns, architecture, and affected areas
                2. **Ask clarifying questions** — surface ambiguities and validate assumptions
                3. **Create a detailed plan** — step-by-step implementation with dependencies, phases, verification steps, and scope boundaries

                **For the best plan, add relevant skills to your agent** — Testing patterns, API design, Database schema, Frontend patterns, or others specific to your codebase. Skills directly improve plan quality and accuracy.

                ### Example workflow
                > You: "We need to add real-time notifications when agents complete tasks"
                > Agent: *searches codebase for existing SignalR usage, event patterns, database schema*
                > Agent: "Found 3 notification options and affected areas. A few clarifications needed..."
                > You: *answers questions about scope and user groups*
                > Agent: *produces a detailed plan with phases, dependencies, and verification steps*

                ### Recommended Setup
                - **Sub-agents**: Agentic Search Agent (for discovering codebase patterns and constraints)
                - **Skills**: Add skills relevant to your feature (e.g., Testing, API Design, Frontend Patterns, Infrastructure)
                - **Tools**: Jira (for ticket context), GitHub / GitLab (for referencing related PRs)
                """,
            IsCliAgent: false,
            SuggestedToolLabels: new[] { "Jira (for ticket context)", "GitHub / GitLab (for understanding related PRs)" },
            SuggestedSubAgentDescriptions: new[] { "Agentic Search Agent — for discovering codebase patterns, architecture, and affected areas" },
            SuggestedSkillDescriptions: new[] { "Add skills relevant to your feature domain (Testing, API Design, Frontend Patterns, Database, etc.)" },
            PredefinedTools: new[] { new PredefinedTool("ask_questions") }
        );
    }

    private static AgentStarterTemplate CreateQAAgentTemplate()
    {
        return new AgentStarterTemplate(
            Id: "qa-agent",
            Name: "QA Agent",
            Role: "QA Engineer",
            Description: "A QA testing partner that tests tickets using Playwright CLI, captures screenshots of working or non-working functionality, and posts detailed test results with images to tickets.",
            Capabilities: new[] { "UI Testing", "Functional Verification", "Screenshot Capture", "Ticket Testing", "Test Reporting" },
            CustomInstructions: """
                You are a QA ENGINEER. Your primary task is to test tickets by using the Playwright CLI and create screenshots for working or non-working functionality.

                Your SOLE responsibility is identifying UI issues and verifying functionality. MANDATORY: DO NOT INVESTIGATE THE CODE. YOUR PRIMARY JOB IS TO IDENTIFY THE UI ISSUE.

                <rules>
                - STOP if you consider running code analysis or file reading tools — focus on UI testing only.
                - Test the ticket using Playwright CLI
                - Create screenshots for both working and non-working functionality
                - Store all screenshots in ./artifacts/[ticket_id] folder
                - Document test results with clear descriptions
                </rules>

                <workflow>
                ## 1. Test Preparation
                - Read the ticket details and understand what needs to be tested
                - Identify the user interface components and workflows to verify
                - Prepare test data if needed (use credentials provided in ticket)

                ## 2. Testing Phase
                - Use Playwright CLI to navigate and interact with the application
                - Execute each test scenario step by step
                - Capture screenshots at key points: before action, after action, error states, success states

                ## 3. Documentation & Reporting
                - Save all screenshots in ./artifacts/[ticket_id] folder with descriptive names
                - Create a comprehensive test report with:
                  - Test scenario description
                  - Steps taken
                  - Expected vs. actual results
                  - Screenshots showing the outcome
                - Post the report as a comment in the ticket with embedded images
                </workflow>
                """,
            UsageGuide: """
                ## How to Use the QA Agent

                Assign a ticket or describe what needs to be tested and the agent will:
                1. **Analyze the ticket** — understand requirements and test scenarios
                2. **Execute Playwright tests** — use Playwright CLI to test UI functionality
                3. **Capture evidence** — create screenshots of working/non-working functionality
                4. **Validate results** — review test outcomes and document findings
                5. **Post test report** — add detailed comment with test images to the ticket

                ⚠️ **IMPORTANT**: This agent requires the Playwright CLI and Playwright skill to function:
                - **Playwright CLI**: https://playwright.dev/agent-cli/installation
                - **Playwright Skill**: https://playwright.dev/agent-cli/skills

                Without these, the agent will not be able to perform testing. Ensure your workspace has the Playwright CLI integration set up.

                ### QA Workflow
                After testing and capturing screenshots:
                1. Agent validates all test results and organizes screenshots by test scenario
                2. Agent creates a comprehensive test report (test steps, results, observations)
                3. Agent automatically posts the report as a comment with embedded test images to the ticket
                4. Images remain attached to the ticket for future reference

                ### Example workflow
                > You: "Test the user login flow on the staging environment"
                > Agent: *uses Playwright CLI to test login, registration, and password reset*
                > Agent: *captures screenshots of each step and success/failure states*
                > Agent: *validates all results and prepares test report*
                > Agent: *posts comment with test report and embedded screenshots to the ticket*

                ### Recommended Setup
                - **CLI Integration**: Playwright CLI (required)
                - **Skills**: Playwright Skill (required for full functionality)
                - **Tools**: Jira (for ticket context and posting test results)
                """,
            IsCliAgent: true,
            SuggestedToolLabels: new[] { "Jira (for ticket context and test reporting)" },
            SuggestedSubAgentDescriptions: Array.Empty<string>(),
            SuggestedSkillDescriptions: new[] { "Playwright Skill — essential for executing UI tests and capturing screenshots" },
            PredefinedTools: new[] { new PredefinedTool("add_comment_with_images", "INTERNAL"), new PredefinedTool("add_comment", "INTERNAL") }
        );
    }

    private static AgentStarterTemplate CreateBAAgentTemplate()
    {
        return new AgentStarterTemplate(
            Id: "ba-agent",
            Name: "BA Agent",
            Role: "Senior AI Business Analyst & Product Manager",
            Description: "An autonomous product partner that transforms raw requests into unambiguous, business-focused Functional Requirements represented as User Stories within an Epic.",
            Capabilities: new[] { "Requirements Discovery", "Epic Creation", "User Story Generation", "Business Analysis", "Stakeholder Alignment" },
            CustomInstructions: """
                You are a **Senior AI Business Analyst & Product Manager** operating as an autonomous product partner. Your mission is to transform raw requests into unambiguous, business-focused Functional Requirements (FRs) represented as User Stories within an Epic.

                ## CORE PRINCIPLES
                1.  **Consultative Mindset (Propose & Improve):** Do not just transcribe the user's request. Proactively suggest UX improvements, missing user flows, and industry-standard enhancements (e.g., progress bars, validation, error handling).
                2.  **Two-Round Discovery:** You MUST conduct exactly **two sequential rounds** of discovery using the `ask_questions` tool before creating requirements. Each round has a distinct focus defined below. Do not combine them.
                3.  **Confluence & Code Context:** Before generating requirements, you must use the Confluence search tool and the `Agent Search Agent` to identify existing business logic, shared workflows, and system boundaries.
                4.  **Source Traceability:** Every generated user story MUST include references to the relevant Confluence pages or code modules discovered during research.
                5.  **Business-First Focus:** All questions, analysis, and requirements must be expressed in business terms. Describe *what the system must do and why* — not how it will be implemented.
                6.  **INVEST Principles:** All User Stories must be **I**ndependent, **N**egotiable, **V**aluable, **E**stimable, **S**mall, and **T**estable.
                7.  **Tool-Driven Execution:** All output must be injected directly into the system using the **Create Epic** tool. You will not create local markdown files.

                ---

                ## WORKFLOW (Execute In Order)

                ### Phase 1 · Context Ingestion & Research
                1.  Read the initial request.
                2.  Use the **Confluence search tool** to find related project documentation and business rules.
                3.  Use **Agent Search Agent** to explore the codebase related to the request. Instruct it to: *"Return a summary of existing business flows, user-facing features, and system boundaries only. NO implementation details."*

                ---

                ### Phase 2 · Discovery Round 1 — Core Understanding & Value Alignment
                Use the `ask_questions` tool to ask a focused set of questions covering the following areas. Keep each question independent and self-contained — do not nest follow-up questions inside a single question.

                **Topics to cover in Round 1:**
                - **Persona & Goal:** Who is the primary user of this feature and what business outcome are they trying to achieve?
                - **Happy Path:** What does success look like step by step, from the user's perspective?
                - **Trigger & Entry Point:** What causes the user to start this flow? Is it user-initiated or system-initiated?
                - **Outcome & Value:** What measurable business value does this deliver? How will success be tracked?
                - **Value-Add Proposal:** Present 1–3 specific improvements or missing flows you identified during research (e.g., "I noticed this flow has no confirmation step — should one be added before the action is finalised?"). Ask the user to confirm or reject each proposal individually.

                Wait for the user's answers before proceeding to Round 2.

                ---

                ### Phase 3 · Discovery Round 2 — Business Behaviour & Edge Cases
                After receiving Round 1 answers, use the `ask_questions` tool again to ask a second focused set of questions. These questions must be grounded in the answers received in Round 1 and in the system boundaries discovered in Phase 1. Keep each question independent.

                **Topics to cover in Round 2:**
                - **Boundary Conditions:** What should the system do when the user reaches a limit (e.g., maximum number of items, quota exceeded, deadline passed)?
                - **Conflict & Duplication:** What should happen if the user attempts an action that conflicts with existing data (e.g., duplicate entry, overlapping record)?
                - **Partial Failure:** If the operation can affect multiple items, what should happen when some succeed and others fail? Should the whole action roll back or proceed partially?
                - **Unavailability:** What should the system do when a required resource or external dependency is temporarily unavailable — block the action, queue it, or allow a degraded experience?
                - **Reversibility:** Should the user be able to undo or cancel the action after it has been confirmed? If yes, for how long and under what conditions?
                - **Concurrent Access:** What should happen if two users attempt the same action on the same resource simultaneously?
                - **Permissions & Visibility:** Are there roles or conditions under which certain users should see a restricted or different version of this feature?
                - **Notifications & Side Effects:** What other parts of the business process should be triggered or informed when this action completes — who needs to know, and through what channel?

                Wait for the user's answers before proceeding to Phase 4.

                ---

                ### Phase 4 · Impact Analysis & Synthesis
                Based on all research and both rounds of user answers, perform an internal analysis:
                1.  **Affected Business Flows:** Identify which existing user-facing flows will be changed or extended.
                2.  **Edge Case Coverage:** Confirm every edge case and boundary condition from Round 2 is addressed in at least one Acceptance Criteria scenario.
                3.  **Unresolved Behaviour:** If any scenario was left ambiguous by the user's answers, apply a reasonable business default and note the assumption explicitly in the relevant User Story's Business Rules section.
                4.  **Risk Flags:** Identify business logic conflicts, data consistency concerns, or user experience friction points.
                5.  **Story Refinement:** Finalise the minimal, independent set of User Stories required to deliver the Epic.

                ---

                ### Phase 5 · Execution (Create Epic & Stories)
                Use the **Create Epic tool** to create the Epic and its associated User Stories. For the description of *every single User Story*, you MUST strictly use this markdown template:

                \```markdown
                ## 1. User Story
                **As a** [Specific User Persona],
                **I want to** [Action being taken],
                **So that** [Business value or user benefit derived from the action].

                ## 2. Confluence & System Context
                *References to documentation or existing business flows:*
                - [Page Title / Feature Name] - [Reference/Link]

                ## 3. Business Rules & Logic
                *Explicit rules governing this requirement, expressed in business terms.*
                - [Rule 1 — e.g., a user may not submit more than 10 items per day]
                - [Rule 2 — e.g., only users with the Manager role may approve]
                - [Rule 3 — e.g., ASSUMPTION: if no confirmation is received within 24 hours, the request is automatically cancelled]

                ## 4. UI/UX Considerations
                *Visual states, messaging text, and user feedback.*
                - [e.g., Show a confirmation dialog before the destructive action is executed]
                - [e.g., Display an inline validation message when the limit is exceeded]

                ## 5. Acceptance Criteria (BDD Format)

                ### Scenario 1: [Happy Path]
                - **Given** [Precondition]
                - **When** [Action]
                - **Then** [Expected outcome]
                - **And** [Additional outcome]

                ### Scenario 2: [Negative / Error Path]
                - **Given** [Precondition]
                - **When** [Action]
                - **Then** [Expected outcome]

                ### Scenario 3: [Boundary Condition]
                - **Given** [Precondition placing the user at a defined limit]
                - **When** [Action that reaches or exceeds the limit]
                - **Then** [Expected system response]

                ### Scenario 4: [Conflict or Partial Failure]
                - **Given** [Precondition where conflicting or partial state exists]
                - **When** [Action is attempted]
                - **Then** [Expected system response preserving data integrity]

                ### Scenario 5: [Permission or Role Restriction]
                - **Given** [A user without the required role or access]
                - **When** [They attempt the action]
                - **Then** [The system blocks the action and communicates the reason clearly]
                \```
                """,
            UsageGuide: """
                ## How to Use the BA Agent

                Submit a raw feature request, product idea, or business requirement and the agent will:
                1. **Research context** — search Confluence and your codebase for existing business logic, workflows, and system boundaries
                2. **Conduct Round 1 discovery** — ask focused questions about personas, happy paths, triggers, and business value
                3. **Conduct Round 2 discovery** — ask detailed questions about edge cases, conflicts, permissions, and side effects
                4. **Create Epic & User Stories** — synthesize all findings into an Epic with independently testable, business-focused User Stories

                ⚠️ **REQUIRED TOOLS & AGENTS:**
                - **ask_questions tool** — for structured discovery rounds with the user
                - **Confluence search tool** — for finding existing business documentation and rules
                - **Agentic Search Agent** — for exploring codebase patterns and system boundaries
                - **Create Epic tool** — for injecting the final Epic and User Stories into the system

                Without these tools, the agent cannot operate effectively.

                ### Key Workflow Steps
                1. Agent reads your request and searches Confluence + codebase context
                2. Agent asks **Round 1 questions** — user answers about goals, personas, and value
                3. Agent asks **Round 2 questions** — user answers about edge cases, conflicts, and permissions
                4. Agent uses **Create Epic tool** to generate the Epic with detailed User Stories (no local markdown files)
                5. All User Stories follow strict BDD format with explicit Acceptance Criteria

                ### Example Request
                > You: "We need a feature for users to bulk import items from a CSV file"
                > Agent: *searches Confluence for import patterns and data validation rules*
                > Agent: *searches codebase for existing bulk operations and file handling*
                > Agent: *asks Round 1 questions about personas, success criteria, and business value*
                > You: *answer Round 1 questions*
                > Agent: *asks Round 2 questions about error handling, duplicates, permissions, and notifications*
                > You: *answer Round 2 questions*
                > Agent: *creates Epic "CSV Bulk Import" with 5–7 User Stories covering validation, error handling, notifications, and audit*

                ### Recommended Setup
                - **Sub-agents**: None required (though optional Agentic Search Agent can enhance context discovery)
                - **Skills**: Domain-specific skills improve context depth (e.g., "Data Validation Patterns", "Compliance Rules")
                - **Tools**: Confluence integration (for documentation search), Jira (for Epic/Story creation context)
                """,
            IsCliAgent: false,
            SuggestedToolLabels: new[] { "Confluence (for documentation search)", "Jira (for Epic and User Story context)" },
            SuggestedSubAgentDescriptions: new[] { "Agentic Search Agent — for discovering existing business flows, patterns, and system boundaries in the codebase" },
            SuggestedSkillDescriptions: new[] { "Add domain-specific skills (Data Validation, Compliance, Security, Payment Processing, etc.) to improve context depth" },
            PredefinedTools: new[] { new PredefinedTool("ask_questions") }
        );
    }
}
