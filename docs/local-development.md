# Local Development and Debugging

This is the recommended course-recording and breakpoint-debugging topology:

```text
Browser
  |
  v
React/Vite on http://localhost:5173
  |  proxies /api and /health
  v
NexaStore API in Visual Studio on http://localhost:5175
  |                              |
  |                              +--> self-hosted MCP endpoint /mcp
  v
PostgreSQL + pgvector in Docker on localhost:5432
```

Do not keep the Compose frontend running in this mode. Its Nginx configuration
routes `/api` to `http://nexastore-api:8080`, which targets the API container and
cannot reach breakpoints in Visual Studio.

## 1. Stop application containers and start PostgreSQL

From the repository root:

```powershell
docker compose stop nexastore-api nexastore-web
docker compose up -d postgres
docker compose ps
```

PostgreSQL should be healthy and published on `localhost:5432`.

## 2. Configure local secrets

Visual Studio and `dotnet run` do not automatically read Docker Compose's `.env`
file. Keep credentials out of `appsettings.json` and configure .NET user secrets:

```powershell
dotnet user-secrets set "ConnectionStrings:NexaStore" "Host=localhost;Port=5432;Database=nexastore;Username=nexastore;Password=NexaStore_Local_2026!" --project backend/NexaStore.Api
dotnet user-secrets set "AI:Providers:OpenAI:ApiKey" "<YOUR_OPENAI_API_KEY>" --project backend/NexaStore.Api
```

The local configuration uses:

```text
API URL:     http://localhost:5175
MCP URL:     http://localhost:5175/mcp
```

Normal RAG queries read previously ingested chunks and embeddings directly from
PostgreSQL/pgvector. A filesystem `Knowledge:RootPath` override is not required
for the local demo. It is needed only when deliberately running PDF ingestion.

Never use `http://localhost:8080/mcp` when the API runs in Visual Studio. Port
`8080` is the API container's internal port and is only appropriate inside that
container.

Module 17 runs Microsoft Agent Framework inside the same local API process. It
does not require Azure Portal, an Azure subscription, an additional container,
or a database migration. Confirm the active execution path with:

```powershell
Invoke-RestMethod http://localhost:5175/api/assistant/runtime
```

Set `AgentRuntime:Provider` to `MicrosoftAgentFramework` for the module demo or
`Native` to compare with the earlier direct `IChatClient` path, then restart the
API after changing configuration.

## 3. Create and apply EF Core migrations

The Visual Studio profile intentionally does not apply migrations at startup.
Migration creation and database application are separate operations.

### Course-author workflow: the model changed

While recording a module that adds or changes EF entities/configuration, first
generate the migration from the repository root:

```powershell
dotnet ef migrations add <MigrationName> --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
```

Inspect the generated `Up()` and `Down()` methods. Commit these three artifacts
together:

```text
<timestamp>_<MigrationName>.cs
<timestamp>_<MigrationName>.Designer.cs
NexaStoreDbContextModelSnapshot.cs
```

Then start PostgreSQL and apply the migration:

```powershell
docker compose up -d postgres
dotnet ef database update --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api --connection "Host=localhost;Port=5432;Database=nexastore;Username=nexastore;Password=NexaStore_Local_2026!"
```

### Student or secondary-checkout workflow: migration already exists

After cloning, copying, or merging completed module code, do not run
`migrations add` for that same change. Run only `database update`; it applies all
committed migrations that are absent from `__EFMigrationsHistory`. If Docker
Compose already initialized the database, it simply reports that the database is
up to date. Docker may apply committed migrations, but never creates migration
source files.

### Cart-item key-generation migration

Module 12 includes the committed metadata migration:

```text
20261114195716_FixCartItemKeyGeneration
```

It accompanies this mapping in
`backend/NexaStore.Infrastructure/Persistence/Configurations/CartItemConfiguration.cs`:

