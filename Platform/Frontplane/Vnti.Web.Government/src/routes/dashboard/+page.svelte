<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import { Activity, Download, FileText, Gauge, Inbox, LayoutDashboard, Plug, Target, Timer } from '@lucide/svelte';
	import FilterCard from '@vnti/ui/filter-card.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import PageHeader from '@vnti/ui/page-header.svelte';
	import StatCard from '@vnti/ui/stat-card.svelte';
	import Table from '@vnti/ui/table.svelte';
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
		<CardContent class="grid gap-2 text-sm">
			{#each rows as row (row.key)}
				<div class="flex justify-between gap-3"><span class="min-w-0 break-words">{status(row.key)}</span><span class="font-medium tabular-nums">{row.count}</span></div>
			{:else}
				<div class="text-muted-foreground">{t('dash.noneInPeriod')}</div>
			{/each}
		</CardContent>
	</Card>
{/snippet}

<div class="grid gap-6">
	<PageHeader title={t('dash.title')} subtitle={t('dash.description', { from: when(r.from), to: when(r.to) })} icon={LayoutDashboard}>
		{#snippet actions()}<Button href={`/dashboard/export${data.query ? `?from=${data.from}&to=${data.to}` : ''}`} variant="outline"><Download />{t('dash.csv')}</Button>{/snippet}
	</PageHeader>
	<FilterCard submitLabel={t('common.apply')} resetLabel={t('ui.reset')} resetHref="/dashboard">
		<Label>{t('common.from')}<Input name="from" type="date" value={data.from} /></Label>
		<Label>{t('common.to')}<Input name="to" type="date" value={data.to} /></Label>
	</FilterCard>

	<div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
		<StatCard label={t('dash.received')} value={r.applicationsReceived} icon={FileText} />
		<StatCard label={t('dash.median')} value={hours(r.processingTime.medianHours)} hint={t('dash.p90', { p90: hours(r.processingTime.p90Hours), decided: r.processingTime.decided })} icon={Timer} tone="info" />
		<StatCard label={t('dash.queue')} value={r.queue.openTasks} hint={t('dash.queueDetail', { unclaimed: r.queue.unclaimed, oldest: hours(r.queue.oldestAgeHours) })} icon={Inbox} tone="warning" />
		<StatCard label={t('dash.automated')} value={r.pendingExternalChecks} icon={Gauge} />
	</div>

	<div class="grid gap-4 md:grid-cols-2 lg:grid-cols-3">
		{@render counts(t('dash.byStatus'), r.applicationsByStatus)}
		{@render counts(t('dash.byProduct'), r.applicationsByProduct)}
		{@render counts(t('dash.decisions'), r.decisions)}
		{@render counts(t('dash.payments'), r.payments)}
		{@render counts(t('dash.credentials'), r.credentials)}
		{#if r.targets?.length}
			<Card>
				<CardHeader icon={Target}><CardTitle>{t('dash.targets')}</CardTitle><CardDescription>{t('dash.targets.description')}</CardDescription></CardHeader>
				<CardContent class="grid gap-1 text-sm">
					{#each r.targets as row (row.tier)}
						<div class="flex justify-between gap-2"><span>{status(row.tier)}</span><span class="text-end">{t('dash.targets.row', { within: row.withinTarget, decided: row.decided, overdue: row.openOverdue })}</span></div>
					{/each}
				</CardContent>
			</Card>
		{/if}
		<Card>
			<CardHeader icon={Activity}><CardTitle>{t('dash.integrations')}</CardTitle><CardDescription>{t('dash.integrations.description')}</CardDescription></CardHeader>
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
		<CardHeader icon={Plug}><CardTitle>{t('dash.adapters')}</CardTitle><CardDescription>{t('dash.adapters.description')}</CardDescription></CardHeader>
		<CardContent>
			<Table columns={[t('dash.adapters.name'), t('dash.adapters.data'), t('dash.adapters.where'), t('dash.adapters.timeout'), t('dash.adapters.retention'), t('dash.adapters.health')]}>
					{#each data.adapters as a (a.id)}
						<tr>
							<td><div class="font-medium">{a.name}</div><div class="text-xs font-normal text-muted-foreground"><bdi dir="ltr">{a.direction} · {a.operations.join(', ')}</bdi></div></td>
							<td><bdi dir="ltr">{a.dataCategories.join(', ')}</bdi></td>
							<td>{a.processingLocations.join(', ')}</td>
							<td>{t('dash.adapters.seconds', { n: a.timeoutSeconds })}</td>
							<td class="text-xs">{a.retention}</td>
							<td>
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
			</Table>
		</CardContent>
	</Card>
</div>
