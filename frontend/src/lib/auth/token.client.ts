"use client";

import Cookies from "js-cookie";

import type { TokenResponse } from "@/types/api";

import { decodeSession, needsRefresh, SIGNED_IN_COOKIE, TOKEN_COOKIE } from "./token";

/** Fired on `window` with the new access token whenever a refresh succeeds (`CustomEvent<string>`). */
export const TOKEN_REFRESHED_EVENT = "lodge:token-refreshed";

export function readToken(): string | null {
  const token = Cookies.get(TOKEN_COOKIE) ?? null;
  // Never hand out an expired token; drop it so the proxy and server agree.
  if (token && !decodeSession(token)) {
    Cookies.remove(TOKEN_COOKIE, { path: "/" });
    return null;
  }
  return token;
}

/** Whether this browser holds a refresh token (the httpOnly cookie itself is invisible to scripts). */
export function hasRefreshToken(): boolean {
  return Cookies.get(SIGNED_IN_COOKIE) === "1";
}

const jsonPost = (url: string, body: unknown = {}) =>
  fetch(url, {
    method: "POST",
    credentials: "same-origin",
    cache: "no-store",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });

/**
 * Hands a freshly issued token pair to the Next.js server, which stores the refresh token in an
 * httpOnly cookie and the access token in a cookie this code (and Server Components) can read.
 */
export async function storeTokens(tokens: Pick<TokenResponse, "token" | "refreshToken" | "expiresOnUtc">) {
  const session = decodeSession(tokens.token);
  if (!session || !tokens.refreshToken) throw new Error("Received an invalid or expired token.");
  const response = await jsonPost("/api/auth/session", tokens);
  if (!response.ok) throw new Error("Could not store the session.");
  return session;
}

/** Revokes this browser's session on the API and clears the auth cookies. Never throws. */
export async function clearTokens() {
  try {
    await jsonPost("/api/auth/logout");
  } catch {
    // Offline: at least drop what scripts can reach. The httpOnly cookie is cleared on the next sign-out.
  }
  Cookies.remove(TOKEN_COOKIE, { path: "/" });
  Cookies.remove(SIGNED_IN_COOKIE, { path: "/" });
}

export type RefreshOutcome =
  | { ok: true; token: string }
  /** The refresh token was rejected (signed out elsewhere, expired…): the user must sign in again. */
  | { ok: false; reason: "invalid" }
  /** Network or API trouble: keep the session and try again later. */
  | { ok: false; reason: "unavailable" };

let inflight: Promise<RefreshOutcome> | null = null;

async function performRefresh(staleToken: string | null): Promise<RefreshOutcome> {
  // Another tab (or a page navigation through the proxy) may already have rotated the pair.
  const current = readToken();
  if (current && current !== staleToken && !needsRefresh(current)) return { ok: true, token: current };
  if (!hasRefreshToken()) return { ok: false, reason: "invalid" };

  try {
    const response = await jsonPost("/api/auth/refresh");
    if (response.ok) {
      const { token } = (await response.json()) as { token: string };
      return { ok: true, token };
    }
    return response.status === 401 ? { ok: false, reason: "invalid" } : { ok: false, reason: "unavailable" };
  } catch {
    return { ok: false, reason: "unavailable" };
  }
}

/**
 * Gets a new access token. Single-flight: every caller in this tab shares one request, and tabs take
 * turns through a Web Lock, so the rotating refresh token is never sent twice. `staleToken` is the token
 * the caller considers used up (e.g. the one that just got a 401); a different, fresh token in the
 * cookie means someone else already refreshed.
 */
export function refreshAccessToken(staleToken: string | null = readToken()): Promise<RefreshOutcome> {
  inflight ??= (async () => {
    const run = () => performRefresh(staleToken);
    const outcome =
      typeof navigator !== "undefined" && navigator.locks
        ? await navigator.locks.request("lodge:refresh-token", run)
        : await run();
    if (outcome.ok) window.dispatchEvent(new CustomEvent(TOKEN_REFRESHED_EVENT, { detail: outcome.token }));
    return outcome;
  })().finally(() => {
    inflight = null;
  });
  return inflight;
}

/** A usable access token for the next request, refreshing first when it is missing or about to expire. */
export async function getFreshToken(): Promise<string | null> {
  const token = readToken();
  if (!needsRefresh(token) || !hasRefreshToken()) return token;
  const outcome = await refreshAccessToken(token);
  return outcome.ok ? outcome.token : token;
}
