<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const role = $derived(data.account?.role);
	const supervisor = $derived(role === 'supervisor');
	const admin = $derived(role === 'country-admin');
	const { t } = $derived(i18n(data.locale));
	const next = $derived(page.url.pathname + page.url.search);
	/** Routes whose text is translated; the rest stay English for now (hand-over A12). */
	const translated = ['/', '/login', '/accept-invitation', '/applications'];
	const englishOnly = $derived(data.locale !== 'en' && !translated.includes(page.url.pathname));
</script>

<svelte:head>
	<link rel="icon" href={favicon} />
	<title>{t('app.title', { country: data.country })}</title>
</svelte:head>

<div class="min-h-screen bg-muted/40">
	<header class="border-b bg-background">
		<div class="mx-auto flex max-w-6xl items-center justify-between px-4 py-3">
			<a href="/" class="flex items-center gap-2 font-semibold tracking-tight">
				VNTI <Badge variant="outline">{t('app.destination', { country: data.country })}</Badge>
			</a>
			<nav class="flex items-center gap-1 text-sm">
				{#if data.account}
					{#if !admin}
						<Button variant="ghost" size="sm" href="/applications">{t('nav.applications')}</Button>
						<Button variant="ghost" size="sm" href="/movements">{t('nav.movements')}</Button>
					{/if}
					{#if supervisor}
						<Button variant="ghost" size="sm" href="/cross-border">{t('nav.crossBorder')}</Button>
						<Button variant="ghost" size="sm" href="/authorisations">{t('nav.authorisations')}</Button>
					{/if}
					{#if admin}
						<Button variant="ghost" size="sm" href="/users">{t('nav.staff')}</Button>
					{/if}
					{#if supervisor || admin}
						<Button variant="ghost" size="sm" href="/dashboard">{t('nav.dashboard')}</Button>
						<Button variant="ghost" size="sm" href="/products">{t('nav.products')}</Button>
						<Button variant="ghost" size="sm" href="/verifiers">{t('nav.verifiers')}</Button>
						<Button variant="ghost" size="sm" href="/audit">{t('nav.audit')}</Button>
					{/if}
					<span class="px-2 text-xs text-muted-foreground">{data.account.displayName} ({t(`role.${data.account.role}`)})</span>
					<form method="POST" action="/logout"><Button type="submit" variant="outline" size="sm">{t('nav.signOut')}</Button></form>
				{/if}
				<span class="sr-only">{t('nav.language')}</span>
				{#each locales.filter((l) => l !== data.locale) as l (l)}
					<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(next)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
				{/each}
			</nav>
		</div>
	</header>
	<main class="mx-auto max-w-6xl px-4 py-8">
		{#if englishOnly}<p class="mb-4 text-xs text-muted-foreground">{t('app.englishOnly')}</p>{/if}
		<div dir={englishOnly ? 'ltr' : undefined} lang={englishOnly ? 'en' : undefined}>{@render children()}</div>
	</main>
	<footer class="mx-auto max-w-6xl px-4 pb-8 text-xs text-muted-foreground">{t('app.footer')}</footer>
</div>
