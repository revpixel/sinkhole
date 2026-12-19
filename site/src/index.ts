// hole.cyberdynenetwork.com is entirely static. Assets (including 404.html) answer every
// request before this Worker runs; this handler only exists because a Worker needs an entrypoint.
export interface Env {
	ASSETS: Fetcher;
}

export default {
	async fetch(request, env) {
		return env.ASSETS.fetch(request);
	},
} satisfies ExportedHandler<Env>;
