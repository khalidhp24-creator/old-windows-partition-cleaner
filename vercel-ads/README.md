# Old Windows Partition Cleaner — Vercel Ad Redirect App

Lightweight, zero-dependency Vercel redirect service (`302 Found`, `Cache-Control: no-store`) powering the static sponsor banner inside **Old Windows Partition Cleaner** and on the GitHub Pages site.

## Endpoints
- `/go/banner` — Active featured sponsor banner destination (default: `https://antigravity.google`)
- `/go/antigravity` — Direct Google Antigravity redirect
- `/go/sponsor` — Sponsor inquiry section on GitHub Pages
- `/go/download` — Latest GitHub Release
- `/go/github` — GitHub repository
- `/config` — JSON describing the active sponsor campaign

## Swapping the Active Ad Without Rebuilding the `.exe`
1. Open the Vercel project's **Settings -> Environment Variables**.
2. Set `BANNER_URL` (and optionally `SPONSOR_URL`) for **Production**.
3. Redeploy (or promote) the deployment. Every installed desktop binary pointing to `/go/banner` immediately redirects to the new destination.
