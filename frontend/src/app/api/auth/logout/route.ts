import { NextResponse, type NextRequest } from "next/server";

import {
  clearAuthCookies,
  clientHeaders,
  isSameOriginRequest,
  revokeServerSession,
} from "@/lib/auth/refresh.server";
import { REFRESH_COOKIE, TOKEN_COOKIE } from "@/lib/auth/token";

/** Revokes this browser's session on the API (best effort) and clears every auth cookie. Always `204`. */
export async function POST(request: NextRequest) {
  if (!isSameOriginRequest(request)) return new NextResponse(null, { status: 403 });

  await revokeServerSession(
    request.cookies.get(REFRESH_COOKIE)?.value,
    request.cookies.get(TOKEN_COOKIE)?.value,
    clientHeaders(request),
  );

  const response = new NextResponse(null, { status: 204, headers: { "Cache-Control": "no-store" } });
  clearAuthCookies(response);
  return response;
}
