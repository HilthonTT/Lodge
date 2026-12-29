import type { NextConfig } from "next";
import createNextIntlPlugin from "next-intl/plugin";

import { getImageRemotePatterns } from "./src/lib/image-hosts";

const apiBaseUrl = process.env.NEXT_PUBLIC_API_BASE_URL ?? "http://localhost:8000";

const nextConfig: NextConfig = {
  output: "standalone",
  reactStrictMode: true,
  poweredByHeader: false,
  // Don't let `next dev` generate/maintain an AGENTS.md file in the repo.
  agentRules: false,
  images: {
    remotePatterns: getImageRemotePatterns(apiBaseUrl).map((p) => ({
      protocol: p.protocol,
      hostname: p.hostname,
      port: p.port ?? "",
    })),
  },
  async headers() {
    return [
      {
        source: "/:path*",
        headers: [
          { key: "X-Content-Type-Options", value: "nosniff" },
          { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
          { key: "X-Frame-Options", value: "DENY" },
          // No script-src: Next.js needs per-request nonces for that, which would make every page dynamic.
          {
            key: "Content-Security-Policy",
            value: "base-uri 'self'; object-src 'none'; form-action 'self'; frame-ancestors 'none'",
          },
          { key: "Permissions-Policy", value: "camera=(), microphone=(), geolocation=()" },
          // Browsers ignore this header on plain HTTP, so it does not affect local development.
          { key: "Strict-Transport-Security", value: "max-age=31536000" },
        ],
      },
    ];
  },
};

// Locale is resolved per request (cookie, then Accept-Language) in src/i18n/request.ts.
const withNextIntl = createNextIntlPlugin("./src/i18n/request.ts");

export default withNextIntl(nextConfig);
