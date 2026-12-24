<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import AppShell, { crumbsFor, viewTransition, type NavItem } from '@vnti/ui/app-shell.svelte';
	import Toaster from '@vnti/ui/toaster.svelte';
	import BusyOverlay from '@vnti/ui/busy-overlay.svelte';
	import ThemeToggle from '@vnti/ui/theme-toggle.svelte';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { installFormUx } from '@vnti/ui/form-ux';
	import { onMount, untrack } from 'svelte';
	import { onNavigate } from '$app/navigation';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import { can, P } from '#lib/permissions.js';
	import { Globe2, Landmark, LayoutDashboard, LogOut, Newspaper, Receipt } from '@lucide/svelte';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const { t, dir } = $derived(i18n(data.locale));
	const next = $derived(page.url.pathname + page.url.search);
	let theme = $state<'light' | 'dark'>(untrack(() => (data.theme === 'dark' ? 'dark' : 'light')));
	let collapsed = $state(untrack(() => data.rail));

	// ADR-073: the menu from the operator role's permissions.
	const items = $derived.by(() => {
		const list: NavItem[] = [];
		const money = t('nav.group.money');
		const site = t('nav.group.site');
		if (can(data.account, P.paymentsRead)) {
			// Ahmad 22 Dec 2026: the money pages only matter when the operator collects (VNTI_PAYMENT_COLLECTION=operator).
			if (data.operatorCollects) {
				list.push({ href: '/overview', label: t('nav.overview'), icon: LayoutDashboard, group: money });
				list.push({ href: '/payments', label: t('nav.payments'), icon: Receipt, group: money });
				list.push({ href: '/settlement', label: t('nav.settlement'), icon: Landmark, group: money });
			}
			list.push({ href: '/countries', label: t('nav.countries'), icon: Globe2, group: money });
		}
		if (can(data.account, P.contentManage)) list.push({ href: '/content', label: t('nav.content'), icon: Newspaper, group: site });
		return list;
	});
	const crumbs = $derived(crumbsFor(items, page.url.pathname, t('shell.details')));
	const roleLabel = $derived.by(() => {
		const key = `role.${data.account?.role ?? ''}`;
		return t(key) === key ? (data.account?.role ?? '') : t(key);
	});

	onNavigate((navigation) => viewTransition(navigation.complete));
	onMount(() => installFormUx());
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
<div id="overlays" class="contents"></div>
<BusyOverlay {t} />
{#if data.account}
	<AppShell
		brand="VNTI"
		subtitle={t('app.subtitle')}
		{items}
		current={page.url.pathname}
		breadcrumbs={crumbs}
		bind:collapsed
		labels={{ search: t('shell.search'), searchEmpty: t('shell.searchEmpty'), collapse: t('shell.collapse'), expand: t('shell.expand'), openMenu: t('shell.openMenu'), closeMenu: t('shell.closeMenu'), account: t('ui.account'), main: t('ui.mainNav') }}
		user={{ name: data.account.displayName, detail: roleLabel }}>
		{#snippet header()}
			<ThemeToggle bind:theme label={t('shell.theme')} />
			{@render languages()}
		{/snippet}
		{#snippet footer()}{@render signOut()}{/snippet}
		{#snippet userMenu()}{@render signOut()}{/snippet}
		{@render children()}
		<footer class="mt-5 text-xs text-pretty text-muted-foreground">{t('app.footer')}</footer>
	</AppShell>
{:else}
	{@render children()}
{/if}
