# SINKHOLE website

**hole.cyberdynenetwork.com**: overview, help (the app's Help button opens it) and the privacy policy the Microsoft Store
listing links to. Static pages in the Cyberdyne Network design: no JavaScript, no cookies, no analytics, nothing from other
sites. Hosted as a Cloudflare Worker with static assets.

- `src/site.ts` has what changes: `STORE_URL` (null shows "Coming soon") and `SOURCE_URL` (null leaves the GitHub links out).
- The privacy page is made from `PRIVACY.md` in the root of the repository. Keep that in step with the app.

Needs Node.js 22.18 or later.

```bash
npm install
npm run dev
npm test
npm run deploy
```
