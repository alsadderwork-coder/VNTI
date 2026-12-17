<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { TestUser } from '@vnti/ui/login-shell.svelte';

	/**
	 * Frame of the signed-out forms of the traveller portal (ADR-054): the aurora panel with the headline and a
	 * picture on one side, the form on a calm canvas on the other. In local development only, a list of test users
	 * fills the form when clicked; the server decides whether it is sent.
	 */
	let {
		headline,
		lead,
		testUsers = [],
		testUsersTitle,
		testUsersHint,
		header,
		art,
		children
	}: {
		headline: string;
		lead?: string;
		testUsers?: TestUser[];
		testUsersTitle: string;
		testUsersHint: string;
		header: Snippet;
		art?: Snippet;
		children: Snippet;
	} = $props();

	function fill(user: TestUser) {
		const email = document.querySelector<HTMLInputElement>('input[name="email"]');
		const password = document.querySelector<HTMLInputElement>('input[name="password"]');
		if (email) email.value = user.email;
		if (password) password.value = user.password;
		password?.focus();
	}
</script>

<div class="min-h-screen bg-background px-3 pt-3 sm:px-4">
	{@render header()}
	<div class="mx-auto grid max-w-7xl gap-4 py-4 lg:min-h-[calc(100vh-6.5rem)] lg:grid-cols-[1.1fr_1fr] lg:py-5">
		<aside class="brand-panel aurora flex flex-col justify-between gap-8 rounded-[2rem] p-6 sm:p-10 max-lg:order-2 lg:p-12">
			<div>
				<p class="display text-[clamp(2rem,1.2rem+2.6vw,3.5rem)] whitespace-pre-line"><span class="text-glow">{headline}</span></p>
				{#if lead}<p class="mt-5 max-w-[34em] text-pretty text-muted-foreground">{lead}</p>{/if}
			</div>
			{#if art}<div class="max-lg:hidden">{@render art()}</div>{/if}
		</aside>
		<main class="flex items-center justify-center py-6 lg:py-10">
			<div class="grid w-full max-w-md gap-8 animate-enter">
				<div class="rounded-[1.75rem] border bg-card p-6 shadow-float sm:p-8">{@render children()}</div>
				{#if testUsers.length}
					<section aria-label={testUsersTitle} class="overflow-hidden rounded-2xl border border-dashed border-primary/40 bg-card">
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
									<span class="shrink-0 rounded-full bg-info-subtle px-2 py-0.5 text-[11px] font-medium text-info">{user.role}</span>
								</button>
							{/each}
						</div>
					</section>
				{/if}
			</div>
		</main>
	</div>
</div>
