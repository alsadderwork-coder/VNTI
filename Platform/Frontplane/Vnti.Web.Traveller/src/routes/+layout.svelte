<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import AppShell, { crumbsFor, viewTransition, type NavItem } from '@vnti/ui/app-shell.svelte';
	import Toaster from '@vnti/ui/toaster.svelte';
	import ThemeToggle from '@vnti/ui/theme-toggle.svelte';
	import { brandingStyle } from '@vnti/ui/branding';
	import { untrack } from 'svelte';
	import { onNavigate } from '$app/navigation';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { UserRound, SquarePen, FileText, IdCard, Database, LayoutList, Luggage } from '@lucide/svelte';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const { t, dir } = $derived(i18n(data.locale));
	let theme = $state<'light' | 'dark'>(untrack(() => (data.theme === 'dark' ? 'dark' : 'light')));
	let collapsed = $state(untrack(() => data.rail));
	const brand = $derived((data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || 'VNTI');
	const next = $derived(page.url.pathname + page.url.search);
	const items: NavItem[] = $derived([
		{ href: '/profile', label: t('nav.profile'), icon: UserRound },
		{ href: '/services', label: t('nav.services'), icon: LayoutList },
		{ href: '/apply', label: t('nav.apply'), icon: SquarePen },
		{ href: '/applications', label: t('nav.applications'), icon: FileText },
		{ href: '/trips', label: t('nav.trips'), icon: Luggage },
		{ href: '/card', label: t('nav.card'), icon: IdCard },
		{ href: '/data', label: t('nav.data'), icon: Database }
	]);
	const crumbs = $derived(crumbsFor(items, page.url.pathname, t('shell.details')));

	onNavigate((navigation) => viewTransition(navigation.complete));
</script>

<svelte:head>
	<link rel="icon" href={favicon} />
	<title>{t('app.title')}</title>
</svelte:head>

{#snippet languages()}
	<span class="sr-only">{t('nav.language')}</span>
	{#each locales.filter((l) => l !== data.locale) as l (l)}
		<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(next)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
	{/each}
{/snippet}

<Toaster {dir} {theme} />
<div style={brandingStyle(data.branding)} class="contents">
{#if data.account}
	<AppShell
		{brand}
		subtitle={t('app.brand')}
		{items}
		current={page.url.pathname}
		breadcrumbs={crumbs}
		bind:collapsed
		labels={{ search: t('shell.search'), searchEmpty: t('shell.searchEmpty'), collapse: t('shell.collapse'), expand: t('shell.expand'), openMenu: t('shell.openMenu'), closeMenu: t('shell.closeMenu') }}
		user={{ name: data.account.displayName, detail: data.account.email }}>
		{#snippet header()}
			<ThemeToggle bind:theme label={t('shell.theme')} />
			{@render languages()}
		{/snippet}
		{#snippet footer()}
			<form method="POST" action="/logout"><Button type="submit" variant="outline" size="sm" class="w-full">{t('nav.signOut')}</Button></form>
		{/snippet}
		<div class="mx-auto max-w-5xl">{@render children()}</div>
		<footer class="mx-auto mt-10 max-w-5xl text-xs text-muted-foreground print:hidden">{t('app.footer')}</footer>
	</AppShell>
{:else if page.url.pathname.startsWith('/login') || page.url.pathname.startsWith('/potential-countries')}
	{@render children()}
{:else}
	<div class="relative min-h-screen bg-login-sky">
		<div aria-hidden="true" class="pointer-events-none absolute inset-0 bg-[radial-gradient(60rem_40rem_at_20%_10%,rgb(255_255_255/0.85),transparent_60%),radial-gradient(50rem_35rem_at_90%_90%,rgb(37_99_235/0.18),transparent_60%)]"></div>
		<header class="relative z-10 mx-auto flex max-w-5xl flex-wrap items-center justify-between gap-2 px-4 py-4">
			<a href="/" class="flex items-center gap-3">
				<span class="flex size-9 items-center justify-center rounded-lg bg-brand-navy text-sm font-bold text-white">V</span>
				<span class="font-semibold tracking-tight text-brand-navy">{brand} <span class="font-normal text-muted-foreground">{t('app.brand')}</span></span>
			</a>
			<nav class="flex flex-wrap items-center gap-1 text-sm" aria-label="Main">
				<Button variant="ghost" size="sm" href="/services">{t('nav.services')}</Button>
				<Button variant="ghost" size="sm" href="/login">{t('nav.signIn')}</Button>
				<Button size="sm" href="/register">{t('nav.register')}</Button>
				{@render languages()}
			</nav>
		</header>
		<main class="relative z-10 mx-auto max-w-5xl px-4 py-8">{@render children()}</main>
		<footer class="relative z-10 mx-auto max-w-5xl px-4 pb-8 text-xs text-muted-foreground">{t('app.footer')}</footer>
	</div>
{/if}
</div>
