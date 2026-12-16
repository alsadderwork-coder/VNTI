<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { CountRow } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data }: PageProps = $props();
	const r = $derived(data.report);
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const hours = (h: number | null) => (h === null ? t('dash.na') : h < 1 ? t('dash.minutes', { n: Math.round(h * 60) }) : t('dash.hours', { n: h.toFixed(1) }));
</script>

{#snippet counts(title: string, rows: CountRow[])}
	<Card>
		<CardHeader><CardTitle>{title}</CardTitle></CardHeader>
		<CardContent class="grid gap-1 text-sm">
			{#each rows as row (row.key)}
				<div class="flex justify-between"><span>{status(row.key)}</span><span class="font-medium tabular-nums">{row.count}</span></div>
			{:else}
				<div class="text-muted-foreground">{t('dash.noneInPeriod')}</div>
			{/each}
		</CardContent>
	</Card>
{/snippet}

<div class="grid gap-6">
	<div class="flex flex-wrap items-end justify-between gap-4">
		<div>
			<h1 class="text-2xl font-semibold">{t('dash.title')}</h1>
			<p class="text-sm text-muted-foreground">{t('dash.description', { from: when(r.from), to: when(r.to) })}</p>
		</div>
		<form method="GET" class="flex flex-wrap items-end gap-2">
			<Label>{t('common.from')}<Input name="from" type="date" value={data.from} /></Label>
			<Label>{t('common.to')}<Input name="to" type="date" value={data.to} /></Label>
			<Button type="submit" variant="outline">{t('common.apply')}</Button>
			<Button href={`/dashboard/export${data.query ? `?from=${data.from}&to=${data.to}` : ''}`} variant="outline">{t('dash.csv')}</Button>
		</form>
	</div>

	<div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
		<Card><CardContent class="pt-5"><div class="text-sm text-muted-foreground">{t('dash.received')}</div><div class="text-3xl font-semibold">{r.applicationsReceived}</div></CardContent></Card>
		<Card><CardContent class="pt-5"><div class="text-sm text-muted-foreground">{t('dash.median')}</div><div class="text-3xl font-semibold">{hours(r.processingTime.medianHours)}</div><div class="text-xs text-muted-foreground">{t('dash.p90', { p90: hours(r.processingTime.p90Hours), decided: r.processingTime.decided })}</div></CardContent></Card>
		<Card><CardContent class="pt-5"><div class="text-sm text-muted-foreground">{t('dash.queue')}</div><div class="text-3xl font-semibold">{r.queue.openTasks}</div><div class="text-xs text-muted-foreground">{t('dash.queueDetail', { unclaimed: r.queue.unclaimed, oldest: hours(r.queue.oldestAgeHours) })}</div></CardContent></Card>
		<Card><CardContent class="pt-5"><div class="text-sm text-muted-foreground">{t('dash.automated')}</div><div class="text-3xl font-semibold">{r.pendingExternalChecks}</div></CardContent></Card>
	</div>

	<div class="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
		{@render counts(t('dash.byStatus'), r.applicationsByStatus)}
		{@render counts(t('dash.byProduct'), r.applicationsByProduct)}
		{@render counts(t('dash.decisions'), r.decisions)}
		{@render counts(t('dash.payments'), r.payments)}
		{@render counts(t('dash.credentials'), r.credentials)}
		{#if r.targets?.length}
			<Card>
				<CardHeader><CardTitle>{t('dash.targets')}</CardTitle><CardDescription>{t('dash.targets.description')}</CardDescription></CardHeader>
				<CardContent class="grid gap-1 text-sm">
					{#each r.targets as row (row.tier)}
						<div class="flex justify-between gap-2"><span>{status(row.tier)}</span><span class="text-end">{t('dash.targets.row', { within: row.withinTarget, decided: row.decided, overdue: row.openOverdue })}</span></div>
					{/each}
				</CardContent>
			</Card>
		{/if}
		<Card>
			<CardHeader><CardTitle>{t('dash.integrations')}</CardTitle><CardDescription>{t('dash.integrations.description')}</CardDescription></CardHeader>
			<CardContent class="grid gap-1 text-sm">
				{#each r.integrations as i (i.checkKind)}
					<div class="flex justify-between gap-2">
						<span>{i.checkKind}</span>
						<span>{t('dash.ok', { n: i.completed })} {#if i.unavailable}<Badge variant="warning">{t('dash.unavailable', { n: i.unavailable })}</Badge>{/if}</span>
					</div>
				{:else}
					<div class="text-muted-foreground">{t('dash.noChecks')}</div>
				{/each}
				<div class="mt-2 border-t pt-2 text-xs text-muted-foreground">
					{t('dash.messaging', { pending: r.messaging.pending, retrying: r.messaging.retrying, parked: r.messaging.parked })}
				</div>
			</CardContent>
		</Card>
	</div>
	<Card>
		<CardHeader><CardTitle>{t('dash.adapters')}</CardTitle><CardDescription>{t('dash.adapters.description')}</CardDescription></CardHeader>
		<CardContent class="overflow-x-auto">
			<table class="w-full text-sm">
				<thead class="text-muted-foreground">
					<tr class="text-start">
						<th class="p-2 text-start">{t('dash.adapters.name')}</th>
						<th class="p-2 text-start">{t('dash.adapters.data')}</th>
						<th class="p-2 text-start">{t('dash.adapters.where')}</th>
						<th class="p-2 text-start">{t('dash.adapters.timeout')}</th>
						<th class="p-2 text-start">{t('dash.adapters.retention')}</th>
						<th class="p-2 text-start">{t('dash.adapters.health')}</th>
					</tr>
				</thead>
				<tbody>
					{#each data.adapters as a (a.id)}
						<tr class="border-t align-top">
							<td class="p-2"><div class="font-medium">{a.name}</div><div class="text-xs text-muted-foreground" dir="ltr">{a.direction} · {a.operations.join(', ')}</div></td>
							<td class="p-2" dir="ltr">{a.dataCategories.join(', ')}</td>
							<td class="p-2">{a.processingLocations.join(', ')}</td>
							<td class="p-2">{t('dash.adapters.seconds', { n: a.timeoutSeconds })}</td>
							<td class="p-2 text-xs">{a.retention}</td>
							<td class="p-2">
								{#if data.health[a.id]}
									{@const h = data.health[a.id]}
									<Badge variant={h.state === 'Up' ? 'success' : h.state === 'Down' ? 'destructive' : h.state === 'Degraded' ? 'warning' : 'secondary'}>{t(`dash.adapters.state.${h.state}`)}</Badge>
									{#if h.availabilityPercent24h !== null}<div class="text-xs text-muted-foreground">{t('dash.adapters.availability', { pct: h.availabilityPercent24h, ok: h.succeeded24h, failed: h.failed24h })}</div>{/if}
									{#if h.lastFailureAt}<div class="text-xs text-muted-foreground">{t('dash.adapters.lastFailure', { at: new Date(h.lastFailureAt).toLocaleString(), error: h.lastError ?? '' })}</div>{/if}
								{:else}
									<span class="text-xs text-muted-foreground">{t('dash.adapters.inbound')}</span>
								{/if}
							</td>
						</tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
</div>
