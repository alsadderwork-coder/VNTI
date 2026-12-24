<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Table from '@vnti/ui/table.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import { Landmark } from '@lucide/svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, country, status } = $derived(i18n(data.locale));
	const s = $derived(data.statement);
	const today = new Date().toISOString().slice(0, 10);
</script>

<PageHeader title={`${country(s.country) || s.country} · ${s.currency}`} subtitle={`${f.date(s.from)} · ${f.date(s.to)}`} icon={Landmark} backHref="/settlement" backLabel={t('set.title')}>
	{#snippet badges()}<Badge variant={s.status === 'settled' ? 'success' : 'warning'}>{status(s.status)}</Badge>{/snippet}
</PageHeader>

<div class="mt-4 grid gap-3 sm:grid-cols-3">
	<Card class="p-4"><p class="text-sm text-muted-foreground">{t('set.governmentNet')}</p><p class="mt-1 text-2xl font-semibold">{f.money(s.governmentNet, s.currency)}</p></Card>
	<Card class="p-4"><p class="text-sm text-muted-foreground">{t('set.platformNet')}</p><p class="mt-1 text-2xl font-semibold">{f.money(s.platformNet, s.currency)}</p></Card>
	<Card class="p-4"><p class="text-sm text-muted-foreground">{t('set.tax')}</p><p class="mt-1 text-2xl font-semibold">{f.money(s.taxIncluded, s.currency)}</p></Card>
</div>

{#if s.body}
	<Table class="mt-4" columns={[t('set.line'), t('set.recipient'), t('set.account'), { label: t('set.collected'), end: true }, { label: t('set.refunds'), end: true }, { label: t('set.chargeBacks'), end: true }, { label: t('set.net'), end: true }]}>
		{#each s.body.lines as l (l.recipient + l.lineCode + (l.accountCode ?? ''))}
			<tr>
				<td class="font-mono text-xs">{l.lineCode}</td>
				<td>{t(`recipient.${l.recipient}`)}</td>
				<td class="font-mono text-xs">{l.accountCode ?? '·'}</td>
				<td class="end">{f.money(l.collected, s.currency)}</td>
				<td class="end">{f.money(l.refunded, s.currency)}</td>
				<td class="end">{f.money(l.chargedBack, s.currency)}</td>
				<td class="end font-semibold">{f.money(l.net, s.currency)}</td>
			</tr>
		{/each}
	</Table>
{/if}

<dl class="mt-4 grid gap-2 text-sm">
	<div><dt class="text-muted-foreground">{t('set.digest')}</dt><dd class="font-mono text-xs break-all">{s.digest}</dd></div>
	<div><dt class="text-muted-foreground">{t('set.preparedBy')}</dt><dd>{s.preparedBy} · {f.dateTime(s.preparedAt)}</dd></div>
</dl>

{#if s.status === 'settled'}
	<Alert class="mt-4">{t('set.transferDone', { reference: s.transferReference ?? '', amount: f.money(s.transferAmount ?? 0, s.currency), date: f.date(s.transferredOn ?? ''), by: s.recordedBy ?? '' })}</Alert>
{:else if data.canManage}
	<Card class="mt-4 p-4">
		<h2 class="text-lg font-semibold">{t('set.transfer')}</h2>
		<p class="mt-1 text-sm text-muted-foreground">{t('set.transferLead')}</p>
		<form method="POST" action="?/transfer" class="mt-4 grid gap-4 sm:grid-cols-3">
			{#if form?.error}<Alert variant="destructive" formError class="sm:col-span-3">{form.error}</Alert>{/if}
			<Label>{t('set.reference')}<Input name="reference" required maxlength={100} value={form?.reference ?? ''} /></Label>
			<Label>{t('set.transferredOn')}<Input name="transferredOn" type="date" required max={today} value={form?.transferredOn ?? today} /></Label>
			<Label>{t('common.amount')} ({s.currency})<Input name="amount" type="number" step="0.01" required value={form?.amount ?? s.governmentNet} /></Label>
			<div class="sm:col-span-3"><Button type="submit">{t('set.transfer')}</Button></div>
		</form>
	</Card>
{/if}