```csharp
builder.Property(item => item.Id).ValueGeneratedNever();
```

The mapping tells EF Core that `CartItem` GUIDs are created by the application.
Without it, adding a new item to an existing cart that had previously been
cleared during checkout could be interpreted as an update to a nonexistent row,
resulting in `DbUpdateConcurrencyException`.

During the original Module 12 implementation, create it with:

```powershell
dotnet ef migrations add FixCartItemKeyGeneration --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
```

The generated migration contains empty `Up()` and `Down()` methods because no PostgreSQL
column changes are required. It records the updated model metadata and keeps all
checkouts on the same migration history. Run the standard `database update`
command above. If the Udemy checkout starts before the migration files are
created, record `migrations add` there. If those files were already copied or
merged into it, do not generate them a second time.

If the command reports:

```text
No migrations were applied. The database is already up to date.
```

the migration history is current. Rebuild and restart the API because the
effective runtime fix is compiled into `CartItemConfiguration`.

Module 13 adds `20261119055252_AddAgentMemoryAndWorkflowState`, which creates
the conversation, message, summary, and durable checkout-state tables. The same
`dotnet ef database update` command applies it. Unlike the earlier metadata-only
cart migration, this migration changes the PostgreSQL schema and must be applied
before using conversation resume or restart-safe order confirmation.

The original Module 13 recording creates it before applying it:

```powershell
dotnet ef migrations add AddAgentMemoryAndWorkflowState --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
```

Module 14 adds `20261127120307_AddHumanApprovalWorkflow`, which creates
`human_approval_requests` for durable pending, approved, rejected, expired,
failed, and executed decisions. Apply it with the same `database update` command
above before testing the approval card. If EF reports pending model changes,
confirm that the migration `.cs`, `.Designer.cs`, and updated
`NexaStoreDbContextModelSnapshot.cs` are synchronized. Generate the migration in
the Udemy checkout when recording the model change; do not generate it there if
the completed migration files were already copied or merged from branch 14.

The original Module 14 recording creates it before applying it:

```powershell
dotnet ef migrations add AddHumanApprovalWorkflow --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
```

Module 16 adds `AddSecurityAuditEvents`, which persists security-relevant human
approval decisions without storing prompts, answers, credentials, or document
content. In a recording checkout, create it and then update the database:

```powershell
dotnet ef migrations add AddSecurityAuditEvents --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
dotnet ef database update --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api --connection "Host=localhost;Port=5432;Database=nexastore;Username=nexastore;Password=NexaStore_Local_2026!"
```

If `AddSecurityAuditEvents` already exists after copying or merging branch 16,
do not create another migration for the same model change. Run only the second
command. See [Module 16 assurance documentation](security-evaluation-observability.md)
for development tokens and the role-separated demo.

### If `database update` reports pending model changes

Do not suppress `PendingModelChangesWarning`. It means the model compiled from
the current checkout does not match `NexaStoreDbContextModelSnapshot.cs`.

From the repository root, confirm the mismatch:

```powershell
dotnet ef migrations has-pending-model-changes --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
```

If it reports pending changes, first check whether the committed Module 13
migration exists:

```powershell
Get-ChildItem backend\NexaStore.Infrastructure\Persistence\Migrations\*AddAgentMemoryAndWorkflowState*
```

For a secondary checkout such as `C:\Rahul\ML\Udemy\agent+net`, the preferred
fix is to copy or merge these authoritative files from the source checkout:

```text
20261119055252_AddAgentMemoryAndWorkflowState.cs
20261119055252_AddAgentMemoryAndWorkflowState.Designer.cs
NexaStoreDbContextModelSnapshot.cs
```

The entity, configuration, migration, designer, and snapshot files must come
from the same revision. Do not copy only the migration class or only the model
snapshot.

Run `has-pending-model-changes` again. The expected result is:

```text
No changes have been made to the model since the last migration.
```

