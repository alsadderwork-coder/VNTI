<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import BrandMark from '@vnti/ui/brand-mark.svelte';
	import { viewTransition, type NavItem } from '@vnti/ui/app-shell.svelte';
	import TravellerShell from '#lib/ui/TravellerShell.svelte';
	import PublicHeader from '#lib/ui/PublicHeader.svelte';
	import AuthShell from '#lib/ui/AuthShell.svelte';
	import PassCard from '#lib/ui/PassCard.svelte';
	import Toaster from '@vnti/ui/toaster.svelte';
	import ThemeToggle from '@vnti/ui/theme-toggle.svelte';
	import { brandingStyle } from '@vnti/ui/branding';
	import FlagRibbon from '@vnti/ui/flag-ribbon.svelte';
	import BusyOverlay from '@vnti/ui/busy-overlay.svelte';
	import { onMount, untrack } from 'svelte';
	import { installFormUx } from '@vnti/ui/form-ux';
	import { toast } from 'svelte-sonner';
	import { replaceState } from '$app/navigation';
	import { onNavigate } from '$app/navigation';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { UserRound, SquarePen, FileText, IdCard, Database, LayoutList, Luggage, LogOut } from '@lucide/svelte';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const { t, dir } = $derived(i18n(data.locale));
	let theme = $state<'light' | 'dark'>(untrack(() => (data.theme === 'dark' ? 'dark' : 'light')));
	const brand = $derived((data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || 'VNTI');
	const next = $derived(page.url.pathname + page.url.search);
	const before: NavItem[] = $derived([
		{ href: '/application', label: t('nav.application'), icon: SquarePen },
		{ href: '/services', label: t('nav.services'), icon: LayoutList },
		{ href: '/data', label: t('nav.data'), icon: Database }
	]);
	const after: NavItem[] = $derived([
		{ href: '/profile', label: t('nav.profile'), icon: UserRound },
		{ href: '/services', label: t('nav.services'), icon: LayoutList },
		{ href: '/apply', label: t('nav.apply'), icon: SquarePen },
		{ href: '/applications', label: t('nav.applications'), icon: FileText },
		{ href: '/trips', label: t('nav.trips'), icon: Luggage },
		{ href: '/card', label: t('nav.card'), icon: IdCard },
		{ href: '/data', label: t('nav.data'), icon: Database }
	]);
	const items = $derived(data.applied ? after : before);
	const path = $derived(page.url.pathname.replace(/\/$/, ''));
	// ADR-054: the pages a traveller uses most sit in the phone tab bar; the rest are in the account menu.
	const tabs = $derived(data.applied ? ['/applications', '/apply', '/trips', '/card', '/profile'] : before.map((i) => i.href));

	onNavigate((navigation) => viewTransition(navigation.complete));

	// ADR-059: required stars, the theme's field messages instead of the browser's pop-ups, on every form.
	onMount(() => installFormUx());

	// ADR-059: after an add or edit page saves, it returns to its table page with ?done=<message key>; the toast says so.
	$effect(() => {
		const key = page.url.searchParams.get('done');
		if (!key) return;
		const text = t(key);
		if (text !== key) toast.success(text);
		untrack(() => {
			const url = new URL(page.url.href);
			url.searchParams.delete('done');
			replaceState(url, page.state);
		});
	});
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
<div style={brandingStyle(data.branding, data.homeCountry, theme)} class="contents">
	<!-- ADR-077: the country's flag as a thin line over every page, and the waiting screen above everything. -->
	<FlagRibbon class="pointer-events-none fixed inset-x-0 top-0 z-40 h-[3px]" />
	<BusyOverlay {t} />
<div id="overlays" class="contents"></div>
{#if data.account}
	<TravellerShell
		{brand}
		subtitle={t('app.brand')}
		{items}
		{tabs}
		current={page.url.pathname}
		labels={{ main: t('ui.mainNav'), tabs: t('shell.tabs'), account: t('ui.account') }}
		user={{ name: data.account.displayName, detail: data.account.email }}>
		{#snippet header()}
			<ThemeToggle bind:theme label={t('shell.theme')} />
			{@render languages()}
		{/snippet}
		{#snippet menu()}{@render signOut()}{/snippet}
		{#snippet footer()}<p class="text-xs text-pretty text-muted-foreground">{t('app.footer')}</p>{/snippet}
		{@render children()}
	</TravellerShell>
{:else if ['/login', '/register', '/verify-email', '/start', '/forgot-password', '/reset-password'].includes(path)}
	<AuthShell
		headline={(data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || t('home.title')}
		lead={t('auth.lead')}
		testUsers={path === '/login' ? page.data.testUsers : []}
		testUsersTitle={t('login.testUsers')}
		testUsersHint={t('login.testUsersHint')}>
		{#snippet header()}{@render publicHeader()}{/snippet}
		{#snippet art()}<PassCard class="mx-auto w-full max-w-md -rotate-3 animate-float" title={t('pass.title')} subtitle={t('pass.subtitle')} holder={t('pass.sampleHolder')} number="VNTI 0000 0000 0000" countries={data.destinations.map((code) => ({ code }))} />{/snippet}
		{@render children()}
	</AuthShell>
{:else if path === '/potential-countries'}
	{@render children()}
{:else}
	<div class="min-h-screen px-3 pt-3 sm:px-4">
		{@render publicHeader()}
		<main class="mx-auto max-w-7xl [view-transition-name:main]">{@render children()}</main>
		<footer class="mx-auto mt-6 grid max-w-7xl gap-4 border-t px-2 py-6 text-sm sm:grid-cols-[1fr_auto] sm:px-4">
			<div class="flex items-start gap-3">
				<BrandMark class="size-8" />
				<p class="max-w-[46em] text-xs text-pretty text-muted-foreground">{t('app.footer')}</p>
			</div>
			<nav class="flex flex-wrap gap-x-5 gap-y-2 text-muted-foreground" aria-label={t('ui.footerNav')}>
				<a class="hover:text-foreground" href="/services">{t('nav.services')}</a>
				<a class="hover:text-foreground" href="/potential-countries">{t('pc.menu')}</a>
				<a class="hover:text-foreground" href="/login">{t('nav.signIn')}</a>
			</nav>
		</footer>
	</div>
{/if}
</div>

{#snippet publicHeader()}
	<PublicHeader {brand} subtitle={t('app.brand')} label={t('ui.mainNav')}>
		<Button variant="ghost" size="sm" href="/services" class="max-md:hidden">{t('nav.services')}</Button>
		<Button variant="ghost" size="sm" href="/potential-countries" class="max-lg:hidden">{t('pc.menu')}</Button>
		<ThemeToggle bind:theme label={t('shell.theme')} />
		{@render languages()}
		{#if path !== '/login'}<Button variant="ghost" size="sm" href="/login">{t('nav.signIn')}</Button>{/if}
		{#if path !== '/start' && path !== '/register'}<Button href="/start" size="sm" class="ms-1 max-sm:hidden">{t('nav.register')}</Button>{/if}
	</PublicHeader>
{/snippet}
