import { NextResponse, type NextRequest } from "next/server";

import {
  clearAuthCookies,
  clientHeaders,
  exchangeRefreshToken,
  isSecureRequest,
  setAuthCookies,
} from "@/lib/auth/refresh.server";
import { isAdminPath, isGuestOnlyPath, isProtectedPath, loginUrl } from "@/lib/auth/routes";
import {
  decodeSession,
  isAdminSession,
  needsRefresh,
  REFRESH_COOKIE,
  safeRedirectPath,
  TOKEN_COOKIE,
  type Session,
} from "@/lib/auth/token";
import type { TokenResponse } from "@/types/api";

type AuthState = {
  session: Session | null;
  /** A new pair to store on the response (and already forwarded to the page via the request cookies). */
  refreshed?: TokenResponse;
  /** The refresh token was rejected: drop every auth cookie. */
  signedOut?: boolean;
};

/**
 * Keeps the access token fresh for server rendering: when it is missing or about to expire and a refresh
 * token cookie exists, swap it here, before any Server Component reads the cookie.
 */
async function resolveAuth(request: NextRequest): Promise<AuthState> {
  const token = request.cookies.get(TOKEN_COOKIE)?.value;
  const refreshToken = request.cookies.get(REFRESH_COOKIE)?.value;
  if (!refreshToken || !needsRefresh(token)) return { session: decodeSession(token) };

  const result = await exchangeRefreshToken(refreshToken, clientHeaders(request));
  if (result.ok) {
    // Server Components read the cookie from the forwarded request headers.
    request.cookies.set(TOKEN_COOKIE, result.tokens.token);
    request.cookies.set(REFRESH_COOKIE, result.tokens.refreshToken);
    return { session: decodeSession(result.tokens.token), refreshed: result.tokens };
  }
  if (result.reason === "invalid") {
    request.cookies.delete(TOKEN_COOKIE);
    request.cookies.delete(REFRESH_COOKIE);
    return { session: null, signedOut: true };
  }
  // API unavailable: keep the refresh token for the next attempt.
  return { session: decodeSession(token) };
}

/**
 * Next 16 "proxy" (formerly middleware): refreshes the session and gates routes optimistically based on
 * the JWT cookie. The API still verifies the signature on every request.
 */
export async function proxy(request: NextRequest) {
  const { pathname, search } = request.nextUrl;
  const hadToken = request.cookies.has(TOKEN_COOKIE);
  const auth = await resolveAuth(request);
  const { session } = auth;

  const finish = (response: NextResponse) => {
    if (auth.refreshed) setAuthCookies(response, auth.refreshed, isSecureRequest(request));
    else if (auth.signedOut) clearAuthCookies(response);
    return response;
  };

  if (isProtectedPath(pathname) && !session) {
    const response = NextResponse.redirect(new URL(loginUrl(pathname + search), request.url));
    if (hadToken) response.cookies.delete(TOKEN_COOKIE);
    return finish(response);
  }

  // Signed in but not an admin: send them home rather than to a 403 page.
  if (isAdminPath(pathname) && !isAdminSession(session)) {
    return finish(NextResponse.redirect(new URL("/", request.url)));
  }

  if (isGuestOnlyPath(pathname) && session) {
    const next = safeRedirectPath(request.nextUrl.searchParams.get("next"));
    return finish(NextResponse.redirect(new URL(next, request.url)));
  }

  return finish(
    auth.refreshed || auth.signedOut
      ? NextResponse.next({ request: { headers: request.headers } })
      : NextResponse.next(),
  );
}

export const config = {
  // Every page (so public pages render signed in after the access token expired), but not route
  // handlers, Next.js internals (assets, HMR, dev overlay) or static files.
  matcher: ["/((?!api/|_next/|__nextjs|favicon.ico|.*\\.[a-zA-Z0-9]+$).*)"],
};
