"use client";

import type { InternalAxiosRequestConfig } from "axios";

import { getFreshToken, hasRefreshToken, refreshAccessToken } from "@/lib/auth/token.client";
import { API_URL } from "@/lib/env";

import { createHttpClient, toApiError, type Http } from "./client";

export const UNAUTHORIZED_EVENT = "lodge:unauthorized";

type RetriableConfig = InternalAxiosRequestConfig & { _lodgeRetried?: boolean; _lodgeToken?: string | null };

let instance: Http | null = null;

function signalUnauthorized() {
  if (typeof window !== "undefined") window.dispatchEvent(new Event(UNAUTHORIZED_EVENT));
}

/**
 * Browser HTTP client: attaches a fresh JWT (refreshing it first when it is about to expire), retries
 * once after a `401` with a refreshed token, and broadcasts a `401` that a refresh can't fix.
 */
export function getBrowserHttp(): Http {
  if (instance) return instance;

  const http = createHttpClient(API_URL);
  instance = http;
  // Replaces the generic error mapping: the retry below needs the original axios error and its config.
  http.interceptors.response.clear();
  http.interceptors.request.use(async (config: RetriableConfig) => {
    const token = await getFreshToken();
    config._lodgeToken = token;
    if (token) config.headers.set("Authorization", `Bearer ${token}`);
    return config;
  });
  http.interceptors.response.use(undefined, async (error: unknown) => {
    const apiError = toApiError(error);
    if (!apiError.isUnauthorized) return Promise.reject(apiError);

    const config = (error as { config?: RetriableConfig }).config;
    if (config && !config._lodgeRetried && hasRefreshToken()) {
      const outcome = await refreshAccessToken(config._lodgeToken ?? null);
      if (outcome.ok) {
        config._lodgeRetried = true;
        config.headers.set("Authorization", `Bearer ${outcome.token}`);
        // The request interceptor runs again and picks up the new token from the cookie.
        return http.request(config);
      }
      if (outcome.reason === "unavailable") return Promise.reject(apiError);
    }
    signalUnauthorized();
    return Promise.reject(apiError);
  });
  return instance;
}
