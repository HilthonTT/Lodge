import { NextResponse, type NextRequest } from "next/server";

import {
  clearAuthCookies,
  clientHeaders,
  exchangeRefreshToken,
  isSameOriginRequest,
  isSecureRequest,
  setAuthCookies,
} from "@/lib/auth/refresh.server";
import { REFRESH_COOKIE } from "@/lib/auth/token";

/**
 * Swaps the httpOnly refresh token cookie for a new token pair (the API rotates it on every use).
 * `200 { token, expiresOnUtc }`, `401` when the user must sign in again, `503` when the API is unavailable.
 */
export async function POST(request: NextRequest) {
  if (!isSameOriginRequest(request)) return new NextResponse(null, { status: 403 });

  const refreshToken = request.cookies.get(REFRESH_COOKIE)?.value;
  const noStore = { "Cache-Control": "no-store" };
  if (!refreshToken) {
    const response = NextResponse.json({ error: "signed_out" }, { status: 401, headers: noStore });
    clearAuthCookies(response);
    return response;
  }

  const result = await exchangeRefreshToken(refreshToken, clientHeaders(request));
  if (result.ok) {
    const { token, expiresOnUtc } = result.tokens;
    const response = NextResponse.json({ token, expiresOnUtc }, { headers: noStore });
    setAuthCookies(response, result.tokens, isSecureRequest(request));
    return response;
  }
  if (result.reason === "invalid") {
    const response = NextResponse.json({ error: "signed_out" }, { status: 401, headers: noStore });
    clearAuthCookies(response);
    return response;
  }
  return NextResponse.json({ error: "unavailable" }, { status: 503, headers: noStore });
}
