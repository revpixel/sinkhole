import { cloudflare } from "@cloudflare/vite-plugin";
import { resolve } from "node:path";
import { defineConfig } from "vite";
import { fillPage } from "./src/site.ts";

export default defineConfig({
	plugins: [
		cloudflare(),
		{ name: "sinkhole-site-slots", transformIndexHtml: { order: "pre", handler: (html) => fillPage(html) } },
	],
	environments: {
		// The pages are static assets; only the browser build gets them as entry points.
		client: {
			build: {
				// Never inline assets as data: URLs; the CSP only allows files from this site.
				assetsInlineLimit: 0,
				rollupOptions: {
					input: {
						home: resolve(import.meta.dirname, "index.html"),
						privacy: resolve(import.meta.dirname, "privacy/index.html"),
						help: resolve(import.meta.dirname, "help/index.html"),
						notFound: resolve(import.meta.dirname, "404.html"),
					},
				},
			},
		},
	},
});