If the checkout intentionally contains additional model changes that are not in
the authoritative branch, create a follow-up migration rather than reusing an
existing migration name:

```powershell
dotnet ef migrations add SyncAgentMemoryAndWorkflowState --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
```

Inspect the generated migration before applying it. It should contain only the
expected memory/state differences and must not drop existing commerce,
knowledge-base, or pgvector tables. Then apply it:

```powershell
dotnet ef database update --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api --connection "Host=localhost;Port=5432;Database=nexastore;Username=nexastore;Password=NexaStore_Local_2026!"
```

Finally, verify once more:

```powershell
dotnet ef migrations has-pending-model-changes --project backend/NexaStore.Infrastructure --startup-project backend/NexaStore.Api
```

Do not use `ConfigureWarnings` to ignore this warning. Suppression can allow the
application model and database schema to drift apart while hiding the actual
migration problem.

## 4. Run the API in Visual Studio

Select `NexaStore.Api` as the startup project and run the `api` profile. Verify:

```powershell
Invoke-RestMethod http://localhost:5175/health
Invoke-RestMethod http://localhost:5175/api/assistant/status
Invoke-RestMethod http://localhost:5175/api/mcp/status
```

Swagger is available at `http://localhost:5175/swagger`.

## 5. Run React locally

In a second terminal:

```powershell
cd frontend\nexastore-web
npm.cmd install
npm.cmd run dev
```

Open `http://localhost:5173`. Vite proxies `/api` and `/health` to
`http://localhost:5175`, so frontend requests reach the Visual Studio debugger.
Use `npm.cmd` when PowerShell execution policy prevents `npm.ps1` from running.

## 6. Inspect MCP

Start the web Inspector:

```powershell
npx --yes @modelcontextprotocol/inspector@2.5.0 --web --server-url http://localhost:5175/mcp --transport http --protocol-era legacy
```

Or list tools from the terminal:

```powershell
npx --yes @modelcontextprotocol/inspector@2.5.0 --cli --transport http --server-url http://localhost:5175/mcp --method tools/list
```

Invoke `search_products` with:

```json
{
  "category": "AI Laptops",
  "minimumVramGb": 16,
  "aiReady": true
}
```

The expected result contains `NexaBook AI Studio 16` and an explicit
`"error": null` property.

## 7. Debugging timeouts and cancellation

MCP Inspector has a bounded request timeout. If Visual Studio remains paused at
a breakpoint, Inspector may cancel the request and the cancellation token flows
through MCP, application services, EF Core, and PostgreSQL. Visual Studio can
then break on `OperationCanceledException` inside otherwise-correct repository
code.

For breakpoint-heavy debugging:

1. Open the Inspector server settings.
2. Set `requestTimeout` to `300000` milliseconds.
3. Disconnect and reconnect the Inspector.
4. Disable break-on-thrown for `OperationCanceledException` and
   `TaskCanceledException` when investigating normal client cancellation.
5. Place the breakpoint inside the target tool, not on MCP client initialization.

For the VRAM example, the expected tool arguments are:

```text
keyword       = null
category      = "AI Laptops" or null
minimumVramGb = 16
aiReady       = true
```

The agent prompt and tool schema instruct the model not to place complete user
requests or structured requirements inside `keyword`.

## Troubleshooting checklist

| Symptom | Check |
| --- | --- |
| Visual Studio breakpoint is never reached | Stop `nexastore-web`; run Vite locally |
| API cannot connect to PostgreSQL | PostgreSQL is healthy and local connection includes username/password |
| MCP discovery fails locally | `Mcp:ServerUrl` is `http://localhost:5175/mcp` |
| MCP tool times out while stepping | Raise Inspector `requestTimeout` and continue execution before it expires |
| Inspector says `error` is required | Rebuild/restart API and reconnect Inspector so it reloads the fixed tool schema |
| Assistant request reports empty content | Clear the old conversation and run the frontend containing empty-placeholder cleanup |
