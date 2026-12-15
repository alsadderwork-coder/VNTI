<script lang="ts">
	import './layout.css';
	import favicon from '#lib/assets/favicon.svg';
	import Button, { buttonClass } from '@vnti/ui/button.svelte';
	import AppShell, { type NavItem } from '@vnti/ui/app-shell.svelte';
	import { localeNames, locales } from '@vnti/ui/i18n';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import {
		FileText,
		Footprints,
		Globe,
		BadgeCheck,
		Stamp,
		Users,
		LayoutDashboard,
		Landmark,
		Plug,
		Package,
		ScanLine,
		Bell,
		ScrollText
	} from '@lucide/svelte';
	import type { LayoutProps } from './$types';

	let { data, children }: LayoutProps = $props();
	const role = $derived(data.account?.role);
	const supervisor = $derived(role === 'supervisor');
	const admin = $derived(role === 'country-admin');
	const { t } = $derived(i18n(data.locale));
	const next = $derived(page.url.pathname + page.url.search);

	// Same pages and role rules as before; grouped like the AMAN sidebar.
	const items = $derived.by(() => {
		const list: NavItem[] = [];
		const cases = t('nav.group.cases');
		const config = t('nav.group.configuration');
		if (!admin) {
			list.push({ href: '/applications', label: t('nav.applications'), icon: FileText, group: cases });
			list.push({ href: '/movements', label: t('nav.movements'), icon: Footprints, group: cases });
		}
		if (supervisor) {
			list.push({ href: '/cross-border', label: t('nav.crossBorder'), icon: Globe, group: cases });
			list.push({ href: '/authorisations', label: t('nav.authorisations'), icon: BadgeCheck, group: cases });
			list.push({ href: '/home-attestations', label: t('nav.homeAttestations'), icon: Stamp, group: cases });
		}
		if (admin) list.push({ href: '/users', label: t('nav.staff'), icon: Users, group: config });
		if (supervisor || admin) {
			list.push({ href: '/dashboard', label: t('nav.dashboard'), icon: LayoutDashboard, group: config });
			list.push({ href: '/settlement', label: t('nav.settlement'), icon: Landmark, group: config });
			list.push({ href: '/integrations', label: t('nav.integrations'), icon: Plug, group: config });
			list.push({ href: '/products', label: t('nav.products'), icon: Package, group: config });
			list.push({ href: '/verifiers', label: t('nav.verifiers'), icon: ScanLine, group: config });
			list.push({ href: '/notifications', label: t('nav.notifications'), icon: Bell, group: config });
			list.push({ href: '/audit', label: t('nav.audit'), icon: ScrollText, group: config });
		}
		return list;
	});
</script>

<svelte:head>
	<link rel="icon" href={favicon} />
	<title>{t('app.title', { country: data.country })}</title>
</svelte:head>

{#snippet languages()}
	<span class="sr-only">{t('nav.language')}</span>
	{#each locales.filter((l) => l !== data.locale) as l (l)}
		<a class={buttonClass('ghost', 'sm')} href={`/locale?lang=${l}&next=${encodeURIComponent(next)}`} hreflang={l} lang={l} data-sveltekit-reload>{localeNames[l]}</a>
	{/each}
{/snippet}

{#if data.account}
	<AppShell
		brand="VNTI"
		subtitle={t('app.destination', { country: data.country })}
		{items}
		current={page.url.pathname}
		user={{ name: data.account.displayName, detail: t(`role.${data.account.role}`) }}>
		{#snippet header()}{@render languages()}{/snippet}
		{#snippet footer()}
			<form method="POST" action="/logout"><Button type="submit" variant="outline" size="sm" class="w-full">{t('nav.signOut')}</Button></form>
		{/snippet}
		{@render children()}
		<footer class="mt-10 text-xs text-muted-foreground">{t('app.footer')}</footer>
	</AppShell>
{:else if page.url.pathname.startsWith('/login') || page.url.pathname.startsWith('/potential-countries')}
	{@render children()}
{:else}
	<div class="min-h-screen bg-login-sky">
		<div class="flex justify-end px-4 py-3 text-sm">{@render languages()}</div>
		<main class="mx-auto max-w-xl px-4 pb-16">{@render children()}</main>
	</div>
{/if}
