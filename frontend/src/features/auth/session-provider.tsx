"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useTranslations } from "next-intl";
import { createContext, use, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { toast } from "sonner";

import { UNAUTHORIZED_EVENT } from "@/lib/api/browser";
import { isProtectedPath, loginUrl } from "@/lib/auth/routes";
import { decodeSession, isAdminSession, REFRESH_MARGIN_MS, type Session } from "@/lib/auth/token";
import {
  clearTokens,
  hasRefreshToken,
  readToken,
  refreshAccessToken,
  storeTokens,
  TOKEN_REFRESHED_EVENT,
} from "@/lib/auth/token.client";
import type { TokenResponse } from "@/types/api";

type SignOutOptions = {
  /** Where to go afterwards. Defaults to the login page when on a protected route. */
  redirectTo?: string;
  reason?: "expired" | "user";
};

type SessionContextValue = {
  session: Session | null;
  isAuthenticated: boolean;
  /** Optimistic (decoded, not verified) role check; the API enforces it. */
  isAdmin: boolean;
  /** Stores a token pair from login, 2FA login, register or social login. */
  signIn: (tokens: Pick<TokenResponse, "token" | "refreshToken" | "expiresOnUtc">) => Promise<Session>;
  /** Revokes this browser's session on the API, clears local state and navigates away. */
  signOut: (options?: SignOutOptions) => Promise<void>;
  /** Patch local session claims (e.g. after a name change). */
  updateSession: (patch: Partial<Pick<Session, "name">>) => void;
};

const SessionContext = createContext<SessionContextValue | null>(null);

/** Retry delay when a proactive refresh couldn't reach the server. */
const REFRESH_RETRY_MS = 30_000;

export function SessionProvider({
  initialSession,
  children,
}: {
  initialSession: Session | null;
  children: React.ReactNode;
}) {
  const t = useTranslations("auth");
  const router = useRouter();
  const queryClient = useQueryClient();
  const [session, setSession] = useState<Session | null>(initialSession);
  const signingOut = useRef(false);

  const signIn = useCallback(async (tokens: Pick<TokenResponse, "token" | "refreshToken" | "expiresOnUtc">) => {
    const next = await storeTokens(tokens);
    signingOut.current = false;
    setSession(next);
    return next;
  }, []);

  const signOut = useCallback(
    async ({ redirectTo, reason = "user" }: SignOutOptions = {}) => {
      if (signingOut.current) return;
      signingOut.current = true;
      // Clearing the session first also stops the SignalR connection (see RealtimeProvider).
      setSession(null);
      queryClient.removeQueries({ queryKey: ["bookings"] });
      queryClient.removeQueries({ queryKey: ["users"] });
      queryClient.removeQueries({ queryKey: ["hosting"] });
      queryClient.removeQueries({ queryKey: ["wishlists"] });
      queryClient.removeQueries({ queryKey: ["messaging"] });
      queryClient.removeQueries({ queryKey: ["notifications"] });
      queryClient.removeQueries({ queryKey: ["experience-bookings"] });

      if (reason === "expired") {
        toast.info(t("sessionExpired"), { description: t("sessionExpiredDescription") });
      }

      // Wait for the cookies to be gone, or the proxy would sign the user straight back in.
      await clearTokens();

      const path = window.location.pathname;
      const target =
        redirectTo ?? (isProtectedPath(path) ? loginUrl(path + window.location.search) : undefined);
      if (target) router.replace(target);
      router.refresh();
    },
    [queryClient, router, t],
  );

  const updateSession = useCallback((patch: Partial<Pick<Session, "name">>) => {
    setSession((current) => (current ? { ...current, ...patch } : current));
  }, []);

  // Pick up tokens refreshed anywhere in this tab (HTTP client, SignalR, another provider effect).
  useEffect(() => {
    const onRefreshed = (event: Event) => {
      const next = decodeSession((event as CustomEvent<string>).detail);
      if (next) setSession(next);
    };
    window.addEventListener(TOKEN_REFRESHED_EVENT, onRefreshed);
    return () => window.removeEventListener(TOKEN_REFRESHED_EVENT, onRefreshed);
  }, []);

  // Refresh the access token shortly before it expires. Without a refresh token (sessions from before
  // refresh tokens existed), sign out when it expires instead.
  useEffect(() => {
    if (!session) return;
    let timer: number | undefined;
    let cancelled = false;

    const refresh = async () => {
      if (!hasRefreshToken()) {
        if (Date.now() >= session.expiresAt - 10_000) void signOut({ reason: "expired" });
        return;
      }
      const outcome = await refreshAccessToken(readToken());
      if (cancelled || outcome.ok) return; // The refreshed event updates `session`, which re-arms this effect.
      if (outcome.reason === "invalid") void signOut({ reason: "expired" });
      else timer = window.setTimeout(refresh, REFRESH_RETRY_MS);
    };

    const delay = session.expiresAt - REFRESH_MARGIN_MS - Date.now();
    // setTimeout overflows above ~24.8 days; tokens are short-lived anyway.
    if (delay > 2_147_000_000) return;
    timer = window.setTimeout(refresh, Math.max(delay, 0));

    // Timers are throttled in background tabs and paused while the computer sleeps: check on return.
    const onVisible = () => {
      if (document.visibilityState === "visible" && Date.now() >= session.expiresAt - REFRESH_MARGIN_MS) {
        window.clearTimeout(timer);
        void refresh();
      }
    };
    document.addEventListener("visibilitychange", onVisible);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
      document.removeEventListener("visibilitychange", onVisible);
    };
  }, [session, signOut]);

  // A 401 the HTTP client couldn't fix with a refresh: the session is gone (revoked, expired…).
  useEffect(() => {
    if (!session) return;
    const onUnauthorized = () => void signOut({ reason: "expired" });
    window.addEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
    return () => window.removeEventListener(UNAUTHORIZED_EVENT, onUnauthorized);
  }, [session, signOut]);

  const value = useMemo<SessionContextValue>(
    () => ({
      session,
      isAuthenticated: session !== null,
      isAdmin: isAdminSession(session),
      signIn,
      signOut,
      updateSession,
    }),
    [session, signIn, signOut, updateSession],
  );

  return <SessionContext value={value}>{children}</SessionContext>;
}

export function useSession() {
  const context = use(SessionContext);
  if (!context) throw new Error("useSession must be used inside <SessionProvider>");
  return context;
}

/**
 * Current user id for protected screens. Null only briefly, e.g. right after the
 * session expired and before the redirect to /login happens.
 */
export function useUserId(): string | null {
  return useSession().session?.userId ?? null;
}
