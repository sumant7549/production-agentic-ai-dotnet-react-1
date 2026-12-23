# NexaStore

### Production Agentic AI with .NET 10, React, MCP, and RAG

## 🎓 Build This Project Step by Step on Udemy

> **Production Agentic AI with .NET 10** takes you from the e-commerce
> foundation through tools, RAG, MCP, agent governance, and production-ready
> agentic architecture using the complete NexaStore implementation.

[![Enroll in the Udemy Course](https://img.shields.io/badge/ENROLL_NOW-Udemy_Course-A435F0?style=for-the-badge&logo=udemy&logoColor=white)](https://www.udemy.com/course/agentic-ai-with-dotnet/?couponCode=95FF08AB8F2CFAE7E4CE)

**[Get the course with the coupon already applied →](https://www.udemy.com/course/agentic-ai-with-dotnet/?couponCode=95FF08AB8F2CFAE7E4CE)**

Coupon code: `95FF08AB8F2CFAE7E4CE`

[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![React](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=07111f)](https://react.dev/)
[![TypeScript](https://img.shields.io/badge/TypeScript-6-3178C6?logo=typescript&logoColor=white)](https://www.typescriptlang.org/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-pgvector-4169E1?logo=postgresql&logoColor=white)](https://github.com/pgvector/pgvector)
[![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)](https://docs.docker.com/compose/)
[![MCP](https://img.shields.io/badge/MCP-Streamable_HTTP-7C3AED)](https://modelcontextprotocol.io/)
[![MAF](https://img.shields.io/badge/Microsoft-Agent_Framework-5C2D91)](https://learn.microsoft.com/agent-framework/)

**Computing for Developers, Creators & AI Builders**

![NexaStore application storefront](docs/images/nexastore-application.png)

> Build a real e-commerce application, ground it with a PDF knowledge base,
> expose its capabilities through MCP, and evolve it into a production-oriented
> AI agent—all with modern .NET and React.

NexaStore is a production-oriented .NET 10 modular-monolith e-commerce
application that evolves incrementally into an agentic AI reference platform.
The current application combines the conventional commerce foundation with a
provider-selectable conversational AI integration. OpenAI is the cloud-first
default and Ollama remains available as a local fallback. The
assistant can query public commerce data through read-only tools and retrieve
source-grounded answers from a PostgreSQL/pgvector knowledge base. The same
read-only capabilities are published and consumed through the Model Context
Protocol (MCP) by the NexaStore Support & Shopping Agent. A deterministic JEV
decision layer now governs routing, evidence requirements, and post-response
verification. A reusable agent harness now owns execution budgets, run context,
tool permissions, lifecycle events, and cancellation. A bounded orchestrator now
routes each request to one least-privilege Sales, Product, Support, Policy,
Enterprise, or Commerce Operations specialist.

## Phase 1: available now

Phase 1 delivers an end-to-end application rather than an isolated AI demo:

- Production-ready e-commerce foundation with .NET 10, React 19, and PostgreSQL
- Provider-neutral AI through `Microsoft.Extensions.AI`
- Local Ollama and cloud OpenAI provider paths
- Streaming chat, response styles, cancellation, and Markdown rendering
- Read-only function tools over live catalog and inventory data
- PDF ingestion, OpenAI embeddings, pgvector, and idempotent indexing
- Hybrid retrieval, reranking, grounding thresholds, and exact citations
- MCP Streamable HTTP server, tools, resources, discovery, and allowlisting
- A bounded single Support & Shopping Agent that combines tools with RAG
- JEV judgment, evidence routing, policy enforcement, and verification
- A reusable production agent harness with execution budgets and tool policies
- Governed multi-agent routing across six least-privilege specialists
- Docker Compose, health checks, migrations, logging, and automated tests

### Application flow

```mermaid
flowchart LR
    UI[React storefront and AI assistant]
    API[.NET 10 API]
    ORCH[NexaStore Orchestrator]
    AGENTS[Sales Product Support Policy Enterprise Commerce Operations]
    HARNESS[Agent Harness]
    MAF[Microsoft Agent Framework]
    MCP[MCP tools and resources]
    RAG[Hybrid RAG]
    DB[(PostgreSQL + pgvector)]
    LLM[OpenAI or Ollama]

    UI -->|REST + SSE| API
    API --> ORCH
    ORCH --> AGENTS
    AGENTS --> HARNESS
    HARNESS --> MAF
    MAF --> LLM
    MAF --> MCP
    MCP --> RAG
    MCP --> DB
    RAG --> DB
```

## Module 02: local LLM

- `Microsoft.Extensions.AI.IChatClient` provider abstraction
- Ollama local model integration
- Server-Sent Events streaming API
- Multi-turn React assistant experience with cancellation
- Server-owned safety and capability-boundary prompt
- Docker-managed model provisioning and persistent model storage

See [local AI documentation](docs/local-ai.md) for configuration, model selection, and manual verification.

## Module 03: prompting and streaming

- Composable, server-owned system and response-style prompts
- Concise, balanced, and detailed response modes
- Server-controlled temperature and output-token limits
- Structured `started`, `delta`, `done`, and `error` SSE events
- Ordered chunks, request correlation, elapsed-time reporting, and cancellation
- Clear-conversation and response-style controls in the React assistant

See [prompting and streaming documentation](docs/prompting-streaming.md) for the prompt architecture, streaming protocol, and module boundaries.

## Module 04: AI tools

- Automatic function invocation through `Microsoft.Extensions.AI`
- Live product search, product-detail, category, and inventory tools
- Strongly typed tool inputs and compact structured results
- Read-only allowlist with bounded catalog results and inventory quantities
- Tool-loop iteration and error limits
- Visible tool activity in the streaming React experience

See [AI tools documentation](docs/ai-tools.md) for the tool contracts, execution flow, safeguards, and module boundaries.

## Module 05: cloud LLM provider

- Direct OpenAI integration through `Microsoft.Extensions.AI`
- OpenAI cloud-first configuration with Ollama fallback
- Shared streaming and function-invocation pipeline across providers
- Startup validation for provider, credentials, endpoint, model, and timeout
- Server-only secret handling and provider-aware frontend status
- Docker Compose profiles so Ollama starts only when requested

See [cloud LLM provider documentation](docs/cloud-llm-provider.md) for secure configuration and provider switching.

## Module 06: OpenAI RAG with pgvector

- PDF extraction with page metadata across the six knowledge domains
- Overlapping, page-aware chunks and batched OpenAI embeddings
- PostgreSQL `vector(1536)` storage with an HNSW cosine index
- SHA-256 idempotent ingestion that skips unchanged documents
- Semantic-search API plus an allowlisted `search_knowledge_base` AI tool
- Document-title and page-number citations in assistant answers

See [RAG and pgvector documentation](docs/rag-pgvector.md) for ingestion, configuration, APIs, and module boundaries.

## Module 07: advanced RAG

- Hybrid dense-vector and PostgreSQL full-text retrieval
- Domain-aware query expansion and metadata/category routing
- Candidate reranking, near-duplicate removal, and relevance thresholds
- Evidence-bound citations and explicit insufficient-evidence responses
- Safe GitHub-flavored Markdown rendering in the streaming React assistant

See [advanced RAG documentation](docs/advanced-rag.md) for retrieval scoring, grounding behavior, and verification.

## Module 08: Model Context Protocol (MCP)

- Official MCP .NET SDK with Streamable HTTP transport at `/mcp`
- Runtime discovery of product, inventory, category, and knowledge tools
- A read-only `nexastore://capabilities` resource for client orientation
- Explicit tool allowlisting and fail-closed discovery validation
- MCP-backed assistant execution without coupling prompts to implementations
- Protocol-level integration coverage for discovery and tool invocation

See [MCP documentation](docs/mcp.md) for architecture, configuration, client testing, and module boundaries.

## Module 09: single support and shopping agent

- A named `NexaStore Support & Shopping Agent` with explicit goals and boundaries
- Model-driven intent routing across live commerce tools and grounded documents
- Bounded observe-decide-act execution through MCP function invocation
- Mixed workflows that combine support guidance, product matching, and inventory
- Focused clarification, evidence classification, and deterministic stop rules
- Read-only operation with no delegation, mutation, or fictional capabilities

See [single-agent documentation](docs/single-agent.md) for the orchestration loop, decision policy, configuration, and testing scenarios.

## Module 10: JEV decision layer

- Deterministic Judgment, Evidence, and Verification around the agent loop
- Request routes for general, commerce, knowledge, mixed, and restricted work
- Pre-model blocking of unsupported write operations such as ordering or refunds
- Route-specific requirements for MCP commerce, inventory, and RAG evidence
- Observation of successfully completed tools rather than model claims
- Post-response checks for required evidence, non-empty output, and citations
- Live governance and verification badges in the React assistant

See [JEV decision-layer documentation](docs/jev-decision-layer.md) for the architecture, enforcement flow, configuration, API contract, and demo scenarios.

## Module 11: agent harness engineering

- A reusable `IAgentHarness` execution boundary independent of agent identity
- Typed agent definitions, run requests, run context, and lifecycle events
- Per-agent tool permissions applied after MCP discovery
- Run-duration, conversation-size, tool-discovery, and iteration budgets
- Preflight rejection when JEV-required evidence tools are unavailable
- Provider-neutral model options, streaming, cancellation, and verification
- Observer hooks for future tracing, evaluations, AG-UI, and audit pipelines

See [agent harness documentation](docs/agent-harness.md) for the runtime architecture, policies, configuration, extension points, and demo workflow.

## Module 12: governed multi-agent system

- A deterministic NexaStore Orchestrator with a single bounded handoff
- Sales, Product, Support, Policy, Enterprise, and Commerce Operations agents
- Explicit specialist identities, responsibilities, prompts, and tool boundaries
- Least-privilege tool intersection after MCP discovery
- Typed handoff events rendered in the streaming React assistant
- Shared agent harness, execution budgets, cancellation, JEV, and verification
- Guarded cart writes and idempotent two-step order confirmation
- No recursive delegation, peer-to-peer loops, or duplicated specialist answers

See [multi-agent documentation](docs/multi-agent.md) for the routing policy, specialist capability matrix, handoff protocol, safeguards, and demo scenarios.

## Module 13: durable memory and workflow state

- PostgreSQL-owned conversations instead of browser-owned chat history
- Conversation resume after refresh through a stable conversation ID
- Bounded recent-message context and deterministic untrusted summaries
- Customer-scoped list, read, and delete conversation APIs
- Persistent checkout workflow state that survives API restarts
- SHA-256 confirmation-code storage, expiration, cart fingerprints, and idempotent order replay
- Fresh JEV judgment and specialist permissions on every remembered turn

See [memory and state documentation](docs/memory-state.md) for the schema,
migration command, API contract, safety boundaries, and demo workflow.

## Module 14: human-in-the-loop approval

- Pauses confirmed order placement before the irreversible commerce action
- Persists approval requests, actors, reasons, timestamps, outcomes, and errors
- Streams typed approval events to an interactive React Approve/Reject card
- Revalidates expiry and cart state before execution and guarantees idempotent replay
- Exposes approval list, detail, approve, and reject APIs for operational workflows

See [human-in-the-loop documentation](docs/human-in-the-loop.md) for the lifecycle,
API contract, migration command, safety model, and recording demo.

## Module 15: AG-UI agent experiences

- Correlated agent runs with running, waiting, completed, failed, and cancelled states
- Collapsible event timeline for handoffs, JEV, tools, approvals, and verification
- Visible elapsed duration, model, response style, specialist, and tool activity
- User-driven streaming cancellation with an immediate terminal state
- Durable reconstruction of pending human-approval runs after reopening the assistant
- Structured results remain paired with grounded Markdown answers

See [AG-UI documentation](docs/ag-ui.md) for the event mapping, state model,
protocol boundary, and recommended demonstration sequence.

## Module 16: security, evaluation, and observability

- JWT authentication with customer, order-approver, and security-admin roles
- Separation of customer order submission from human approval authority
- Claim-derived actor identity; approval APIs never trust a client actor field
- Prompt-injection detection for user input and retrieved knowledge passages
- Authenticated MCP, AI rate limits, security headers, and secret validation
- Durable metadata-only approval audit events with correlation identifiers
- Deterministic routing, JEV, and prompt-security evaluation suite
- OpenTelemetry traces and metrics plus a protected operational snapshot API
- Patched dependencies with NuGet vulnerability warnings enforced

See [security, evaluation, and observability documentation](docs/security-evaluation-observability.md)
for the threat model, configuration, APIs, tests, and demo sequence.

## Module 17: Microsoft Agent Framework

- Existing specialist agents adapted to MAF `ChatClientAgent` instances
- Reuses the OpenAI/Ollama `IChatClient`, MCP tools, RAG, memory and React UI
- Selectable `Native` and `MicrosoftAgentFramework` runtimes for comparison
- Preserves deterministic routing, JEV, HITL, authorization and audit controls
- Adds a runtime-inspection API and startup configuration validation
- Runs locally without an Azure subscription or Azure Portal
- Establishes the deployment seam for the following Microsoft Foundry module

See [Microsoft Agent Framework documentation](docs/microsoft-agent-framework.md)
for the architecture mapping, responsibility boundary, configuration, tests,
common mistakes and complete recording sequence.

## Coming shortly: the Azure production journey

The next modules take the locally validated NexaStore architecture to Azure:

- **Microsoft Foundry migration** — host the locally validated MAF agent architecture on Azure
- **Azure managed services** — managed search, storage, identity, secrets, monitoring, and AI services
- **AKS production deployment** — container orchestration, scaling, health, resilience, and release strategy

## Backend status

- .NET 10 ASP.NET Core REST API
- EF Core 10 with PostgreSQL
- Structured product search
- Transactional cart-to-order workflow
- Optimistic inventory/order concurrency through PostgreSQL `xmin`
- FluentValidation and ProblemDetails
- Serilog structured logging
- OpenAPI and Swagger UI
- Liveness, readiness, and combined health checks
- Unit, persistence, workflow, and HTTP integration tests

See [backend documentation](docs/backend.md) for configuration and execution.

## Frontend status

- React 19 and TypeScript 6 on Vite 8
- Tailwind CSS 4 design system and responsive premium storefront
- Product discovery, filters, product details, cart, checkout, and order history
- TanStack Query server-state management and typed Axios API boundary
- React Router route architecture with loading, error, empty, and 404 states
- Vitest and Testing Library coverage

See [frontend documentation](frontend/nexastore-web/README.md) for setup and quality commands.

## Run the application locally

For the development workflow used in the course, keep only PostgreSQL in
Docker and run both application processes locally:

```text
Local React/Vite :5173
        ↓ /api proxy
Visual Studio API :5175
        ↓
Docker PostgreSQL/pgvector :5432

Visual Studio API :5175
        ↓ self-hosted MCP client
http://localhost:5175/mcp
```

```powershell
docker compose stop nexastore-api nexastore-web
docker compose up -d postgres
```

Start the `api` launch profile in Visual Studio, then start React locally:

```powershell
cd frontend\nexastore-web
npm.cmd install
npm.cmd run dev
```

Visual Studio does not automatically import the repository `.env` file. Store
the local database connection and OpenAI key with .NET user secrets. See the
[complete local debugging guide](docs/local-development.md) for first-run
migrations, secrets, MCP Inspector, breakpoint timeout guidance, and common
Docker/local routing mistakes.

### EF Core migration workflow

When recording a module that changes the EF Core model, demonstrate migration
creation first from the repository root:

```powershell
dotnet ef migrations add <MigrationName> --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
```

Inspect and commit the generated migration `.cs`, `.Designer.cs`, and updated
`NexaStoreDbContextModelSnapshot.cs`. Then start PostgreSQL and apply it:

```powershell
docker compose up -d postgres
dotnet ef database update --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api --connection "Host=localhost;Port=5432;Database=nexastore;Username=nexastore;Password=<POSTGRES_PASSWORD>"
```

`migrations add` creates version-controlled source files; `database update`
applies those files to PostgreSQL. Docker Compose can apply committed migrations
at API startup, but it does not generate migration source files. Students who
clone completed module code run only `database update`. Multiple checkouts must
share the same migration files and migration ID instead of independently
generating the same migration.

Module 12 includes the metadata-only
`20261114195716_FixCartItemKeyGeneration` migration. It pairs with
`CartItem.Id.ValueGeneratedNever()` so a new item added to a previously cleared
cart is inserted instead of treated as a stale update. Apply it with the same
`dotnet ef database update` command above, rebuild the API, and do not recreate
the migration in a secondary checkout. See
[the multi-agent persistence notes](docs/multi-agent.md#cart-persistence-and-ef-migration).

- Storefront: `http://localhost:5173`
- API and Swagger: `http://localhost:5175`
- MCP Streamable HTTP endpoint: `http://localhost:5175/mcp`
- PostgreSQL: `localhost:5432`

## Repository

```text
backend/        .NET solution projects
tests/          Unit and integration tests
frontend/       React storefront
knowledge-base/ Source PDF corpus for RAG ingestion
docs/           Architecture and operating documentation
```
