import { strict as assert } from "node:assert";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import { fillPage, STORE_URL, storeButton } from "../src/site.ts";

const pages: Record<string, string | null> = { "index.html": "/", "help/index.html": "/help/", "privacy/index.html": "/privacy/", "404.html": null };
const read = (p: string) => readFileSync(new URL(`../${p}`, import.meta.url), "utf8");

test("the Store button says Coming soon without a listing, and links to it with one", () => {
	assert.match(storeButton(null), /Coming soon/);
	assert.doesNotMatch(storeButton(null), /href=/);
	assert.match(storeButton("https://apps.microsoft.com/detail/X"), /href="https:\/\/apps\.microsoft\.com\/detail\/X"/);
	assert.ok(STORE_URL === null || /^https:\/\/apps\.microsoft\.com\/detail\/\w+$/.test(STORE_URL));
});

test("the issue links open templates that exist", () => {
	for (const p of ["index.html", "help/index.html"]) {
		const forms = [...fillPage(read(p)).matchAll(/sinkhole\/issues\/new\?template=([\w.]+)"/g)].map((m) => m[1]!);
		assert.deepEqual(forms, ["bug_report.yml", "feature_request.yml"], p);
		for (const f of forms) assert.ok(read(`../.github/ISSUE_TEMPLATE/${f}`));
	}
});

for (const [p, href] of Object.entries(pages)) {
	test(`${p}: filled in, in-page links work, right page marked, nothing from elsewhere`, () => {
		const html = fillPage(read(p));
		assert.doesNotMatch(html, /<!--(store|source|privacy|header|footer)|%SOURCE_URL%|undefined/);
		for (const [, id] of html.matchAll(/href="#([^"]+)"/g)) assert.ok(html.includes(`id="${id}"`), `#${id}`);
		const marked = [...html.matchAll(/href="([^"]+)" aria-current="page"/g)].map((m) => m[1]);
		assert.deepEqual(marked, href ? [href] : []);
		assert.doesNotMatch(html, /<script|<style|style="|src="https?:/i);
		assert.equal([...html.matchAll(/<h1/g)].length, 1);
		assert.match(html, /not affiliated with or endorsed by Pi-hole/);
	});
}

test("the privacy page is PRIVACY.md", () => {
	const html = fillPage(read("privacy/index.html"));
	for (const topic of ["In short", "What SINKHOLE handles", "Network", "Microsoft Store", "Our website", "Removing your data", "Contact"]) assert.ok(html.includes(topic), topic);
	assert.match(html, /LAST UPDATED \d+ [A-Z]+ \d{4}/);
	assert.match(html, /<div class="table-wrap"><table>/);
});

test("the app links to pages that exist", () => {
	const links = readFileSync(new URL("../../src/Sinkhole.App/Links.cs", import.meta.url), "utf8");
	const own = [...links.matchAll(/https:\/\/hole\.cyberdynenetwork\.com(\/[^"]*)"/g)].map((m) => m[1]);
	assert.deepEqual(own, ["/help/", "/privacy/"]);
});
