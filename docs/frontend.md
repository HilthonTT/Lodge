# Frontend

The frontend is a Next.js 16 App Router app with React 19, in [`frontend/`](../frontend). The [frontend README](../frontend/README.md) lists its scripts, environment variables and Docker usage. This page covers how the app is organised.

## Stack

| Concern | Choice |
| --- | --- |
| Framework | Next.js 16 (App Router, Turbopack, `output: "standalone"`) |
| UI | Tailwind CSS v4 (CSS-first config in `src/app/globals.css`), shadcn-style primitives on Radix UI, lucide icons, Geist font |
| Server state | TanStack Query 5 |
| Forms | react-hook-form + zod 4 |
| HTTP | One typed axios client (`src/lib/api`) |
| Dates | date-fns 4, react-day-picker 10 |
| Feedback | sonner toasts, skeleton loading states |
| Theming | next-themes (light / dark / system) |
| Localization | next-intl 4 (en, nl, fr), cookie-based, no URL prefix |
| Maps | react-leaflet, loaded lazily when the map scrolls into view |

## Folder layout

```
frontend/src/
├─ app/                     routes only: thin pages that compose feature components
│  ├─ (main)/               listing, search, apartment detail, stays (checkout), bookings, settings, admin/bookings
│  ├─ (auth)/               login, register, forgot/reset password, verify e-mail, social login callback
│  └─ api/                  route handlers: health (container check), auth/{session,refresh,logout}
├─ features/<feature>/      apartments · auth · bookings · users
│  ├─ api/                  typed endpoint functions: (http, …args) => Promise<T>
│  ├─ components/           feature UI
│  ├─ hooks/                TanStack Query queries/mutations wrapping api/
│  └─ schemas/              zod schemas shared by forms
├─ components/
│  ├─ ui/                   design-system primitives (button, dialog, calendar, …)
│  ├─ layout/               navbar, footer, user menu
│  └─ shared/               cross-feature building blocks (empty/error states, …)
├─ i18n/                    next-intl: locale config, request config, language action, typed messages
├─ lib/                     env (zod-validated), api clients, auth/session, dates, formatting, query keys
├─ types/api.ts             mirrors backend/src/Lodge.Contracts
└─ proxy.ts                 token refresh + route protection (Next 16's replacement for middleware)

frontend/messages/          en.json (source of truth), nl.json, fr.json
```

Rule of thumb: `app/` decides *what* is on a page, `features/` decides *how*, and `components/ui` must never import from `features/`.

## Data flow

* **Server components** fetch with `getServerHttp()` (`src/lib/api/server.ts`). It reads the JWT from the request cookie and calls the API directly. Inside Docker it uses `API_INTERNAL_BASE_URL` (e.g. `http://gateway:8080`).
* **Client components** use TanStack Query hooks from `features/*/hooks`, which call the browser HTTP client. Query keys all live in `src/lib/query-keys.ts`, so invalidation stays consistent.
* Nothing is fetched at build time. Every data page is rendered on demand, so `next build` works without a backend. When the API is down, pages show an error state instead of crashing.
* API errors arrive as RFC 9457 problem details. Toasts and form errors show the problem's `detail`.

## Authentication

