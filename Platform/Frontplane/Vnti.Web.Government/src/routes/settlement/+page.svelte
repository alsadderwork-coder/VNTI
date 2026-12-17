<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import { Download, Landmark, ListTree, Scale } from '@lucide/svelte';
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import EmptyState from '@vnti/ui/empty-state.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const r = $derived(data.report);
	const { t, f: fmt } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const money = (n: number) => n.toFixed(2);
</script>

<div class="grid gap-6">
	<PageHeader title={t('settle.title')} subtitle={t('settle.description', { from: when(r.from), to: when(r.to) })} icon={Landmark}>
		{#snippet actions()}<Button href={`/settlement/export${data.query ? `?from=${data.from}&to=${data.to}` : ''}`} variant="outline"><Download />{t('settle.export')}</Button>{/snippet}
	</PageHeader>
	<FilterCard submitLabel={t('common.apply')} resetLabel={t('ui.reset')} resetHref="/settlement">
		<Label>{t('common.from')}<Input name="from" type="date" value={data.from} /></Label>
		<Label>{t('common.to')}<Input name="to" type="date" value={data.to} /></Label>
	</FilterCard>

	<div class="grid gap-4 sm:grid-cols-2">
		{#each r.totals as total (total.recipient + total.currency)}
			<Card>
				<CardHeader><CardTitle>{t(`settle.recipient.${total.recipient}`)}</CardTitle><CardDescription>{total.currency}</CardDescription></CardHeader>
				<CardContent class="grid gap-1 text-sm tabular-nums">
					<div class="flex justify-between"><span>{t('settle.collected')}</span><span>{money(total.collected)}</span></div>
					<div class="flex justify-between"><span>{t('settle.refunded')}</span><span>{money(total.refunded)}</span></div>
					<div class="flex justify-between"><span>{t('settle.chargedBack')}</span><span>{money(total.chargedBack)}</span></div>
					<div class="flex justify-between border-t pt-1 font-medium"><span>{t('settle.net')}</span><span>{money(total.net)}</span></div>
					<div class="flex justify-between text-muted-foreground"><span>{t('settle.tax')}</span><span>{money(total.tax)}</span></div>
				</CardContent>
			</Card>
		{:else}
			<div class="sm:col-span-2"><EmptyState icon={Landmark} title={t('settle.none')} /></div>
		{/each}
	</div>

	<Card>
		<CardHeader icon={ListTree}><CardTitle>{t('settle.lines')}</CardTitle><CardDescription>{t('settle.lines.description')}</CardDescription></CardHeader>
		<CardContent>
			<Table columns={[t('settle.line'), t('settle.account'), ...['collected', 'refunded', 'chargedBack', 'net', 'tax', 'exempted'].map((k) => ({ label: t(`settle.${k}`), end: true }))]}>
					{#each r.lines as l (l.recipient + l.lineCode + l.accountCode + l.currency)}
						<tr>
							<td><span class="font-mono">{l.lineCode}</span> <Badge variant="secondary">{t(`settle.recipient.${l.recipient}`)}</Badge></td>
							<td class="font-mono">{l.accountCode ?? ''}</td>
							<td class="end">{money(l.collected)}</td>
							<td class="end">{money(l.refunded)}</td>
							<td class="end">{money(l.chargedBack)}</td>
							<td class="end font-medium">{money(l.net)} {l.currency}</td>
							<td class="end">{money(l.tax)}</td>
							<td class="end">{l.exemptions ? t('settle.exemptedDetail', { n: l.exemptions, amount: money(l.exemptedAmount) }) : ''}</td>
						</tr>
					{/each}
			</Table>
		</CardContent>
	</Card>

	<Card>
		<CardHeader icon={Scale}><CardTitle>{t('settle.reconciliation')}</CardTitle><CardDescription>{t('settle.reconciliation.description')}</CardDescription></CardHeader>
		<CardContent class="grid gap-2 text-sm">
			{#if !r.reconciliation.providerAvailable}
				<Alert variant="destructive">{t('settle.providerDown', { orders: r.reconciliation.orders })}</Alert>
			{:else}
				<div>{t('settle.matched', { matched: r.reconciliation.matched, orders: r.reconciliation.orders })}</div>
				{#each r.reconciliation.issues as i (i.orderId + i.issue)}
					<div class="flex flex-wrap items-center gap-x-2 gap-y-1 rounded-lg border p-3">
						<Badge variant="warning">{t(`settle.issue.${i.issue}`)}</Badge>
						<span class="font-mono text-xs break-all">{i.checkoutId ?? i.orderId}</span>
						<span class="text-xs text-muted-foreground">{t('settle.issueDetail', { vnti: i.vntiStatus ?? '-', vntiAmount: i.vntiAmount ?? '-', provider: i.providerStatus ?? '-', providerAmount: i.providerAmount ?? '-' })}</span>
					</div>
				{/each}
			{/if}
		</CardContent>
	</Card>
</div>
