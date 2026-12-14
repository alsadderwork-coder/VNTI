<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button from '@vnti/ui/button.svelte';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
</script>

<svelte:head>
	<link rel="icon" href={favicon} />
	<title>VNTI Traveller</title>
</svelte:head>

<div class="min-h-screen bg-muted/40">
	<header class="border-b bg-background">
		<div class="mx-auto flex max-w-5xl items-center justify-between px-4 py-3">
			<a href="/" class="font-semibold tracking-tight">VNTI <span class="text-muted-foreground font-normal">Traveller pre-clearance</span></a>
			<nav class="flex items-center gap-1 text-sm">
				{#if data.account}
					<Button variant="ghost" size="sm" href="/profile">Profile</Button>
					<Button variant="ghost" size="sm" href="/apply">Apply</Button>
					<Button variant="ghost" size="sm" href="/applications">Applications</Button>
					<Button variant="ghost" size="sm" href="/data">Your data</Button>
					<form method="POST" action="/logout"><Button type="submit" variant="outline" size="sm">Sign out</Button></form>
				{:else}
					<Button variant="ghost" size="sm" href="/login">Sign in</Button>
					<Button size="sm" href="/register">Create account</Button>
				{/if}
			</nav>
		</div>
	</header>
	<main class="mx-auto max-w-5xl px-4 py-8">{@render children()}</main>
	<footer class="mx-auto max-w-5xl px-4 pb-8 text-xs text-muted-foreground">
		Pilot environment with synthetic data and simulated providers. Each destination decides independently under its own law; an authorisation is not a guarantee of entry.
	</footer>
</div>
