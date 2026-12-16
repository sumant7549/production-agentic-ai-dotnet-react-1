import { env } from "@/config/env";

type Role = "customer" | "order-approver" | "security-admin";
const tokens = new Map<Role, string>();

export async function getDevelopmentToken(role: Role) {
  const existing = tokens.get(role);
  if (existing) return existing;
  const baseUrl = env.apiBaseUrl.replace(/\/$/, "");
  const response = await fetch(`${baseUrl}/api/auth/development-token/${role}`, { method: "POST" });
  if (!response.ok) throw new Error(`Authentication failed for the ${role} role.`);
  const payload = (await response.json()) as { accessToken: string };
  tokens.set(role, payload.accessToken);
  return payload.accessToken;
}

export async function authorizationHeader(role: Role = "customer") {
  return { Authorization: `Bearer ${await getDevelopmentToken(role)}` };
}