Every sign-in returns a token pair: a short-lived access token (JWT) and a rotating refresh token (see [Tokens](api.md#tokens)).

| Cookie | Holds | Readable by scripts | Lifetime |
| --- | --- | --- | --- |
| `lodge_token` | access token | yes (the browser HTTP client and SignalR send it as a bearer token) | until the JWT expires |
| `lodge_refresh` | refresh token | **no** (`httpOnly`) | 30 days, renewed on every refresh |
| `lodge_signed_in` | `"1"`, no secret | yes, so client code knows a refresh is worth trying | same as `lodge_refresh` |

All three are `SameSite=Lax`, `Path=/`, and `Secure` on HTTPS. Only the Next.js server writes them:

1. **Sign-in.** Login, 2FA login and register call the API from the browser (so the session records the user's own browser and address), then post the pair to `POST /api/auth/session`, which sets the cookies. The social login callback (`/auth/callback#token=…&refreshToken=…`) does the same and removes the fragment from history.
2. **Refresh.** The refresh token never reaches scripts again. Refreshes go through the Next.js server:
   * **Server side**, `src/proxy.ts` runs on every page. When the access token is missing or expires within a minute and a refresh cookie exists, it swaps the pair before any Server Component reads the cookie.
   * **Client side**, `POST /api/auth/refresh` swaps the pair. The session provider calls it a minute before the access token expires (and when a sleeping tab wakes up). The browser HTTP client calls it before a request when the token is about to expire, and after a `401`, retrying the request once.
3. **Single flight.** The API rotates the refresh token and rejects the old one, so it must never be sent twice. In a tab, all callers share one refresh promise. Tabs take turns through a Web Lock, and a tab that finds a fresh token in the cookie uses it instead of refreshing again. On the server, the proxy and route handlers share one exchange per refresh token, and keep its result for 30 seconds, so requests still carrying the old cookie get the same new pair.
4. **Sign-out.** `POST /api/auth/logout` revokes the session on the API (`POST /authentication/logout` with the refresh token) and clears the cookies. The session provider then clears cached user data, which also stops the SignalR connection. When a refresh is rejected (the session was revoked elsewhere, the password was reset, the refresh token expired), the user is signed out with a *session expired* toast and sent to the login page if the page needs an account.
5. `src/proxy.ts` also gates routes. Signed-out users who open `/bookings`, `/settings`, `/stays`, `/admin` and the other account pages are redirected to `/login?next=…`; signed-in users who open `/login` or `/register` are redirected away. The `next` parameter only accepts same-site paths.
6. `/admin/*` additionally requires the `Admin` role, read from the token's `role` claim. Guests are redirected to `/`. The admin pages also check the role on the server with `requireAdminSession()`, and the API enforces it again.

> [!NOTE]
> The proxy check is only optimistic (it decodes the token but cannot verify it). The API verifies the token's signature on every request.

> [!NOTE]
> Because refreshes go through the Next.js server, the API sees the frontend server's address, not the browser's, for a refresh. The address shown in *Where you're signed in* is the one of the last sign-in or refresh.

## Account settings

* **Login & security** (`/settings/login-and-security`): password, two-step verification, connected accounts and **Where you're signed in**, the list of active sessions with device, IP address, last activity and a *This device* badge. Each session can be signed out, or every session except this one, after a confirmation. Changing the password keeps this session and signs out the others.
* **Privacy & data** (`/settings/privacy`):
  * **Download your data** fetches `GET /users/me/export` with the bearer token and saves it as `lodge-data-<date>.json`.
  * **Delete account** opens a dialog that lists what happens, then asks for the password (or, for accounts without one, the e-mail address typed out) and, with 2FA on, an authenticator code. When the API refuses (`409 Account.*`), the dialog explains why and links to the page that resolves it (trips, reservations, experiences or payouts). After deletion the user is signed out and lands on the home page with a confirmation toast.

## Booking UX

* `GET /apartments/{id}/booked-dates` returns booked **nights**. In the calendar, those days are crossed out and can't be picked as check-in. Once a check-in is picked, check-out is allowed up to and including the next booked night, so back-to-back stays are possible.
* Ratings (`averageRating`, `reviewCount`) come with every apartment from the API. Cards show a star with the average, or *New* when there are no reviews, and search can sort by *Top rated*.
* A completed booking shows *Write a review* until `hasReview` is true, then a *Reviewed* marker.
* The price breakdown comes from `GET /apartments/{id}/price`, so the totals always match what the backend charges.
* Reserving goes through `/stays/{id}` (a review page) and sends a fixed `X-Idempotency-Key` per page visit, so a double-click can't create two bookings.

## Admin area

Signing in as an admin (`admin@lodge.dev` / `Admin123!` in the demo data) adds **Manage bookings** to the user menu. The page at `/admin/bookings`:

* lists every booking with guest, stay, total, status and created date, as a table on desktop and cards on mobile;
* has status filter chips and pagination, both kept in the URL (`?status=reserved&page=2`);
* offers **Reject** for reserved bookings and **Mark completed** for confirmed stays that have ended, each behind a confirmation dialog, with optimistic updates that roll back on error.

## Localization

The UI ships in English (default), Dutch and French with [next-intl](https://next-intl.dev), set up *without* i18n routing:

* URLs carry no locale prefix. `src/i18n/request.ts` reads the `NEXT_LOCALE` cookie and falls back to the browser's `Accept-Language`, then to English. The auth proxy doesn't take part, so its redirects are unchanged.
* The globe button in the navbar (and a compact one in the footer) opens a dialog listing the languages in their own names. Picking one calls a server action that sets the cookie for a year, then refreshes the route.
* Strings live in `frontend/messages/{en,nl,fr}.json`, grouped by feature namespace (`common`, `nav`, `search`, `apartment`, `checkout`, `auth`, `validation`, `bookings`, `admin`, `settings`, `errors`, …). Counts use ICU plurals (`{count, plural, one {# night} other {# nights}}`).
* Server components use `getTranslations`/`getLocale` from `next-intl/server`; client components and non-async server components use `useTranslations`/`useLocale`. zod schemas are factories that take the `validation` translator.
* Dates use date-fns locales (`enUS`, `nl`, `fr`) through `src/lib/dates.ts`, and the calendar uses react-day-picker's matching locales (month names, Monday week start for nl/fr). Prices and numbers use `Intl.NumberFormat` with the active locale through `src/lib/format.ts`, and keep the currency the API returns.
* API error messages are shown as the server returns them. Only the frontend's own fallbacks (network down, bare status codes) are translated, via `ApiError.messageKey` and `useApiErrorMessage()`.

> [!IMPORTANT]
> Every new string must be added to **all three** locale files with the same key. `npm run lint` runs `scripts/check-messages.mjs`, which fails on missing, extra or empty keys and on mismatched ICU arguments. `npm run typecheck` fails on unknown keys, because messages are typed from `en.json`. The [frontend README](../frontend/README.md#localization) has the step-by-step guide.

## Design tokens

Colours, radii and fonts are CSS variables in `src/app/globals.css`, defined for `:root` and `.dark` in the OKLCH colour space. The primary colour is a pine green. To re-theme the app, change the variables; components only use semantic classes like `bg-primary` and `text-muted-foreground`.

## Adding a feature

1. Add types to `src/types/api.ts`, matching the backend's `Lodge.Contracts`.
2. Add endpoint functions in `src/features/<feature>/api/`.
3. Wrap them in query or mutation hooks in `hooks/`, with keys from `lib/query-keys.ts`.
4. Build UI in `features/<feature>/components/`, then compose it in a route under `app/`.
5. Add every new string to `messages/en.json`, `nl.json` and `fr.json` (see [Localization](#localization)).
6. Run `npm run check`.
