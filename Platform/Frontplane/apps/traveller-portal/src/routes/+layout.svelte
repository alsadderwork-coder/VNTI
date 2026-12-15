<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import { page } from '$app/state';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { i18n } from '#lib/i18n.js';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const { t } = $derived(i18n(data.locale));
	const next = $derived(page.url.pathname + page.url.search);
</script>

<svelte:head>
	<link rel="icon" href={favicon} />
	<title>{t('app.title')}</title>
</svelte:head>

<div class="min-h-screen bg-muted/40">
	<header class="border-b bg-background print:hidden">
		<div class="mx-auto flex max-w-5xl flex-wrap items-center justify-between gap-2 px-4 py-3">
			<a href="/" class="font-semibold tracking-tight">VNTI <span class="font-normal text-muted-foreground">{t('app.brand')}</span></a>
			<nav class="flex flex-wrap items-center gap-1 text-sm" aria-label="Main">
				{#if data.account}
					<Button variant="ghost" size="sm" href="/profile">{t('nav.profile')}</Button>
					<Button variant="ghost" size="sm" href="/apply">{t('nav.apply')}</Button>
					<Button variant="ghost" size="sm" href="/applications">{t('nav.applications')}</Button>
					<Button variant="ghost" size="sm" href="/card">{t('nav.card')}</Button>
					<Button variant="ghost" size="sm" href="/data">{t('nav.data')}</Button>
					<form method="POST" action="/logout"><Button type="submit" variant="outline" size="sm">{t('nav.signOut')}</Button></form>
				{:else}
					<Button variant="ghost" size="sm" href="/login">{t('nav.signIn')}</Button>
					<Button size="sm" href="/register">{t('nav.register')}</Button>
				{/if}
				<span class="sr-only">{t('nav.language')}</span>
				{#each locales.filter((l) => l !== data.locale) as l (l)}
					<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(next)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
				{/each}
			</nav>
		</div>
	</header>
	<main class="mx-auto max-w-5xl px-4 py-8">{@render children()}</main>
	<footer class="mx-auto max-w-5xl px-4 pb-8 text-xs text-muted-foreground print:hidden">{t('app.footer')}</footer>
</div>
