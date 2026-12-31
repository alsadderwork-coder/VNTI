<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import AppShell, { crumbsFor, viewTransition, type NavItem } from '@vnti/ui/app-shell.svelte';
	import DestinationMap from '@vnti/ui/destination-map.svelte';
	import LoginShell from '@vnti/ui/login-shell.svelte';
	import Toaster from '@vnti/ui/toaster.svelte';
	import ThemeToggle from '@vnti/ui/theme-toggle.svelte';
	import { brandingStyle } from '@vnti/ui/branding';
	import FlagRibbon from '@vnti/ui/flag-ribbon.svelte';
	import BusyOverlay from '@vnti/ui/busy-overlay.svelte';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { onMount, untrack } from 'svelte';
	import { installFormUx } from '@vnti/ui/form-ux';
	import { toast } from 'svelte-sonner';
	import { replaceState } from '$app/navigation';
	import { afterNavigate, onNavigate } from '$app/navigation';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { HP, P, can as holds, permissionsOf } from '#lib/permissions.js';
	import {
		FileText,
		Plane,
		Globe,
		House,
		Users,
		LayoutDashboard,
		Landmark,
		Plug,
		ScanLine,
		Bell,
		ScrollText,
		Workflow,
		Boxes,
		History,
		ShieldCheck,
		Network,
		Settings2, LayoutList, FormInput, LogOut, BookUser, Copy, IdCard, Inbox, KeyRound, FileSearch, Cable, Gauge, CloudDownload, Blocks, ListTree } from '@lucide/svelte';
	import type { MenuCounts } from '#lib/types.js';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const { t, dir, country } = $derived(i18n(data.locale));
	const next = $derived(page.url.pathname + page.url.search);
	// Starts from the cookie the server read; the toggles own it afterwards.
	let theme = $state<'light' | 'dark'>(untrack(() => (data.theme === 'dark' ? 'dark' : 'light')));
	let collapsed = $state(untrack(() => data.rail));

	// ADR-098: the work that waits, in the menu. Asked again after each page and every minute, and never for a hidden tab.
	let counts = $state<MenuCounts | null>(untrack(() => data.counts));
	let unread = $state(untrack(() => data.unreadNotifications));
	async function count() {
		if (!data.account || document.hidden) return;
		try {
			const response = await fetch('/menu-counts');
			if (response.status === 200) ({ counts, unread } = (await response.json()) as { counts: MenuCounts | null; unread: number });
		} catch {
			// Offline for a moment: the numbers stay as they were.
		}
	}
	afterNavigate((navigation) => {
		if (navigation.type !== 'enter') void count();
	});
	onMount(() => {
		const every = setInterval(() => void count(), 60_000);
		return () => clearInterval(every);
	});
	const waiting = (c: { count: number; late: boolean } | undefined) => (c ? { value: c.count, late: c.late, label: t(c.late ? 'nav.waitingLate' : 'nav.waiting', { count: c.count }) } : undefined);

	// Navigation from the account's effective permissions (ADR-039), in groups.
	const items = $derived.by(() => {
		const can = permissionsOf(data.account);
		const list: NavItem[] = [];
		const cases = t('nav.group.cases');
		const workflow = t('nav.group.workflow');
		const config = t('nav.group.configuration');
		const access = t('nav.group.access');
		const add = (permission: string | string[], item: NavItem) => {
			if ((Array.isArray(permission) ? permission : [permission]).some((p) => can.has(p))) list.push(item);
		};
		// ADR-095: own citizens and foreign applicants, each with its own list and permissions.
		add(P.citizensRead, { href: '/citizens', label: t('nav.citizens'), icon: House, group: cases, count: waiting(counts?.citizens) });
		add(P.applicationsRead, { href: '/applications', label: t('nav.foreign'), icon: FileText, group: cases, count: waiting(counts?.foreign) });
		add([P.applicationsRead, P.citizensRead, HP.trips], { href: '/trips', label: t('nav.trips'), icon: Plane, group: cases, count: waiting(counts?.trips) });
		add([P.crossBorderDecide, P.crossBorderRequest], { href: '/cross-border', label: t('nav.crossBorder'), icon: Globe, group: cases });
		add(P.productsManage, { href: '/workflows', label: t('nav.workflows'), icon: Workflow, group: workflow });
		add(P.productsManage, { href: '/workflows/activities', label: t('nav.activities'), icon: Blocks, group: workflow });
		add(P.productsManage, { href: '/workflows/blocks', label: t('nav.blocks'), icon: Boxes, group: workflow });
		add([P.applicationsRead, P.citizensRead], { href: '/workflows/runs', label: t('nav.runs'), icon: History, group: workflow });
		add(P.productsManage, { href: '/preclearance', label: t('nav.preclearance'), icon: LayoutList, group: workflow });
		add(P.productsManage, { href: '/forms', label: t('nav.forms'), icon: FormInput, group: workflow });
		add(P.productsManage, { href: '/lookups', label: t('nav.lookups'), icon: ListTree, group: workflow });
		add(P.productsManage, { href: '/risk-matrices', label: t('nav.riskMatrices'), icon: Gauge, group: workflow });
		add([P.reportsRead, P.auditRead], { href: '/dashboard', label: t('nav.dashboard'), icon: LayoutDashboard, group: config });
		add(P.reportsRead, { href: '/settlement', label: t('nav.settlement'), icon: Landmark, group: config });
		add(P.integrationsManage, { href: '/integrations', label: t('nav.integrations'), icon: Plug, group: config });
		add(P.connectionsManage, { href: '/connections', label: t('nav.connections'), icon: Cable, group: config });
		add(P.verifiersManage, { href: '/verifiers', label: t('nav.verifiers'), icon: ScanLine, group: config });
		add(P.notificationsManage, { href: '/notifications', label: t('nav.notifications'), icon: Bell, group: config });
		add(P.settingsManage, { href: '/settings', label: t('nav.settings'), icon: Settings2, group: config });
		add(P.settingsManage, { href: '/risk-matrix', label: t('nav.riskMatrix'), icon: Gauge, group: config });
		add(P.usersManage, { href: '/users', label: t('nav.staff'), icon: Users, group: access });
		add(P.rolesManage, { href: '/roles', label: t('nav.roles'), icon: ShieldCheck, group: access });
		add(P.integrationClientsManage, { href: '/integration-clients', label: t('nav.integrationClients'), icon: Network, group: access });
		add(P.auditRead, { href: '/audit', label: t('nav.audit'), icon: ScrollText, group: access });
		// ADR-052: citizen profile work, against the country's home service, with the same staff account.
		const profiles = t('nav.group.profiles');
		const addHome = (permission: string, item: NavItem) => add(permission, item);
		addHome(HP.duplicates, { href: '/profiles/duplicates', label: t('nav.profiles.duplicates'), icon: Copy, group: profiles });
		addHome(HP.duplicates, { href: '/profiles/passports', label: t('nav.profiles.passports'), icon: BookUser, group: profiles });
		addHome(HP.duplicates, { href: '/profiles/continuity', label: t('nav.profiles.continuity'), icon: IdCard, group: profiles });
		addHome(HP.dataRequests, { href: '/profiles/data-requests', label: t('nav.profiles.dataRequests'), icon: Inbox, group: profiles });
		addHome(HP.trustStore, { href: '/profiles/trust-store', label: t('nav.profiles.trustStore'), icon: KeyRound, group: profiles });
		addHome(HP.pkdSync, { href: '/profiles/pkd', label: t('nav.profiles.pkd'), icon: CloudDownload, group: profiles });
		addHome(HP.integrations, { href: '/profiles/integrations', label: t('nav.profiles.integrations'), icon: Cable, group: profiles });
		addHome(HP.audit, { href: '/profiles/audit', label: t('nav.profiles.audit'), icon: FileSearch, group: profiles });
		return list;
	});
	// The page of a case is one address for both kinds; the menu and the path above it follow the case.
	const place = $derived(page.url.pathname.startsWith('/applications/') && page.data.detail?.summary?.kind === 'citizens' ? page.url.pathname.replace('/applications/', '/citizens/') : page.url.pathname);
	const crumbs = $derived(crumbsFor(items, place, t('shell.details')));
	const roleLabel = $derived.by(() => {
		const role = data.account?.role ?? '';
		const key = `role.${role}`;
		if (t(key) !== key) return t(key);
		const staffKey = `staff.role.${role}`;
		return t(staffKey) === staffKey ? role : t(staffKey);
	});
	// The workflow designer and run viewer use the whole width.
	const wide = $derived.by(() => {
		const p = page.url.pathname;
		return (/^\/workflows\/[^/]+$/.test(p) && p !== '/workflows/runs' && p !== '/workflows/blocks') || /^\/workflows\/blocks\/[^/]+$/.test(p);
	});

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
	<title>{(data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || t('app.title', { country: data.country })}</title>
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
<div style={brandingStyle(data.branding, data.country, theme)} class="contents">
	<!-- ADR-077: the country's flag as a thin line over every page, and the waiting screen above everything. -->
	<FlagRibbon class="pointer-events-none fixed inset-x-0 top-0 z-40 h-[3px]" />
	<BusyOverlay {t} />
	<div id="overlays" class="contents"></div>
	{#if data.account}
		<AppShell
			brand={(data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || 'VNTI'}
			subtitle={t('app.destination', { country: data.country })}
			{items}
			current={place}
			breadcrumbs={crumbs}
			bind:collapsed
			{wide}
			labels={{ search: t('shell.search'), searchEmpty: t('shell.searchEmpty'), collapse: t('shell.collapse'), expand: t('shell.expand'), openMenu: t('shell.openMenu'), closeMenu: t('shell.closeMenu'), account: t('ui.account'), main: t('ui.mainNav') }}
			user={{ name: data.account.displayName, detail: roleLabel }}>
			{#snippet header()}
				{#if [P.applicationsRead, P.citizensRead, HP.trustStore].some((p) => holds(data.account, p))}
					<a href="/staff-notifications" class={[buttonClass('ghost', 'sm'), 'relative']} aria-label={unread ? t('sn.bellUnread', { n: unread }) : t('sn.bell')} title={t('sn.bell')}>
						<Bell class="size-4" />
						{#if unread}<span class="absolute -top-0.5 -end-0.5 min-w-4 rounded-full bg-destructive px-1 text-[10px] leading-4 font-semibold text-white">{unread > 99 ? '99+' : unread}</span>{/if}
					</a>
				{/if}
				<ThemeToggle bind:theme label={t('shell.theme')} />
				{@render languages()}
			{/snippet}
			{#snippet footer()}{@render signOut()}{/snippet}
			{#snippet userMenu()}{@render signOut()}{/snippet}
			{@render children()}
			{#if !wide}<footer class="mt-5 text-xs text-pretty text-muted-foreground">{t('app.footer')}</footer>{/if}
		</AppShell>
	{:else if page.url.pathname.startsWith('/login') || page.url.pathname.startsWith('/potential-countries')}
		{@render children()}
	{:else}
		<LoginShell
			brand={(data.locale === 'ar' ? data.branding?.titleAr : data.branding?.title) || t('login.brand')}
			tagline={(data.locale === 'ar' ? data.branding?.sloganAr : data.branding?.slogan) || t('login.tagline')}
			badge={t('app.destination', { country: country(data.country) })}
			header={languages}>
			{#snippet art()}<DestinationMap countries={[{ code: data.country, name: country(data.country) }]} />{/snippet}
			{@render children()}
		</LoginShell>
	{/if}
</div>
