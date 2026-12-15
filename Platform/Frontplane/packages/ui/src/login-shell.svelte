<script lang="ts" module>
	export interface TestUser {
		name: string;
		email: string;
		password: string;
		role: string;
	}
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';

	/**
	 * Sign-in frame after the AMAN sign-in page (ADR-024): a light sky with a soft glow, a frosted card,
	 * and, in local development only, a list of test users that fills the form when clicked. The server
	 * decides whether testUsers is set; production never sends it.
	 */
	let {
		brand,
		tagline,
		badge,
		testUsers = [],
		testUsersTitle = 'Test users',
		testUsersHint = 'Local development only. Click to fill the form.',
		children,
		header
	}: {
		brand: string;
		tagline?: string;
		badge?: string;
		testUsers?: TestUser[];
		testUsersTitle?: string;
		testUsersHint?: string;
		children: Snippet;
		header?: Snippet;
	} = $props();

	function fill(user: TestUser) {
		const email = document.querySelector<HTMLInputElement>('input[name="email"]');
		const password = document.querySelector<HTMLInputElement>('input[name="password"]');
		if (email) email.value = user.email;
		if (password) password.value = user.password;
		password?.focus();
	}
</script>

<div class="relative min-h-screen overflow-hidden bg-login-sky">
	<div aria-hidden="true" class="pointer-events-none absolute inset-0 bg-[radial-gradient(60rem_40rem_at_20%_10%,rgb(255_255_255/0.85),transparent_60%),radial-gradient(50rem_35rem_at_90%_90%,rgb(37_99_235/0.18),transparent_60%)]"></div>
	<div class="relative z-10 flex items-center justify-end gap-1 px-4 py-3 text-sm">{@render header?.()}</div>
	<div class="relative z-10 mx-auto grid max-w-6xl items-center gap-10 px-4 pb-16 lg:min-h-[80vh] lg:grid-cols-[1fr_28rem]">
		<div class="hidden lg:block">
			<span class="inline-flex items-center gap-2 rounded-full border border-primary/20 bg-primary/10 px-3 py-1 text-[11px] font-semibold tracking-[0.2em] text-primary">VNTI</span>
			<h1 class="mt-5 text-4xl font-semibold tracking-tight text-brand-navy">{brand}</h1>
			{#if tagline}<p class="mt-3 max-w-md text-base text-muted-foreground">{tagline}</p>{/if}
		</div>
		<div class="grid gap-4">
			<div class="rounded-3xl border border-white/70 bg-white/60 p-8 shadow-[0_24px_70px_-24px_rgb(37_99_235/0.45)] backdrop-blur-xl backdrop-saturate-150">
				<div class="mb-6 flex items-center justify-between gap-3">
					<span class="inline-flex items-center gap-1.5 rounded-full border border-primary/20 bg-primary/10 px-2.5 py-1 text-[11px] font-semibold tracking-[0.2em] text-primary">VNTI</span>
					{#if badge}<span class="rounded-full border bg-white/70 px-2.5 py-1 text-xs font-medium text-muted-foreground">{badge}</span>{/if}
				</div>
				{@render children()}
			</div>
			{#if testUsers.length}
				<section aria-label={testUsersTitle} class="overflow-hidden rounded-2xl border border-dashed border-primary/30 bg-white/70 backdrop-blur">
					<div class="border-b px-4 py-3">
						<p class="text-sm font-semibold">{testUsersTitle} <span class="ms-1 rounded-full bg-muted px-2 py-0.5 text-xs font-normal text-muted-foreground">{testUsers.length}</span></p>
						<p class="text-xs text-muted-foreground">{testUsersHint}</p>
					</div>
					<div class="max-h-64 overflow-y-auto">
						{#each testUsers as user (user.email)}
							<button type="button" onclick={() => fill(user)} class="flex w-full items-center justify-between gap-2 border-b px-4 py-2.5 text-start transition-colors last:border-b-0 hover:bg-muted/60 focus:bg-muted/60 focus:outline-none">
								<span class="min-w-0">
									<span class="block truncate text-sm font-medium">{user.name}</span>
									<span class="block truncate text-xs text-muted-foreground" dir="ltr">{user.email}</span>
								</span>
								<span class="shrink-0 rounded-full bg-info-subtle px-2 py-0.5 text-[11px] font-medium text-info">{user.role}</span>
							</button>
						{/each}
					</div>
				</section>
			{/if}
		</div>
	</div>
</div>
