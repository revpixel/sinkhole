// Site-wide settings, and the parts every page shares. vite.config.ts fills them in at build time.
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { marked } from "marked";

/** The Microsoft Store listing, such as https://apps.microsoft.com/detail/<Store ID>. null shows "Coming soon". */
export const STORE_URL: string | null = null;

/** The public repository. null leaves its links out: set it once the repository is public. */
export const SOURCE_URL: string | null = "https://github.com/revpixel/sinkhole";

/** Where people reach the publisher, for support and privacy questions. */
export const CONTACT_EMAIL = "support@cyberdynenetwork.com";

const bag = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 8h16l-1.2 12H5.2L4 8z" /><path d="M9 8V6.5a3 3 0 0 1 6 0V8" /></svg>';
const mark = '<svg class="mark" viewBox="0 0 32 32" aria-hidden="true"><defs><linearGradient id="mk" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#38bdf8" /><stop offset="1" stop-color="#a78bfa" /></linearGradient></defs><path d="M16 2.5l11.7 6.75v13.5L16 29.5 4.3 22.75V9.25z" fill="none" stroke="url(#mk)" stroke-width="2" stroke-linejoin="round" /><circle cx="16" cy="16" r="3.2" fill="url(#mk)" /><path d="M16 12.8V7M18.8 17.6l5 2.9M13.2 17.6l-5 2.9" stroke="url(#mk)" stroke-width="1.8" stroke-linecap="round" /></svg>';
const pages = [["/", "Overview"], ["/help/", "Help"], ["/privacy/", "Privacy"]] as const;

export function storeButton(url: string | null): string {
	return url
		? `<a class="btn store primary" href="${url}">${bag}<span>Get it from Microsoft <small>Microsoft Store · free</small></span></a>`
		: `<span class="btn store pending" role="note" aria-label="Microsoft Store listing coming soon">${bag}<span>Microsoft Store <small>Coming soon</small></span></span>`;
}

function header(page: string): string {
	const here = page.replaceAll("/", "");
	const nav = pages.map(([href, name]) => `<a href="${href}"${href === page ? ' aria-current="page"' : ""}>${name}</a>`).join("");
	const crumb = here
		? `<a href="/">sinkhole</a><span class="sep">/</span><span class="here" aria-current="page">${here}</span>`
		: '<span class="here" aria-current="page">sinkhole</span>';
	return `<a class="skip" href="#main">Skip to content</a>
			<header class="top">
				<a class="home" href="https://cyberdynenetwork.com/" aria-label="Cyberdyne Network home">${mark}</a>
				<nav class="crumbs" aria-label="Breadcrumb"><a href="https://cyberdynenetwork.com/">cyberdynenetwork.com</a><span class="sep">/</span><span>systems</span><span class="sep">/</span>${crumb}</nav>
				<nav class="top-nav" aria-label="SINKHOLE">${nav}</nav>
			</header>`;
}

function footer(store: string | null, source: string | null): string {
	const extra = (store ? `<a href="${store}">Microsoft Store</a>` : "") + (source ? `<a href="${source}">Source</a>` : "");
	return `<footer class="foot">
				<nav class="foot-links" aria-label="Footer"><a href="https://cyberdynenetwork.com/">Cyberdyne Network</a>${extra}<a href="/help/">Help</a><a href="/privacy/">Privacy</a><a href="mailto:${CONTACT_EMAIL}">Contact</a></nav>
				<p>SINKHOLE · © 2026 cyberdynenetwork.com</p>
				<p class="fine">Pi-hole is a registered trademark of Pi-hole LLC. SINKHOLE is an independent app, not affiliated with or endorsed by Pi-hole.</p>
			</footer>`;
}

/** PRIVACY.md in the root of the repository is the one source of the policy. */
export function privacyPolicy(): { updated: string; toc: string; body: string } {
	const text = readFileSync(join(import.meta.dirname, "../../PRIVACY.md"), "utf8").replaceAll("\r\n", "\n");
	const date = /^_Last updated: (.+)_$/m.exec(text);
	if (!date) throw new Error("PRIVACY.md has no date.");
	const [intro = "", ...parts] = text.slice(date.index + date[0].length).split(/^## /m);
	const render = (md: string) =>
		(marked.parse(md, { async: false }) as string).replaceAll("<table>", '<div class="table-wrap"><table>').replaceAll("</table>", "</table></div>");
	const sections = [`In short\n${intro}`, ...parts].map((part) => {
		const title = part.slice(0, part.indexOf("\n")).trim();
		return { title, id: title.toLowerCase().replaceAll(/[^a-z]+/g, "-"), html: render(part.slice(part.indexOf("\n"))) };
	});
	return {
		updated: date[1]!.toUpperCase(),
		toc: sections.map((s) => `<li><a href="#${s.id}">${s.title}</a></li>`).join("\n"),
		body: sections
			.map((s) => `<section id="${s.id}" aria-labelledby="${s.id}-h"><h2 id="${s.id}-h"><span class="path">/</span>${s.title}<span class="rule" aria-hidden="true"></span></h2>\n${s.html}</section>`)
			.join("\n"),
	};
}

/** Fills every slot in a page. Unknown ones are left alone so the tests can catch them. */
export function fillPage(html: string, store: string | null = STORE_URL, source: string | null = SOURCE_URL): string {
	const policy = html.includes("<!--privacy:") ? privacyPolicy() : null;
	return html
		.replace(/<!--header:(.+?)-->/, (_, page: string) => header(page))
		.replace("<!--footer-->", () => footer(store, source))
		.replace("<!--privacy:toc-->", () => policy?.toc ?? "")
		.replace("<!--privacy:body-->", () => policy?.body ?? "")
		.replace("<!--privacy:updated-->", () => policy?.updated ?? "")
		.replaceAll("<!--store:button-->", () => storeButton(store))
		.replaceAll("<!--store:link-->", () => (store ? `<a href="${store}">the Microsoft Store</a>` : "the Microsoft Store"))
		.replaceAll("<!--source:button-->", () => (source ? `<a class="btn" href="${source}">Source on GitHub</a>` : ""))
		.replaceAll("%CONTACT_EMAIL%", CONTACT_EMAIL);
}
