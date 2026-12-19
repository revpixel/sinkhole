import { bindings, defineConfig } from "cf/config";
import * as entrypoint from "./src/index.ts" with { type: "cf-worker" };

export default defineConfig({
	worker: {
		name: "sinkhole-site",
		compatibilityDate: "2026-11-10",
		entrypoint,
		// This subdomain only. The apex and the other subdomains are bound to their own Workers.
		domains: ["hole.cyberdynenetwork.com"],
		env: {
			ASSETS: bindings.assets(),
		},
		assets: {
			// Every page is a static file; security headers come from public/_headers.
			htmlHandling: "auto-trailing-slash",
			notFoundHandling: "404-page",
		},
	},
});
