# Old Windows Partition Cleaner — Vercel Web, Sponsor Form & Ad Redirect App

Hosts the live **Product Landing Page** (`/`), **Sponsor Welcome & Request Form** (`/sponsor`), **About Page** (`/about`), **Redirect Hub** (`/hub`), dynamic banner config (`/config`), sponsor request endpoint (`/api/sponsor-request`), and zero-tracking 302 redirects (`/go/:slot`).

## Endpoints
- `/` — Product Landing Page (with dynamic featured sponsor banner)
- `/sponsor` — Sponsor Welcome Page with live banner preview & request submission form
- `/about` — About, 4-Tab Features & Safety Architecture page
- `/hub` — Redirect routes table & diagnostics
- `/go/banner` — Active featured sponsor banner redirect (`302 Found`, `Cache-Control: no-store`)
- `/go/antigravity` — Direct Google Antigravity redirect
- `/go/sponsor` — Redirects to `/sponsor`
- `/go/about` — Redirects to `/about`
- `/go/download` — Latest GitHub Release
- `/config` — JSON describing the active sponsor banner
- `/api/sponsor-request` — `POST` endpoint validating and logging sponsor inquiries (`sponsor_request`)

## How to Change Sponsored Area Contents Anytime (No Code Edits Needed for Web & Redirects)
1. Open **Vercel Dashboard -> `oldwincleaner-ads` -> Settings -> Environment Variables**.
2. Add or edit any of these Production variables:
   - `BANNER_URL` — Destination URL when clicking the banner (default: `https://antigravity.google`)
   - `BANNER_SPONSOR` — Sponsor name (default: `Google Antigravity`)
   - `BANNER_BADGE` — Pill text (default: `FEATURED SPONSOR`)
   - `BANNER_EMBLEM` — 1–3 char emblem letter (default: `A`)
   - `BANNER_TITLE` — Headline (default: `Google Antigravity — The Agentic AI IDE`)
   - `BANNER_SUBTITLE` — Subtitle line
   - `BANNER_CTA` — Button label (default: `Try Antigravity →`)
   - `BANNER_COLOR_1` / `BANNER_COLOR_2` — CTA button hex colors (defaults: `#4f46e5` / `#0ea5e9`)
   - `WEBHOOK_URL` *(optional)* — Discord/Slack/Zapier webhook URL to receive instant notifications when someone submits `/sponsor`
3. Click **Redeploy** on the latest Production deployment. Both the web pages (via `/config`) and `/go/banner` update immediately.
