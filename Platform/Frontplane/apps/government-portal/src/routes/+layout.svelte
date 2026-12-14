<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const role = $derived(data.account?.role);
	const supervisor = $derived(role === 'supervisor');
	const admin = $derived(role === 'country-admin');
</script>

<svelte:head>
	<link rel="icon" href={favicon} />
	<title>VNTI {data.country} officer portal</title>
</svelte:head>

<div class="min-h-screen bg-muted/40">
	<header class="border-b bg-background">
		<div class="mx-auto flex max-w-6xl items-center justify-between px-4 py-3">
			<a href="/" class="flex items-center gap-2 font-semibold tracking-tight">
				VNTI <Badge variant="outline">Destination {data.country}</Badge>
			</a>
			<nav class="flex items-center gap-1 text-sm">
				{#if data.account}
					{#if !admin}
						<Button variant="ghost" size="sm" href="/applications">Applications</Button>
						<Button variant="ghost" size="sm" href="/movements">Movements</Button>
					{/if}
					{#if supervisor}
						<Button variant="ghost" size="sm" href="/cross-border">Country requests</Button>
						<Button variant="ghost" size="sm" href="/authorisations">Authorisations</Button>
					{/if}
					{#if admin}
						<Button variant="ghost" size="sm" href="/users">Staff</Button>
					{/if}
					{#if supervisor || admin}
						<Button variant="ghost" size="sm" href="/dashboard">Dashboard</Button>
						<Button variant="ghost" size="sm" href="/products">Products</Button>
						<Button variant="ghost" size="sm" href="/verifiers">Verifiers</Button>
						<Button variant="ghost" size="sm" href="/audit">Audit</Button>
					{/if}
					<span class="px-2 text-xs text-muted-foreground">{data.account.displayName} ({data.account.role})</span>
					<form method="POST" action="/logout"><Button type="submit" variant="outline" size="sm">Sign out</Button></form>
				{/if}
			</nav>
		</div>
	</header>
	<main class="mx-auto max-w-6xl px-4 py-8">{@render children()}</main>
	<footer class="mx-auto max-w-6xl px-4 pb-8 text-xs text-muted-foreground">
		Pilot environment with synthetic data. Findings support the officer; the decision is the destination's under its own law. Every case view is audited.
	</footer>
</div>
