<div align="center">

# 🏡 Lodge

**A full-stack vacation rental platform: browse unique stays, pick your dates, see the full price and book.**

Built with **ASP.NET Core 11** (Clean Architecture + CQRS) and **Next.js 16** (React 19).

[![CI/CD](https://github.com/HilthonTT/Lodge/actions/workflows/ci.yml/badge.svg)](https://github.com/HilthonTT/Lodge/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white)
![Next.js](https://img.shields.io/badge/Next.js-16-000000?logo=nextdotjs&logoColor=white)
![React](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-4-06B6D4?logo=tailwindcss&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-18-4169E1?logo=postgresql&logoColor=white)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

<img src="docs/images/booking-flow.gif" alt="Picking dates and reserving an apartment" width="900" />

</div>

<details>
<summary><b>More screenshots</b></summary>

<img src="docs/images/search-flow.gif" alt="Searching for stays by destination" width="900" />

<img src="docs/images/dark-mode.gif" alt="Switching between light and dark theme" width="900" />

| | |
| --- | --- |
| **Apartment detail** <br/> <img src="docs/images/apartment.png" alt="Apartment detail page" /> | **Booking panel and price breakdown** <br/> <img src="docs/images/apartment-booking.png" alt="Booking panel with price breakdown" /> |
| **Search results** <br/> <img src="docs/images/search.png" alt="Search results" /> | **My bookings** <br/> <img src="docs/images/bookings.png" alt="Bookings page with status badges" /> |
| **Dark theme** <br/> <img src="docs/images/home-dark.png" alt="Home page in dark mode" /> | **Dark theme: detail** <br/> <img src="docs/images/apartment-dark.png" alt="Apartment page in dark mode" /> |
| **Sign in** <br/> <img src="docs/images/login.png" alt="Sign-in page" /> | **Sign up** <br/> <img src="docs/images/register.png" alt="Sign-up page" /> |
| **Account settings** <br/> <img src="docs/images/settings.png" alt="Settings page" /> | **Admin: manage bookings** <br/> <img src="docs/images/admin-bookings.png" alt="Admin bookings management page" /> |
| **Not found** <br/> <img src="docs/images/not-found.png" alt="404 page" /> | |

| Mobile: home | Mobile: apartment |
| --- | --- |
| <img src="docs/images/mobile-home.png" alt="Mobile home page" width="300" /> | <img src="docs/images/mobile-apartment.png" alt="Mobile apartment page" width="300" /> |

</details>

## Features

- **Guests:** search and filters, availability calendar, clear price breakdown, instant or request-to-book stays, experiences, wishlists, reviews, and cancellations with refunds.
- **Hosts:** listings, calendar and prices, booking requests, payouts, and Superhost status.
- **Everyone:** real-time messages and notifications, two-factor and social sign-in, light and dark themes, and English, Dutch and French.
- **Admins:** manage every booking and listing.

## Quick start

You only need [Docker](https://www.docker.com/):

```bash
git clone https://github.com/HilthonTT/Lodge.git
cd Lodge
docker compose up -d --build
```

Open **<http://localhost:3000>** and sign in with a demo account:

| E-mail | Password | Role |
| --- | --- | --- |
| `demo@lodge.dev` | `Demo123!` | Guest |
| `host@lodge.dev` | `Host123!` | Host |
| `admin@lodge.dev` | `Admin123!` | Admin |

Payments are simulated unless you add [Stripe keys](docs/development.md#payments). The [development guide](docs/development.md) lists the other local URLs (API docs, logs, e-mails, jobs) and explains how to run from source.

## Tech stack

| Area | Technologies |
| --- | --- |
| **Backend** | .NET 11 minimal APIs, EF Core 11, Dapper, MediatR, FluentValidation, SignalR, Hangfire, YARP gateway |
| **Frontend** | Next.js 16, React 19, TypeScript, Tailwind CSS 4, Radix UI, TanStack Query, next-intl |
| **Infrastructure** | PostgreSQL 18, Redis 8, RabbitMQ 4, Azure Blob Storage, Stripe, Serilog + Seq |
| **Testing** | xunit v3, Testcontainers, NSubstitute, NetArchTest |

The backend is in `backend/`, the web app in `frontend/`, and the guides in `docs/`.

## Documentation

- [Architecture](docs/architecture.md): layers, request pipeline, outbox, booking and payment flows
- [API reference](docs/api.md): endpoints, authentication, errors
- [Development guide](docs/development.md): setup, configuration, migrations, tests, troubleshooting
- [Frontend](docs/frontend.md): structure, data flow, localization
- [CI/CD](docs/ci-cd.md): pipeline, container images, Dependabot

## Contributing

Create a branch, run the checks below, and open a pull request.

```bash
dotnet build Lodge.slnx -warnaserror && dotnet test Lodge.slnx
cd frontend && npm run check
```

## License

[MIT](LICENSE) © 2024 Timothy
