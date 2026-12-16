import { render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { ReactElement } from "react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { AssistantPanel } from "./AssistantPanel";
import { decideApproval, deleteConversation, getApprovals, getAssistantStatus, getConversation, getConversations, streamAssistantResponse } from "./api";

vi.mock("./api", () => ({
  getAssistantStatus: vi.fn(),
  getConversation: vi.fn(),
  getConversations: vi.fn(),
  deleteConversation: vi.fn(),
  decideApproval: vi.fn(),
  getApprovals: vi.fn(),
  streamAssistantResponse: vi.fn(),
}));

function renderWithQueryClient(ui: ReactElement) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return render(
    <QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>,
  );
}

describe("AssistantPanel", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();
    vi.mocked(getConversations).mockResolvedValue([]);
    vi.mocked(getConversation).mockRejectedValue(new Error("not loaded"));
    vi.mocked(deleteConversation).mockResolvedValue(undefined);
    vi.mocked(getApprovals).mockResolvedValue([]);
    vi.mocked(decideApproval).mockResolvedValue({
      id: "approval-1", action: "place-order", risk: "high", status: "executed",
      summary: "Place one laptop.", expiresAt: "2026-11-27T18:00:00Z",
      orderId: "order-1", orderNumber: "NX-1001",
    });
    vi.mocked(streamAssistantResponse).mockResolvedValue(undefined);
    vi.mocked(getAssistantStatus).mockResolvedValue({
      enabled: true,
      provider: "OpenAI",
      model: "gpt-5.6-terra",
      capabilities: [
        "chat",
        "prompt-styles",
        "streaming",
        "cancellation",
        "product-tools",
        "inventory-tools",
        "rag",
        "citations",
      ],
      responseStyles: ["concise", "balanced", "detailed"],
    });
  });

  it("shows the cloud provider and transparent capability boundary", async () => {
    renderWithQueryClient(<AssistantPanel open onClose={() => undefined} />);

    expect(screen.getByRole("dialog", { name: "Nexa AI assistant" })).toBeInTheDocument();
    expect(await screen.findByText("OpenAI · gpt-5.6-terra")).toBeInTheDocument();
    expect(screen.getByText("Cloud")).toBeInTheDocument();
    expect(screen.getByText(/coordinate specialist agents/i)).toBeInTheDocument();
  });

  it("does not render while closed", () => {
    renderWithQueryClient(<AssistantPanel open={false} onClose={() => undefined} />);

    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("allows the response style to be selected", async () => {
    const user = userEvent.setup();
    renderWithQueryClient(<AssistantPanel open onClose={() => undefined} />);

    const detailed = screen.getByRole("button", { name: "Detailed" });
    await user.click(detailed);

    expect(detailed).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByRole("button", { name: "Balanced" })).toHaveAttribute(
      "aria-pressed",
      "false",
    );
  });

  it("shows read-only tool activity alongside the streamed answer", async () => {
    vi.mocked(streamAssistantResponse).mockImplementation(
      async (_messages, _responseStyle, onEvent) => {
        onEvent({
          type: "tool",
          name: "search_products",
          label: "Searched the live product catalog",
        });
        onEvent({ type: "delta", sequence: 0, content: "I found two products." });
        onEvent({ type: "done", requestId: "test", chunks: 1, elapsedMs: 50 });
      },
    );
    const user = userEvent.setup();
    renderWithQueryClient(<AssistantPanel open onClose={() => undefined} />);

    await user.click(
      screen.getByRole("button", {
        name: "Show me AI-ready laptops with at least 16 GB VRAM.",
      }),
    );

    expect(await screen.findByText("Searched the live product catalog")).toBeInTheDocument();
    expect(screen.getByText("I found two products.")).toBeInTheDocument();
  });

  it("shows the JEV route and evidence verification result", async () => {
    vi.mocked(streamAssistantResponse).mockImplementation(
      async (_messages, _responseStyle, onEvent) => {
        onEvent({
          type: "handoff",
          fromAgent: "NexaStore Orchestrator",
          toAgent: "NexaStore Sales Agent",
          intent: "shopping-and-recommendations",
          reasonCode: "sales-default-route",
        });
        onEvent({
          type: "governance",
          route: "mixed",
          risk: "medium",
          evidenceRequirement: "knowledge-and-live-commerce",
          allowed: true,
          reasonCode: "document-and-live-commerce-claims",
          requiredTools: ["search_knowledge_base", "search_products"],
        });
        onEvent({ type: "delta", sequence: 0, content: "Grounded recommendation." });
        onEvent({
          type: "verification",
          passed: true,
          status: "verified",
          evidenceUsed: ["search_knowledge_base", "search_products"],
          missingEvidence: [],
        });
        onEvent({ type: "done", requestId: "jev-test", chunks: 1, elapsedMs: 50 });
      },
    );
    const user = userEvent.setup();
    renderWithQueryClient(<AssistantPanel open onClose={() => undefined} />);

    await user.click(
      screen.getByRole("button", {
        name: "What hardware does the local LLM guide recommend?",
      }),
    );

    expect(await screen.findByText(/JEV · mixed · knowledge-and-live-commerce/i)).toBeInTheDocument();
    expect(screen.getByText(/NexaStore Orchestrator → NexaStore Sales Agent/i)).toBeInTheDocument();
    expect(screen.getByText("Evidence verified")).toBeInTheDocument();
  });

  it("renders a correlated AG-UI run timeline through completion", async () => {
    vi.mocked(streamAssistantResponse).mockImplementation(
      async (_messages, _responseStyle, onEvent) => {
        onEvent({ type: "started", requestId: "run-12345678", agent: "NexaStore Orchestrator",
          model: "gpt-5.6-terra", responseStyle: "balanced" });
        onEvent({ type: "handoff", fromAgent: "NexaStore Orchestrator",
          toAgent: "NexaStore Product Agent", intent: "product-discovery", reasonCode: "product-route" });
        onEvent({ type: "tool", name: "search_products", label: "Searched the live product catalog" });
        onEvent({ type: "delta", sequence: 0, content: "One product matched." });
        onEvent({ type: "done", requestId: "run-12345678", chunks: 1, elapsedMs: 1200 });
      },
    );
    const user = userEvent.setup();
    renderWithQueryClient(<AssistantPanel open onClose={() => undefined} />);

    await user.click(screen.getByRole("button", { name: "Show me AI-ready laptops with at least 16 GB VRAM." }));

    expect(await screen.findByTestId("agent-run-timeline")).toBeInTheDocument();
    expect(screen.getAllByText("Run completed").length).toBeGreaterThan(0);
    expect(screen.getByText("Handed off to NexaStore Product Agent")).toBeInTheDocument();
    expect(screen.getAllByText("Searched the live product catalog").length).toBeGreaterThan(0);
    expect(screen.getByText("1.2s")).toBeInTheDocument();
  });

  it("renders assistant Markdown as semantic HTML", async () => {
    vi.mocked(streamAssistantResponse).mockImplementation(
      async (_messages, _responseStyle, onEvent) => {
        onEvent({ type: "delta", sequence: 0, content: "### Policy summary\n\n- **14 days** for laptops." });
        onEvent({ type: "done", requestId: "test", chunks: 1, elapsedMs: 50 });
      },
    );
    const user = userEvent.setup();
    renderWithQueryClient(<AssistantPanel open onClose={() => undefined} />);

    await user.click(screen.getByRole("button", { name: "Summarize the return policy and cite the source." }));

    expect(await screen.findByRole("heading", { name: "Policy summary", level: 3 })).toBeInTheDocument();
    expect(screen.getByText("14 days").tagName).toBe("STRONG");
  });

  it("renders and approves a human approval request", async () => {
    vi.mocked(streamAssistantResponse).mockImplementation(async (_messages, _style, onEvent) => {
      onEvent({ type: "approval", id: "approval-1", action: "place-order", risk: "high",
        status: "pending", summary: "Place one laptop.", expiresAt: "2026-11-27T18:00:00Z" });
      onEvent({ type: "done", requestId: "approval-test", chunks: 0, elapsedMs: 20 });
    });
    const user = userEvent.setup();
    renderWithQueryClient(<AssistantPanel open onClose={() => undefined} />);

    await user.click(screen.getByRole("button", { name: "Add one NexaBook AI Studio 16 to my cart." }));
    await user.click(await screen.findByRole("button", { name: "Approver: approve order" }));

    expect(decideApproval).toHaveBeenCalledWith("approval-1", "approve");
    expect(await screen.findByText("Order NX-1001 was placed.")).toBeInTheDocument();
  });

  it("removes a failed empty response before retrying", async () => {
    vi.mocked(streamAssistantResponse)
      .mockRejectedValueOnce(new Error("Provider failed"))
      .mockImplementationOnce(async (_messages, _responseStyle, onEvent) => {
        onEvent({ type: "delta", sequence: 0, content: "Recovered response" });
        onEvent({ type: "done", requestId: "retry", chunks: 1, elapsedMs: 25 });
      });
    const user = userEvent.setup();
    renderWithQueryClient(<AssistantPanel open onClose={() => undefined} />);

    await user.click(
      screen.getByRole("button", {
        name: "Show me AI-ready laptops with at least 16 GB VRAM.",
      }),
    );
    expect(await screen.findByText("Provider failed")).toBeInTheDocument();

    const input = screen.getByPlaceholderText("Ask about developer and AI hardware…");
    await user.type(input, "Try the search again");
    await user.click(screen.getByRole("button", { name: "Send message" }));

    expect(await screen.findByText("Recovered response")).toBeInTheDocument();
    const retryMessages = vi.mocked(streamAssistantResponse).mock.calls[1][0];
    expect(retryMessages.every((message) => message.content.trim().length > 0)).toBe(true);
    expect(retryMessages.map((message) => message.content)).toEqual([
      "Show me AI-ready laptops with at least 16 GB VRAM.",
      "Try the search again",
    ]);
  });
});
