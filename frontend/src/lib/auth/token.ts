import { jwtDecode } from "jwt-decode";

import type { UserRole } from "@/types/api";

/** The access token (JWT). Readable by scripts: the browser client and SignalR send it as a bearer token. */
export const TOKEN_COOKIE = "lodge_token";
/** The rotating refresh token. httpOnly: only the Next.js server (proxy and /api/auth/*) ever reads it. */
export const REFRESH_COOKIE = "lodge_refresh";
/** "1" while a refresh token cookie exists, so client code knows a refresh is worth trying. Holds no secret. */
export const SIGNED_IN_COOKIE = "lodge_signed_in";

/** Refresh the access token once it has less than this much life left. */
export const REFRESH_MARGIN_MS = 60_000;

/** Claims issued by Lodge.Infrastructure/Authentication/JwtProvider. */
type LodgeJwtClaims = {
  userId?: string;
  email?: string;
  name?: string;
  imageId?: string;
  /** "true" / "false": a snapshot taken when the token was issued. */
  emailVerified?: string;
  /** "Guest" or "Admin". A string, or an array if several roles are issued. */
  role?: string | string[];
  /** Long-form claim name some .NET token handlers emit instead of `role`. */
  "http://schemas.microsoft.com/ws/2008/06/identity/claims/role"?: string | string[];
  /** Id of the sign-in session (see GET /users/me/sessions). Missing in tokens issued before sessions existed. */
  sid?: string;
  exp?: number;
};

const ROLE_CLAIM_URI = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

function readRole(claims: LodgeJwtClaims): UserRole {
  const raw = claims.role ?? claims[ROLE_CLAIM_URI];
  const roles = Array.isArray(raw) ? raw : raw ? [raw] : [];
  return roles.some((r) => r.toLowerCase() === "admin") ? "Admin" : "Guest";
}

export type Session = {
  userId: string;
  email: string;
  name: string;
  imageId: string | null;
  role: UserRole;
  /** From the token, so it can lag behind the account until the session is refreshed. */
  emailVerified: boolean;
  /** The sign-in session the token belongs to, or null for tokens issued before sessions existed. */
  sessionId: string | null;
  /** Expiry as epoch milliseconds. */
  expiresAt: number;
};

/** Small skew so we never send a token that expires in flight. */
const EXPIRY_SKEW_MS = 10_000;

/** Decodes (does not verify) a token and returns a session if it is well-formed and unexpired. */
export function decodeSession(token: string | null | undefined, now = Date.now()): Session | null {
  if (!token) return null;
  try {
    const claims = jwtDecode<LodgeJwtClaims>(token);
    if (!claims.userId || !claims.exp) return null;
    const expiresAt = claims.exp * 1000;
    if (expiresAt - EXPIRY_SKEW_MS <= now) return null;
    return {
      userId: claims.userId,
      email: claims.email ?? "",
      name: claims.name?.trim() || claims.email || "Guest",
      imageId: claims.imageId || null,
      role: readRole(claims),
      // Tokens issued before the claim existed belong to verified (seeded) accounts.
      emailVerified: claims.emailVerified?.toLowerCase() !== "false",
      sessionId: claims.sid || null,
      expiresAt,
    };
  } catch {
    return null;
  }
}

/** Whether a well-formed token should be swapped for a new one before it is used. */
export function needsRefresh(token: string | null | undefined, now = Date.now()): boolean {
  const session = decodeSession(token, now);
  return !session || session.expiresAt - REFRESH_MARGIN_MS <= now;
}

/** Whether the (optimistically decoded) session belongs to an administrator. */
export function isAdminSession(session: Session | null | undefined): boolean {
  return session?.role === "Admin";
}

/**
 * Only allow same-origin relative redirects ("/bookings"), never "//evil.com". Resolved with the URL parser, because
 * browsers strip tabs and newlines and read "\\" as "/": "/\t/evil.com" would otherwise leave the site.
 */
export function safeRedirectPath(value: string | null | undefined, fallback = "/"): string {
  if (!value?.startsWith("/")) return fallback;
  try {
    const base = "http://localhost";
    const url = new URL(value, base);
    // "/.//evil.com" is normalized to the path "//evil.com", which would be read as another host the next time.
    if (url.pathname.startsWith("//")) return fallback;
    return url.origin === base ? `${url.pathname}${url.search}${url.hash}` : fallback;
  } catch {
    return fallback;
  }
}
