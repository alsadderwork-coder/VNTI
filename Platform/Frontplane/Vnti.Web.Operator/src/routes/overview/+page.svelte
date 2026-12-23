<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import StatCard from '@vnti/ui/stat-card.svelte';
	import Table from '@vnti/ui/table.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import { Globe2, Landmark, LayoutDashboard, Receipt } from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CountryOverview, CurrencyTotal } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const { t, f, country } = $derived(i18n(data.locale));
	const rows = $derived(data.countries.flatMap((c): { c: CountryOverview; total: CurrencyTotal | null }[] => (c.totals.length ? c.totals.map((total) => ({ c, total })) : [{ c, total: null }])));
	const owed = $derived(
		Object.entries(
			data.countries.flatMap((c) => c.totals).reduce<Record<string, number>>((sum, x) => ({ ...sum, [x.currency]: (sum[x.currency] ?? 0) + x.owedNow }), {})
		)
	);
</script>

<PageHeader title={t('ov.title')} subtitle={t('ov.lead')} icon={LayoutDashboard} />

<div class="mt-4 grid gap-3 sm:grid-cols-3">
	<StatCard label={t('ov.countries')} value={data.countries.length} icon={Globe2} />
	<StatCard label={t('ov.paymentsTotal')} value={data.countries.reduce((n, c) => n + c.paid, 0)} icon={Receipt} tone="success" />
	<StatCard label={t('ov.owedTotal')} value={owed.length ? owed.map(([cur, v]) => f.money(v, cur)).join(' · ') : '0'} icon={Landmark} tone="warning" />
</div>

<div class="mt-4">
	{#if data.countries.every((c) => c.payments === 0)}
		<EmptyState title={t('common.none')} description={t('ov.empty')} icon={Receipt} />
	{/if}
	{#if rows.length}
		<Table class="mt-4" columns={[t('common.country'), t('ov.payments'), t('ov.government'), t('ov.platform'), { label: t('ov.owed'), end: true }, { label: t('ov.settled'), end: true }, t('ov.lastSettled')]}>
			{#each rows as { c, total } (c.country + (total?.currency ?? ''))}
				<tr>
					<td><span class="font-medium">{country(c.country) || c.name || c.country}</span> <span class="font-mono text-xs text-muted-foreground">{c.country}</span></td>
					<td>{c.paid} / {c.payments}</td>
					<td>{total ? f.money(total.governmentCollected, total.currency) : '·'}</td>
					<td>{total ? f.money(total.platformCollected, total.currency) : '·'}</td>
					<td class="end font-semibold">{total ? f.money(total.owedNow, total.currency) : '·'}</td>
					<td class="end">{total ? f.money(total.settled, total.currency) : '·'}</td>
					<td>{c.lastSettledAt ? f.date(c.lastSettledAt) : t('common.none')}</td>
				</tr>
			{/each}
		</Table>
	{/if}
</div>
