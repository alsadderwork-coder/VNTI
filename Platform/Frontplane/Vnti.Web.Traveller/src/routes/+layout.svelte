<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import AppShell, { crumbsFor, viewTransition, type NavItem } from '@vnti/ui/app-shell.svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import DestinationMap from '@vnti/ui/destination-map.svelte';
	import LoginShell from '@vnti/ui/login-shell.svelte';
	import Toaster from '@vnti/ui/toaster.svelte';
	import ThemeToggle from '@vnti/ui/theme-toggle.svelte';
	import { brandingStyle } from '@vnti/ui/branding';
	import { untrack } from 'svelte';
	import { onNavigate } from '$app/navigation';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { UserRound, SquarePen, FileText, IdCard, Database, LayoutList, Luggage, LogOut } from '@lucide/svelte';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const { t, dir, country } = $derived(i18n(data.locale));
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
	const path = $derived(page.url.pathname.replace(/\/$/, ''));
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

{#snippet signOut()}
	<form method="POST" action="/logout"><Button type="submit" variant="outline" size="sm" class="w-full"><LogOut class="rtl:rotate-180" />{t('nav.signOut')}</Button></form>
{/snippet}

<Toaster {dir} {theme} />
<div style={brandingStyle(data.branding)} class="contents">
<div id="overlays" class="contents"></div>
{#if data.account}
	<AppShell
		{brand}
		subtitle={t('app.brand')}
		{items}
		current={page.url.pathname}
		breadcrumbs={crumbs}
		bind:collapsed
		labels={{ search: t('shell.search'), searchEmpty: t('shell.searchEmpty'), collapse: t('shell.collapse'), expand: t('shell.expand'), openMenu: t('shell.openMenu'), closeMenu: t('shell.closeMenu'), account: t('ui.account'), main: t('ui.mainNav') }}
		user={{ name: data.account.displayName, detail: data.account.email }}>
		{#snippet header()}
			<ThemeToggle bind:theme label={t('shell.theme')} />
			{@render languages()}
		{/snippet}
		{#snippet footer()}{@render signOut()}{/snippet}
		{#snippet userMenu()}{@render signOut()}{/snippet}
		<div class="mx-auto max-w-6xl">{@render children()}</div>
		<footer class="mx-auto mt-10 max-w-6xl text-xs text-pretty text-muted-foreground print:hidden">{t('app.footer')}</footer>
	</AppShell>
{:else if ['/login', '/register', '/verify-email', '/start'].includes(path)}
	<LoginShell
		brand={(data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || t('home.title')}
		tagline={t('home.lead')}
		badge={t('app.brand')}
		testUsers={path === '/login' ? page.data.testUsers : []}
		testUsersTitle={t('login.testUsers')}
		testUsersHint={t('login.testUsersHint')}>
		{#snippet art()}<DestinationMap countries={data.destinations.map((code) => ({ code, name: country(code) }))} origin={{ title: t('home.profile'), detail: t('home.profileVerified') }} />{/snippet}
		{#snippet header()}
			<a class={buttonClass('ghost', 'sm')} href="/services">{t('nav.services')}</a>
			<a class={buttonClass('ghost', 'sm')} href="/potential-countries">{t('pc.menu')}</a>
			{#if path !== '/login'}<a class={buttonClass('ghost', 'sm')} href="/login">{t('nav.signIn')}</a>{/if}
			{@render languages()}
		{/snippet}
		{@render children()}
	</LoginShell>
{:else if path === '/potential-countries'}
	{@render children()}
{:else}
	<div class="mx-auto min-h-screen max-w-[76rem] px-3.5 sm:px-6">
		<header class="flex min-h-19 items-center justify-between gap-3 py-3">
			<a href="/" class="flex min-w-0 items-center gap-3 leading-tight">
				<BrandMark />
				<span class="grid min-w-0"><span class="truncate font-semibold tracking-tight">{brand}</span><span class="truncate text-[0.8125rem] text-muted-foreground">{t('app.brand')}</span></span>
			</a>
			<nav class="flex shrink-0 items-center gap-1 text-sm" aria-label={t('ui.mainNav')}>
				<Button variant="ghost" size="sm" href="/services" class="max-sm:hidden">{t('nav.services')}</Button>
				<Button variant="ghost" size="sm" href="/login">{t('nav.signIn')}</Button>
				{@render languages()}
				<Button href="/start" class="ms-2 max-sm:hidden">{t('nav.register')}</Button>
			</nav>
		</header>
		<main>{@render children()}</main>
		<footer class="px-2 pt-10 pb-8 text-xs text-pretty text-muted-foreground sm:px-7">{t('app.footer')}</footer>
	</div>
{/if}
</div>
