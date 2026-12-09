import { NextResponse, type NextRequest } from "next/server";

import { isSameOriginRequest, isSecureRequest, setAuthCookies } from "@/lib/auth/refresh.server";
import { decodeSession } from "@/lib/auth/token";
import type { TokenResponse } from "@/types/api";

/**
 * Stores the token pair the browser just received from login, 2FA login, register or the social login
 * callback. The refresh token goes into an httpOnly cookie, so scripts can't read it after this point.
 */
export async function POST(request: NextRequest) {
  if (!isSameOriginRequest(request)) return new NextResponse(null, { status: 403 });

  const body = (await request.json().catch(() => null)) as Partial<TokenResponse> | null;
  const token = typeof body?.token === "string" ? body.token : "";
  const refreshToken = typeof body?.refreshToken === "string" ? body.refreshToken : "";
  if (!decodeSession(token) || !refreshToken) {
    return NextResponse.json({ error: "invalid_tokens" }, { status: 400 });
  }

  const response = NextResponse.json({ token }, { headers: { "Cache-Control": "no-store" } });
  setAuthCookies(response, { token, refreshToken, expiresOnUtc: body?.expiresOnUtc ?? "" }, isSecureRequest(request));
  return response;
}
