<script lang="ts">
	import type { Snippet } from 'svelte';
	import type { TestUser } from '@vnti/ui/login-shell.svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import FlagRibbon from '@vnti/ui/flag-ribbon.svelte';

	/**
	 * Frame of the signed-out forms (ADR-096, design A of 30 December 2026): the colour of the country that keeps the profile
	 * with the page's title, and the form on a plain sheet under the flag's stripes; beside each other on wide screens. In
	 * local development only, a list of test users fills the form when clicked; the server decides whether it is sent.
	 */
	let {
		brand,
		title,
		lead,
		leadLong = lead,
		changeCountry,
		testUsers = [],
		testUsersTitle,
		testUsersHint,
		tools,
		children
	}: {
		brand: string;
		title: string;
		/** One line under the title on phones, and its longer form on wide screens. */
		lead?: string;
		leadLong?: string;
		/** The way to another country's sign-in or registration, where the page offers it. */
		changeCountry?: { href: string; label: string } | null;
		testUsers?: TestUser[];
		testUsersTitle: string;
		testUsersHint: string;
		/** Language, theme and the public pages, under the form. */
		tools: Snippet;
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

<div class="flex min-h-screen flex-col bg-card lg:grid lg:grid-cols-[1fr_1fr]">
	<header class="country relative overflow-hidden px-6 pt-8 pb-12 text-white lg:flex lg:flex-col lg:justify-between lg:gap-10 lg:p-12">
		<!-- The VNTI mark, large and faint. -->
		<svg viewBox="0 0 512 512" aria-hidden="true" class="pointer-events-none absolute -end-16 -top-10 size-80 opacity-15 lg:-end-32 lg:top-auto lg:-bottom-28 lg:size-[40rem]">
			<ellipse cx="256" cy="262" rx="186" ry="86" fill="none" stroke="#fff" stroke-width="14" transform="rotate(-24 256 262)" />
			<path d="M146 180 L246 356 L374 146" fill="none" stroke="#fff" stroke-width="56" stroke-linecap="round" stroke-linejoin="round" />
			<circle cx="414" cy="150" r="26" fill="#FBBF24" />
		</svg>
		<div class="relative flex items-center justify-between gap-3">
			<a href="/" class="flex min-w-0 items-center gap-3 text-lg font-semibold"><BrandMark class="size-10" /><span class="truncate">{brand}</span></a>
			{#if changeCountry}<a href={changeCountry.href} class="inline-flex min-h-10 shrink-0 items-center rounded-full border border-white/80 px-4 text-sm font-semibold transition-colors hover:bg-white/15">{changeCountry.label}</a>{/if}
		</div>
		<div class="relative mt-6 lg:mt-0 lg:max-w-lg">
			<h1 class="text-3xl font-semibold tracking-tight text-pretty lg:text-5xl">{title}</h1>
			{#if lead}<p class="mt-1.5 text-sm text-pretty lg:hidden">{lead}</p>{/if}
			{#if leadLong}<p class="mt-3 hidden text-lg text-pretty lg:block">{leadLong}</p>{/if}
		</div>
	</header>
	<div class="relative z-10 -mt-6 flex flex-1 flex-col overflow-hidden rounded-t-3xl bg-card lg:mt-0 lg:rounded-none">
		<FlagRibbon class="h-1 shrink-0" />
		<main class="mx-auto flex w-full max-w-md flex-1 flex-col justify-start gap-5 px-6 pt-5 pb-6 lg:justify-center lg:py-10">
			<div class="animate-enter">{@render children()}</div>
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
		</main>
		<footer class="mx-auto flex w-full max-w-md flex-wrap items-center justify-center gap-1 px-6 pb-5">{@render tools()}</footer>
	</div>
</div>

<style>
	/* Set by brandingStyle: the country's own colour, dark enough for white text. */
	.country {
		background: var(--aurora-a);
	}
</style>
