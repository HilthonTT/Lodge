import "server-only";

import type { NextRequest, NextResponse } from "next/server";

import { SERVER_API_URL } from "@/lib/env.server";
import type { TokenResponse } from "@/types/api";

import { decodeSession, REFRESH_COOKIE, SIGNED_IN_COOKIE, TOKEN_COOKIE } from "./token";

/**
 * Server half of the token handling, shared by `src/proxy.ts` and the `/api/auth/*` route handlers.
 *
 * The refresh token lives only in an httpOnly cookie, so every refresh goes through the Next.js server.
 * The API rotates the refresh token on every use and rejects the old one, so concurrent refreshes with the
 * same cookie (several tabs, a page navigation racing a client-side refresh, prefetches…) must not each
 * call the API. They share one in-flight exchange, and its result is kept for a short grace period so a
 * request that still carries the previous cookie gets the same new pair instead of a 400.
 */

/** Matches the API's default `Sessions:RefreshTokenLifetimeInDays` (sliding, renewed on every refresh). */
const REFRESH_COOKIE_MAX_AGE_S = 30 * 24 * 60 * 60;
/** How long a finished exchange is reused for requests that still send the old refresh token. */
const GRACE_MS = 30_000;
const API_TIMEOUT_MS = 10_000;

export type RefreshResult =
  | { ok: true; tokens: TokenResponse }
  /** The refresh token is unknown, rotated, revoked or expired: the user must sign in again. */
  | { ok: false; reason: "invalid" }
  /** The API couldn't be reached or failed: keep the cookies and try again later. */
  | { ok: false; reason: "unavailable" };

type Entry = { promise: Promise<RefreshResult>; expiresAt: number };

// On globalThis so the proxy and the route handlers (separate bundles, same process) share it.
const store = globalThis as typeof globalThis & { __lodgeRefreshes?: Map<string, Entry> };
const inflight = (store.__lodgeRefreshes ??= new Map<string, Entry>());

function sweep(now: number) {
  for (const [key, entry] of inflight) if (entry.expiresAt <= now) inflight.delete(key);
}

/** Headers that let the API describe the session ("Chrome on Windows") like a direct browser request would. */
export function clientHeaders(request: NextRequest): Record<string, string> {
  const headers: Record<string, string> = {};
  const userAgent = request.headers.get("user-agent");
  const forwardedFor = request.headers.get("x-forwarded-for");
  if (userAgent) headers["User-Agent"] = userAgent;
  if (forwardedFor) headers["X-Forwarded-For"] = forwardedFor;
  return headers;
}

async function callRefresh(refreshToken: string, headers: Record<string, string>): Promise<RefreshResult> {
  try {
    const response = await fetch(`${SERVER_API_URL}/authentication/refresh-token`, {
      method: "POST",
      headers: { ...headers, "Content-Type": "application/json", Accept: "application/json" },
      body: JSON.stringify({ refreshToken }),
      cache: "no-store",
      signal: AbortSignal.timeout(API_TIMEOUT_MS),
    });
    if (response.ok) {
      const tokens = (await response.json()) as TokenResponse;
      return decodeSession(tokens.token) && tokens.refreshToken
        ? { ok: true, tokens }
        : { ok: false, reason: "unavailable" };
    }
    // 400 Authentication.InvalidRefreshToken (or a validation error for a malformed one).
    return response.status === 400 || response.status === 401
      ? { ok: false, reason: "invalid" }
      : { ok: false, reason: "unavailable" };
  } catch {
    return { ok: false, reason: "unavailable" };
  }
}

/** Exchanges a refresh token for a new pair, at most once per refresh token (see above). */
export function exchangeRefreshToken(refreshToken: string, headers: Record<string, string>): Promise<RefreshResult> {
  const now = Date.now();
  sweep(now);
  const existing = inflight.get(refreshToken);
  if (existing) return existing.promise;

  const entry: Entry = { promise: callRefresh(refreshToken, headers), expiresAt: Number.POSITIVE_INFINITY };
  inflight.set(refreshToken, entry);
  void entry.promise.then((result) => {
    // Don't remember outages: the next request should try again.
    if (!result.ok && result.reason === "unavailable") inflight.delete(refreshToken);
    else entry.expiresAt = Date.now() + GRACE_MS;
  });
  return entry.promise;
}

/** Best-effort `POST /authentication/logout`: revokes the session of the refresh token (or of the bearer token). */
export async function revokeServerSession(
  refreshToken: string | undefined,
  accessToken: string | undefined,
  headers: Record<string, string>,
): Promise<void> {
  if (!refreshToken && !accessToken) return;
  // A refresh that raced the sign-out (e.g. a navigation through the proxy) has already rotated the
  // cookie's token: revoke the session through the token it was rotated to, which is still valid.
  const rotated = refreshToken ? inflight.get(refreshToken) : undefined;
  if (rotated) {
    const result = await rotated.promise;
    if (result.ok) refreshToken = result.tokens.refreshToken;
  }
  try {
    await fetch(`${SERVER_API_URL}/authentication/logout`, {
      method: "POST",
      headers: {
        ...headers,
        "Content-Type": "application/json",
        ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
      },
      body: JSON.stringify(refreshToken ? { refreshToken } : {}),
      cache: "no-store",
      signal: AbortSignal.timeout(API_TIMEOUT_MS),
    });
  } catch {
    // Signing out locally must work even when the API is down.
  }
}

/** Secure cookies on HTTPS, including behind a TLS-terminating proxy. */
export function isSecureRequest(request: NextRequest): boolean {
  return (
    request.nextUrl.protocol === "https:" || request.headers.get("x-forwarded-proto")?.split(",")[0]?.trim() === "https"
  );
}

/** Stores a token pair: the access token until it expires, the refresh token httpOnly with a sliding lifetime. */
export function setAuthCookies(response: NextResponse, tokens: TokenResponse, secure: boolean) {
  const session = decodeSession(tokens.token);
  const base = { path: "/", sameSite: "lax" as const, secure };
  if (session) response.cookies.set(TOKEN_COOKIE, tokens.token, { ...base, expires: new Date(session.expiresAt) });
  response.cookies.set(REFRESH_COOKIE, tokens.refreshToken, {
    ...base,
    httpOnly: true,
    maxAge: REFRESH_COOKIE_MAX_AGE_S,
  });
  response.cookies.set(SIGNED_IN_COOKIE, "1", { ...base, maxAge: REFRESH_COOKIE_MAX_AGE_S });
}

export function clearAuthCookies(response: NextResponse) {
  for (const name of [TOKEN_COOKIE, REFRESH_COOKIE, SIGNED_IN_COOKIE]) {
    response.cookies.set(name, "", { path: "/", maxAge: 0 });
  }
}

/**
 * Cheap CSRF guard for the cookie-writing route handlers: the request must come from this origin
 * (browsers always send `Origin` on POST). Cross-site forms also can't send `application/json`.
 */
export function isSameOriginRequest(request: NextRequest): boolean {
  const origin = request.headers.get("origin");
  if (!origin) return false;
  const host = request.headers.get("x-forwarded-host") ?? request.headers.get("host");
  try {
    return new URL(origin).host === host;
  } catch {
    return false;
  }
}
