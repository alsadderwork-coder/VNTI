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
	import BrandMark from './brand-mark.svelte';

	/**
	 * Frame of the signed-out forms (ADR-029, ADR-048): the navy panel with the mark, optional art and the country's
	 * wording beside the form, and, in local development only, a list of test users that fills the form when
	 * clicked. The server decides whether testUsers is set; production never sends it.
	 */
	let {
		brand,
		tagline,
		badge,
		testUsers = [],
		testUsersTitle = 'Test users',
		testUsersHint = 'Local development only. Click to fill the form.',
		children,
		header,
		art
	}: {
		brand: string;
		tagline?: string;
		badge?: string;
		testUsers?: TestUser[];
		testUsersTitle?: string;
		testUsersHint?: string;
		children: Snippet;
		header?: Snippet;
		/** Picture in the panel, shown from lg. */
		art?: Snippet;
	} = $props();

	function fill(user: TestUser) {
		const email = document.querySelector<HTMLInputElement>('input[name="email"]');
		const password = document.querySelector<HTMLInputElement>('input[name="password"]');
		if (email) email.value = user.email;
		if (password) password.value = user.password;
		password?.focus();
	}
</script>

<div class="grid min-h-screen bg-background lg:grid-cols-[1.15fr_1fr] lg:gap-4 lg:p-4">
	<aside class="brand-panel m-3 mb-0 flex flex-col justify-between gap-6 rounded-panel p-5 sm:p-8 lg:m-0 lg:p-11">
		<div class="flex items-center gap-3 leading-tight">
			<BrandMark />
			<span class="grid min-w-0">
				<span class="font-semibold tracking-tight">VNTI</span>
				{#if badge}<span class="text-[0.8125rem] text-muted-foreground">{badge}</span>{/if}
			</span>
		</div>
		{#if art}<div class="hidden lg:block">{@render art()}</div>{/if}
		<div>
			<p class="text-2xl leading-tight font-medium tracking-tight text-balance whitespace-pre-line sm:text-3xl lg:text-[2.5rem] lg:leading-[1.2]">{brand}</p>
			{#if tagline}<p class="mt-3 hidden max-w-[34em] text-pretty text-muted-foreground sm:block">{tagline}</p>{/if}
		</div>
	</aside>
	<div class="flex min-w-0 flex-col">
		<div class="flex flex-wrap items-center justify-end gap-1 px-4 py-3 text-sm">{@render header?.()}</div>
		<main class="m-auto grid w-full max-w-md gap-8 px-4 pt-4 pb-12 sm:px-6">
			<div>{@render children()}</div>
			{#if testUsers.length}
				<section aria-label={testUsersTitle} class="overflow-hidden rounded-xl border border-dashed border-primary/40 bg-card">
					<div class="border-b px-4 py-3">
						<p class="text-sm font-semibold">{testUsersTitle} <span class="ms-1 rounded-full bg-muted px-2 py-0.5 text-xs font-normal text-muted-foreground">{testUsers.length}</span></p>
						<p class="text-xs text-muted-foreground">{testUsersHint}</p>
					</div>
					<div class="max-h-64 overflow-y-auto">
						{#each testUsers as user (user.email)}
							<button type="button" onclick={() => fill(user)} class="flex w-full items-center justify-between gap-2 border-b px-4 py-2.5 text-start transition-colors last:border-b-0 hover:bg-muted/60 focus:bg-muted/60 focus:outline-none">
								<span class="min-w-0">
									<span class="block truncate text-sm font-medium">{user.name}</span>
									<span class="block truncate text-xs text-muted-foreground"><bdi dir="ltr">{user.email}</bdi></span>
								</span>
								<span class="shrink-0 rounded-md bg-info-subtle px-2 py-0.5 text-[11px] font-medium text-info">{user.role}</span>
							</button>
						{/each}
					</div>
				</section>
			{/if}
		</main>
	</div>
</div>
